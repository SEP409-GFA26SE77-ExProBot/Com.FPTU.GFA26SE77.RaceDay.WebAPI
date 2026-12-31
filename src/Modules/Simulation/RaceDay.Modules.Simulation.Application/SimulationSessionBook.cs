using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.Application;

/// <summary>
/// One in-memory run per event and distance. Draft state dies with the process.
/// </summary>
public sealed partial class SimulationSessionBook
{
    public const int MaxAthletes = 2000;
    public const double InitialPlaybackRate = 1;
    private static readonly double[] PlaybackRates = [1, 5, 20, 60];

    private readonly object _slots = new();
    private readonly Dictionary<(Guid EventId, Guid DistanceId), Session> _bySlot = new();
    private readonly Dictionary<Guid, Session> _byRun = new();
    private readonly ISimulationFieldSource _fields;
    private readonly ISimulationCommitGateway _commits;
    private readonly ISimulationBroadcaster _broadcaster;
    private readonly ISimulationJournalGateway _journal;
    private readonly TimeProvider _clock;
    private readonly ISimulationAttendanceSource? _attendance;

    public const string AttendanceRefreshFailedMessage =
        "Không đọc được thông tin check-in. Không bắt đầu giả lập.";
    public const string AutomaticDnsReason =
        "CheckInOnly: VĐV chưa check-in khi giả lập bắt đầu.";
    private const string CreationDnsReason = "Chưa check-in khi tạo lượt.";
    public const string LateCheckInSkipReason =
        "VĐV đã check-in sau khi giả lập bắt đầu. Không ghi DNS tự động.";

    public SimulationSessionBook(
        ISimulationFieldSource fields,
        ISimulationCommitGateway commits,
        ISimulationBroadcaster broadcaster,
        ISimulationJournalGateway journal,
        TimeProvider? clock = null,
        ISimulationAttendanceSource? attendance = null)
    {
        _fields = fields;
        _commits = commits;
        _broadcaster = broadcaster;
        _journal = journal;
        _clock = clock ?? TimeProvider.System;
        _attendance = attendance ?? fields as ISimulationAttendanceSource;
    }

    private DateTime UtcNow() => _clock.GetUtcNow().UtcDateTime;

    public async Task<SimulationPreviewDto> PreviewAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default,
        string? mode = null)
    {
        var parsed = SimulationModes.Parse(mode);
        var field = await _fields.LoadAsync(eventId, distanceId, cancellationToken);
        return ToPreview(field, ActiveRunId(eventId, distanceId), parsed);
    }

    /// <summary>
    /// Current run for the pair, including a finished run. Uses the same locks as Reset and New Run.
    /// </summary>
    private Guid? ActiveRunId(Guid eventId, Guid distanceId)
    {
        lock (_slots)
        {
            if (!_bySlot.TryGetValue((eventId, distanceId), out var session))
            {
                return null;
            }

            lock (session.Gate)
            {
                return session.RunId;
            }
        }
    }

    public async Task<SimulationSnapshotDto> CreateAsync(
        Guid eventId,
        Guid distanceId,
        int? runnerCount,
        int? seed,
        CancellationToken cancellationToken = default,
        string? mode = null)
    {
        var parsed = SimulationModes.Parse(mode);
        if (ActiveRunId(eventId, distanceId) is { } activeId && SnapshotOf(activeId) is { } active)
        {
            return active;
        }

        var field = await _fields.LoadAsync(eventId, distanceId, cancellationToken);
        var selected = Select(field, runnerCount, parsed);
        var attendance = parsed == SimulationMode.CheckInAtCreation
            ? await ReadAttendanceAsync(selected.Select(a => a.RegistrationId), requireComplete: true, cancellationToken)
            : null;
        SimulationSnapshotDto snapshot;
        var created = false;
        lock (_slots)
        {
            if (_bySlot.TryGetValue((eventId, distanceId), out var existing))
            {
                lock (existing.Gate)
                {
                    return Build(existing);
                }
            }

            var session = Session.Create(
                field, selected, seed ?? Random.Shared.Next(1, int.MaxValue), UtcNow(), parsed);
            if (attendance is not null)
            {
                FreezeAttendance(session, attendance);
            }

            _bySlot[(eventId, distanceId)] = session;
            _byRun[session.RunId] = session;
            created = true;
            lock (session.Gate)
            {
                snapshot = Build(session);
            }
        }

        if (created)
        {
            await _broadcaster.PublishAsync(snapshot, cancellationToken);
        }

        return snapshot;
    }

    public Guid? EventIdOf(Guid runId)
    {
        lock (_slots)
        {
            return _byRun.TryGetValue(runId, out var session) && !session.Ended ? session.EventId : null;
        }
    }

    public SimulationSnapshotDto? SnapshotOf(Guid runId)
    {
        lock (_slots)
        {
            if (!_byRun.TryGetValue(runId, out var session))
            {
                return null;
            }

            lock (session.Gate)
            {
                return session.Ended || session.RunId != runId ? null : Build(session);
            }
        }
    }

    public async Task<SimulationSnapshotDto> StartAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        var session = Find(runId);
        await session.CommitLock.WaitAsync(cancellationToken);
        try
        {
            await RevalidateRosterIfExpiredAsync(session, runId, cancellationToken, SimulationPhase.Ready);
            Dictionary<Guid, bool>? attendance = null;
            lock (session.Gate)
            {
                EnsureCurrent(session, runId);
                if (session.Engine.Phase != SimulationPhase.Ready)
                {
                    throw new DomainException("Chỉ xuất phát được từ trạng thái sẵn sàng.");
                }
            }

            if (session.Mode == SimulationMode.CheckInOnly)
            {
                attendance = await RefreshAttendanceAsync(session, cancellationToken);
            }

            SimulationSnapshotDto snapshot;
            lock (session.Gate)
            {
                EnsureCurrent(session, runId);
                if (session.CommitState == "Committing") throw new SimulationBusyException();
                if (session.Engine.Phase != SimulationPhase.Ready)
                {
                    throw new DomainException("Chỉ xuất phát được từ trạng thái sẵn sàng.");
                }

                var previous = session.Engine.Phase;
                if (session.Mode == SimulationMode.CheckInOnly)
                {
                    FreezeAttendance(session, attendance!);
                }

                session.Engine.Start();
                NotePhaseClock(session, previous);
                session.Version++;
                snapshot = Build(session);
            }

            await _broadcaster.PublishAsync(snapshot, cancellationToken);
            return snapshot;
        }
        finally { session.CommitLock.Release(); }
    }

    public Task<SimulationSnapshotDto> PauseAsync(Guid runId, CancellationToken cancellationToken = default)
        => MutateAsync(runId, session => session.Engine.Pause(), cancellationToken);

    public Task<SimulationSnapshotDto> ResumeAsync(Guid runId, CancellationToken cancellationToken = default)
        => MutateWithRevalidationAsync(runId, SimulationPhase.Paused, session => session.Engine.Resume(), cancellationToken);

    public Task<SimulationSnapshotDto> SetPlaybackAsync(Guid runId, double rate, CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            if (!PlaybackRates.Any(allowed => Math.Abs(allowed - rate) < 1e-9))
            {
                throw new DomainException("Tốc độ phát chỉ được 1, 5, 20 hoặc 60.");
            }

            session.PlaybackRate = rate;
            session.Engine.Note("PLAYBACK", rate.ToString("0"));
        }, cancellationToken);

    public Task<SimulationSnapshotDto> SetBaseSpeedAsync(
        Guid runId,
        Guid registrationId,
        double kmh,
        CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            if (!double.IsFinite(kmh) || kmh < 0 || kmh > 40)
            {
                throw new DomainException("Tốc độ cơ sở phải từ 0 đến 40 km/h.");
            }

            EnsureNotAutomaticDns(session, registrationId);
            session.Engine.SetBaseSpeed(registrationId, kmh);
        }, cancellationToken);

    public Task<SimulationSnapshotDto> SosAsync(Guid runId, Guid registrationId, CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            EnsureNotAutomaticDns(session, registrationId);
            session.Engine.MarkSos(registrationId);
        }, cancellationToken);

    public Task<SimulationSnapshotDto> DnfAsync(Guid runId, Guid registrationId, CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            EnsureNotAutomaticDns(session, registrationId);
            session.Engine.MarkDnf(registrationId);
        }, cancellationToken);

    public Task<SimulationSnapshotDto> AssignChipAsync(
        Guid runId,
        Guid registrationId,
        string chipId,
        CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            EnsureNotAutomaticDns(session, registrationId);
            session.Engine.AssignChip(registrationId, chipId);
        }, cancellationToken);

    public Task<SimulationSnapshotDto> InjectPassageAsync(
        Guid runId,
        Guid registrationId,
        string checkpointId,
        CancellationToken cancellationToken = default)
        => MutateAsync(runId, session =>
        {
            if (string.IsNullOrWhiteSpace(checkpointId))
            {
                throw new DomainException("Thiếu checkpoint.");
            }

            EnsureNotAutomaticDns(session, registrationId);
            session.Engine.InjectPassage(registrationId, checkpointId);
        }, cancellationToken);

    public async Task<SimulationSnapshotDto> ResetAsync(
        Guid runId,
        bool confirmDiscard,
        CancellationToken cancellationToken = default)
    {
        var session = Find(runId);
        if (!await session.CommitLock.WaitAsync(0, cancellationToken))
        {
            throw new SimulationBusyException();
        }

        try
        {
            await RevalidateRosterIfExpiredAsync(session, runId, cancellationToken);
            SimulationSnapshotDto snapshot;
            SimulationRunReplacedDto replaced;
            lock (_slots)
            {
                lock (session.Gate)
                {
                    if (session.Ended || session.RunId != runId)
                    {
                        throw new DomainException("Không tìm thấy lượt giả lập.");
                    }

                    EnsureCanDiscard(session, confirmDiscard);
                    var previousId = session.RunId;
                    var previousGeneration = session.Generation;
                    var attendance = session.Mode == SimulationMode.CheckInAtCreation
                        ? new Dictionary<Guid, bool>(session.Attendance) : null;
                    var automaticDnsAtUtc = session.AutomaticDnsAtUtc;
                    session.ReplaceEngine(session.Seed, session.Athletes, session.DistanceKm, session.Checkpoints, UtcNow());
                    if (attendance is not null)
                    {
                        FreezeAttendance(session, attendance);
                        session.AutomaticDnsAtUtc = automaticDnsAtUtc;
                    }
                    session.PlaybackRate = InitialPlaybackRate;
                    session.Committed.Clear();
                    session.Unresolved.Clear();
                    session.CommitState = "Idle";
                    session.Decisions.Clear();
                    _byRun.Remove(previousId);
                    _byRun[session.RunId] = session;
                    snapshot = Build(session);
                    replaced = new SimulationRunReplacedDto(
                        previousId, previousGeneration, session.RunId, session.Generation, session.Version);
                }
            }

            await _broadcaster.PublishReplacedAsync(replaced, cancellationToken);
            await _broadcaster.PublishAsync(snapshot, cancellationToken);
            return snapshot;
        }
        finally
        {
            session.CommitLock.Release();
        }
    }

    public async Task<SimulationSnapshotDto> NewRunAsync(
        Guid runId,
        bool confirmDiscard,
        int? seed,
        int? runnerCount,
        CancellationToken cancellationToken = default,
        string? mode = null)
    {
        var session = Find(runId);
        if (!await session.CommitLock.WaitAsync(0, cancellationToken))
        {
            throw new SimulationBusyException();
        }

        try
        {
            lock (session.Gate)
            {
                if (session.Ended || session.RunId != runId)
                {
                    throw new DomainException("Không tìm thấy lượt giả lập.");
                }

                EnsureCanDiscard(session, confirmDiscard);
            }

            var field = await _fields.LoadAsync(session.EventId, session.DistanceId, cancellationToken);
            var nextMode = mode is null ? session.Mode : SimulationModes.Parse(mode);
            var selected = Select(field, runnerCount, nextMode);
            var attendance = nextMode == SimulationMode.CheckInAtCreation
                ? await ReadAttendanceAsync(selected.Select(a => a.RegistrationId), requireComplete: true, cancellationToken)
                : null;
            SimulationSnapshotDto snapshot;
            SimulationRunReplacedDto replaced;
            lock (_slots)
            {
                lock (session.Gate)
                {
                    if (session.Ended || session.RunId != runId)
                    {
                        throw new DomainException("Không tìm thấy lượt giả lập.");
                    }

                    EnsureCanDiscard(session, confirmDiscard);
                    var previousId = session.RunId;
                    var previousGeneration = session.Generation;
                    session.Title = field.Title;
                    session.DistanceKm = field.DistanceKm;
                    session.Polyline = field.Polyline.ToList();
                    session.Checkpoints = field.Checkpoints.ToList();
                    session.Mode = nextMode;
                    session.Participants = ParticipantsOf(field, selected, nextMode).ToList();
                    session.ReplaceEngine(seed ?? Random.Shared.Next(1, int.MaxValue), selected, field.DistanceKm, field.Checkpoints, UtcNow());
                    session.PlaybackRate = InitialPlaybackRate;
                    session.Committed.Clear();
                    session.Unresolved.Clear();
                    session.CommitState = "Idle";
                    session.Decisions.Clear();
                    if (attendance is not null)
                    {
                        FreezeAttendance(session, attendance);
                    }
                    _byRun.Remove(previousId);
                    _byRun[session.RunId] = session;
                    snapshot = Build(session);
                    replaced = new SimulationRunReplacedDto(
                        previousId, previousGeneration, session.RunId, session.Generation, session.Version);
                }
            }

            await _broadcaster.PublishReplacedAsync(replaced, cancellationToken);
            await _broadcaster.PublishAsync(snapshot, cancellationToken);
            return snapshot;
        }
        finally
        {
            session.CommitLock.Release();
        }
    }

    public async Task<SimulationCommitResponseDto> CommitAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        var session = Find(runId);
        await session.CommitLock.WaitAsync(cancellationToken);
        try
        {
            List<SimulationFinishDraft> drafts;
            List<Guid> alreadyCommitted;
            List<Guid> unresolved;
            List<Guid> started;
            string previousState;
            SimulationSnapshotDto committing;
            lock (session.Gate)
            {
                if (session.Ended || session.RunId != runId)
                {
                    throw new DomainException("Không tìm thấy lượt giả lập.");
                }

                var view = session.Engine.Capture();
                if (view.Phase != SimulationPhase.Finished)
                {
                    throw new DomainException("Chỉ ghi nhận kết quả khi lượt giả lập đã kết thúc.");
                }

                if (session.Decisions.Any(x => x.Resolution == "Pending"))
                    throw new DomainException("Cần xử lý báo cáo vi phạm trước khi ghi kết quả.");

                drafts = view.Athletes
                    .Where(athlete => HasResult(session, athlete))
                    .Select(athlete => new SimulationFinishDraft(
                        athlete.RegistrationId,
                        athlete.FinishSimSeconds ?? view.SimulatedSeconds,
                        athlete.Bib,
                        session.AutoDnsIds.Contains(athlete.RegistrationId) ? [] : MapHistorySplits(session, athlete),
                        StatusDraft(session, athlete),
                        athlete.FullName,
                        athlete.FinishSimMicros ?? athlete.Splits.LastOrDefault()?.SimMicros))
                    .ToList();
                if (drafts.Count == 0)
                {
                    session.CommitState = ComputeCommitState(session, view);
                    return new SimulationCommitResponseDto(true, null, [], Build(session));
                }

                previousState = session.CommitState;
                session.CommitState = "Committing";
                session.HoldProtectionDuringCommit = ReadWindow(session).Active;
                session.Version++;
                committing = Build(session);
                alreadyCommitted = session.Committed.ToList();
                unresolved = session.Unresolved.ToList();
                started = view.Athletes
                    .Where(athlete => athlete.Motion != AthleteMotion.Dns)
                    .Select(athlete => athlete.RegistrationId)
                    .ToList();
            }

            await PublishCommittingAsync(session, previousState, committing, cancellationToken);
            SimulationCommitBatch batch;
            try
            {
                batch = await _commits.CommitAsync(
                    new SimulationCommitCommand(
                        session.EventId,
                        session.DistanceId,
                        drafts,
                        alreadyCommitted,
                        unresolved,
                        session.RunId,
                        session.Seed,
                        session.DistanceKm,
                        session.Checkpoints.Count,
                        started),
                    cancellationToken);
            }
            catch
            {
                SimulationSnapshotDto failed;
                lock (session.Gate)
                {
                    session.CommitState = previousState;
                    session.HoldProtectionDuringCommit = false;
                    session.Version++;
                    failed = Build(session);
                }

                await _broadcaster.PublishAsync(failed, cancellationToken);
                throw;
            }

            SimulationSnapshotDto snapshot;
            List<SimulationCommitItemDto> items;
            lock (session.Gate)
            {
                var view = session.Engine.Capture();
                if (batch.Accepted)
                {
                    foreach (var item in batch.Items)
                    {
                        if (item.Outcome == SimulationCommitOutcomes.CommittedThisRun)
                        {
                            session.Committed.Add(item.RegistrationId);
                            session.Unresolved.Remove(item.RegistrationId);
                        }
                        else if (item.Outcome == SimulationCommitOutcomes.Unknown)
                        {
                            session.Committed.Remove(item.RegistrationId);
                            session.Unresolved.Add(item.RegistrationId);
                        }
                        else
                        {
                            session.Committed.Remove(item.RegistrationId);
                            session.Unresolved.Remove(item.RegistrationId);
                        }
                    }

                    session.CommitState = ComputeCommitState(session, view);
                }
                else
                {
                    session.CommitState = previousState;
                }

                session.HoldProtectionDuringCommit = false;
                session.Version++;
                snapshot = Build(session);
                items = batch.Accepted
                    ? batch.Items.Select(item =>
                        new SimulationCommitItemDto(item.RegistrationId, item.Outcome, item.Reason, item.ResultSeconds)).ToList()
                    : [];
            }

            await _broadcaster.PublishAsync(snapshot, cancellationToken);
            return new SimulationCommitResponseDto(batch.Accepted, batch.RefusalReason, items, snapshot);
        }
        finally
        {
            lock (session.Gate)
            {
                session.HoldProtectionDuringCommit = false;
            }

            session.CommitLock.Release();
        }
    }

    public async Task AdvanceRunningAsync(double realSeconds, CancellationToken cancellationToken = default)
    {
        List<Session> sessions;
        lock (_slots)
        {
            sessions = _bySlot.Values.ToList();
        }

        foreach (var session in sessions)
        {
            await session.CommitLock.WaitAsync(cancellationToken);
            try
            {
                SimulationSnapshotDto? snapshot = null;
                lock (session.Gate)
                {
                    if (session.Ended
                        || session.Engine.Phase != SimulationPhase.Running
                        || !session.Engine.AdvanceReal(realSeconds, session.PlaybackRate)) continue;
                    NotePhaseClock(session, SimulationPhase.Running);
                    session.Version++;
                    snapshot = Build(session);
                }
                await _broadcaster.PublishAsync(snapshot, cancellationToken);
            }
            finally { session.CommitLock.Release(); }
        }
    }

    private async Task PublishCommittingAsync(
        Session session,
        string previousState,
        SimulationSnapshotDto committing,
        CancellationToken cancellationToken)
    {
        try
        {
            await _broadcaster.PublishAsync(committing, cancellationToken);
        }
        catch (Exception)
        {
            SimulationSnapshotDto restored;
            lock (session.Gate)
            {
                if (session.CommitState == "Committing")
                {
                    session.CommitState = previousState;
                    session.HoldProtectionDuringCommit = false;
                    session.Version++;
                }

                restored = Build(session);
            }

            try
            {
                await _broadcaster.PublishAsync(restored, CancellationToken.None);
            }
            catch (Exception)
            {
                // The run is already out of Committing. Keep the original broadcast error.
            }

            throw;
        }
    }

    private Task<SimulationSnapshotDto> MutateAsync(
        Guid runId,
        Action<Session> mutate,
        CancellationToken cancellationToken)
        => MutateWithRevalidationAsync(runId, expectedPhase: null, mutate, cancellationToken);

    private async Task<SimulationSnapshotDto> MutateWithRevalidationAsync(
        Guid runId,
        SimulationPhase? expectedPhase,
        Action<Session> mutate,
        CancellationToken cancellationToken)
    {
        var session = Find(runId);
        await session.CommitLock.WaitAsync(cancellationToken);
        try
        {
            if (expectedPhase is { } phase)
            {
                await RevalidateRosterIfExpiredAsync(session, runId, cancellationToken, phase);
            }

            SimulationSnapshotDto snapshot;
            lock (session.Gate)
            {
                EnsureCurrent(session, runId);
                if (session.CommitState == "Committing") throw new SimulationBusyException();
                var previous = session.Engine.Phase;
                mutate(session);
                NotePhaseClock(session, previous);
                session.Version++;
                snapshot = Build(session);
            }
            await _broadcaster.PublishAsync(snapshot, cancellationToken);
            return snapshot;
        }
        finally { session.CommitLock.Release(); }
    }

    private static void EnsureCurrent(Session session, Guid runId)
    {
        if (session.Ended || session.RunId != runId) throw new DomainException("Lượt đã thay đổi. Tải lại checkpoint.");
    }

    private Session Find(Guid runId)
    {
        lock (_slots)
        {
            if (_byRun.TryGetValue(runId, out var session) && !session.Ended)
            {
                return session;
            }
        }

        throw new DomainException("Không tìm thấy lượt giả lập.");
    }

    private static void EnsureCanDiscard(Session session, bool confirmDiscard)
    {
        var view = session.Engine.Capture();
        if ((session.Decisions.Count > 0 || view.Phase == SimulationPhase.Finished
            && view.Athletes.Any(athlete => HasResult(session, athlete)
                                            && !session.Committed.Contains(athlete.RegistrationId)))
            && !confirmDiscard)
        {
            throw new DomainException("Lượt đã có kết quả nháp chưa ghi nhận. Gửi confirmDiscard=true để bỏ lượt này.");
        }
    }

    private static IReadOnlyList<SimulationAthleteSeed> Select(
        SimulationField field,
        int? runnerCount,
        SimulationMode mode = SimulationMode.Standard)
    {
        if (field.CourseError is not null)
        {
            throw new DomainException(field.CourseError);
        }

        var eligible = field.Eligible.OrderBy(athlete => athlete.RegistrationId).ToList();
        if (eligible.Count == 0)
        {
            throw new DomainException("Không có VĐV hợp lệ (confirmed, có BIB, chưa xuất phát, chưa có kết quả).");
        }

        if (mode != SimulationMode.Standard)
        {
            if (eligible.Count > MaxAthletes)
            {
                throw new DomainException($"Tối đa {MaxAthletes} VĐV mỗi lượt.");
            }

            return eligible;
        }

        var count = runnerCount ?? eligible.Count;
        if (count <= 0)
        {
            throw new DomainException("Số VĐV phải lớn hơn 0.");
        }

        if (count > MaxAthletes)
        {
            throw new DomainException($"Tối đa {MaxAthletes} VĐV mỗi lượt.");
        }

        // Cap to current eligible pool (Confirmed + BIB + chưa finish). Capacity cự ly ≠ eligible.
        count = Math.Min(count, eligible.Count);

        return eligible.Take(count).ToList();
    }

    private static bool HasResult(Session session, SimulationAthleteView athlete)
        => (athlete.ValidFinish && athlete.Motion == AthleteMotion.Finished)
            || session.AutoDnsIds.Contains(athlete.RegistrationId)
            || session.Decisions.Any(x => x.RegistrationId == athlete.RegistrationId && x.Resolution == "Approved");

    private static IReadOnlyList<SimulationSplitDraft> MapHistorySplits(
        Session session,
        SimulationAthleteView athlete)
    {
        var course = session.Checkpoints;
        return athlete.Splits
            .Select((split, index) =>
            {
                var checkpoint = course.FirstOrDefault(item => item.Id == split.CheckpointId);
                return new SimulationSplitDraft(
                    split.CheckpointId,
                    SimulationClockMath.MicrosToSeconds(split.SimMicros),
                    split.SimMicros,
                    split.Name,
                    checkpoint?.Type ?? "",
                    split.Km,
                    index);
            })
            .ToList();
    }

    private static SimulationStatusDraft? StatusDraft(Session session, SimulationAthleteView athlete)
    {
        if (session.AutoDnsIds.Contains(athlete.RegistrationId))
        {
            var start = session.Checkpoints.FirstOrDefault(checkpoint =>
                checkpoint.Type.Equals("start", StringComparison.OrdinalIgnoreCase));
            return new SimulationStatusDraft(
                session.RunId,
                "DNS",
                session.Mode == SimulationMode.CheckInAtCreation ? CreationDnsReason : AutomaticDnsReason,
                Guid.Empty,
                start?.Id ?? "start",
                DateTime.SpecifyKind(session.AutomaticDnsAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc),
                AutomaticCheckInDns: true);
        }

        var decision = session.Decisions.LastOrDefault(x => x.RegistrationId == athlete.RegistrationId && x.Resolution == "Approved");
        return decision is null ? null : new SimulationStatusDraft(session.RunId, decision.Status,
            decision.ReviewReason ?? decision.Reason, decision.ReviewedBy ?? decision.ActorId,
            decision.CheckpointId, decision.ReviewedAtUtc ?? decision.CreatedAtUtc);
    }

    private static string ComputeCommitState(Session session, SimulationEngineView view)
    {
        var valid = view.Athletes
            .Where(athlete => HasResult(session, athlete))
            .Select(athlete => athlete.RegistrationId)
            .ToList();
        if (valid.Count == 0)
        {
            return "Idle";
        }

        var committed = valid.Count(id => session.Committed.Contains(id));
        if (committed == 0)
        {
            return "Idle";
        }

        return committed == valid.Count ? "Committed" : "Partial";
    }

    private static SimulationPreviewDto ToPreview(SimulationField field, Guid? activeRunId, SimulationMode mode)
    {
        var counts = CountField(field, mode);
        return new(
            field.EventId,
            field.DistanceId,
            field.Title,
            field.DistanceKm,
            field.Eligible.Count,
            field.CourseError is null,
            field.CourseError,
            field.Polyline.Select(point => new SimulationPointDto(point.Lat, point.Lng)).ToList(),
            field.Checkpoints.Select(ToCheckpoint).ToList(),
            activeRunId,
            SimulationModes.ToApi(mode),
            counts.Total,
            counts.CheckedIn,
            counts.NotCheckedIn,
            counts.EligibleRunners,
            counts.Excluded,
            counts.AutomaticDns);
    }

    private SimulationSnapshotDto Build(Session session)
    {
        var view = session.Engine.Capture();
        var athletes = view.Athletes.Select(athlete =>
        {
            var progress = SimulationAthleteProgressCalculator.Compute(
                athlete.CourseKm,
                athlete.SpeedKmh,
                athlete.Motion,
                view.Phase,
                session.DistanceKm,
                session.Checkpoints,
                athlete.Splits,
                athlete.NextIndex);
            return new SimulationAthleteDto(
                athlete.RegistrationId,
                athlete.Bib,
                athlete.FullName,
                athlete.ChipId,
                athlete.BaseKmh,
                athlete.SpeedKmh,
                athlete.CourseKm,
                athlete.Motion.ToString(),
                athlete.Sos,
                athlete.ValidFinish && athlete.Motion is not (AthleteMotion.Dnf or AthleteMotion.Dns or AthleteMotion.Dq),
                athlete.ValidFinish && athlete.Motion is not (AthleteMotion.Dnf or AthleteMotion.Dns or AthleteMotion.Dq) && athlete.FinishSimSeconds is double seconds
                    ? SimulationClockMath.RoundSeconds(seconds)
                    : null,
                athlete.FinishSimSeconds,
                athlete.Splits.Select(split => new SimulationSplitDto(
                    split.CheckpointId,
                    split.Name,
                    split.Km,
                    SimulationClockMath.MicrosToSeconds(split.SimMicros))).ToList(),
                progress.ProgressPercentage,
                progress.RemainingKm,
                progress.PaceMinutesPerKm,
                progress.PassedCheckpointCount,
                progress.TotalCheckpointCount,
                progress.LastCheckpointId,
                progress.NextCheckpointId,
                session.Attendance.TryGetValue(athlete.RegistrationId, out var checkedIn) && checkedIn,
                true,
                session.Mode == SimulationMode.CheckInAtCreation && session.AutoDnsIds.Contains(athlete.RegistrationId)
                    ? CreationDnsReason : null,
                session.AutoDnsIds.Contains(athlete.RegistrationId),
                athlete.Motion.ToString());
        }).ToList();

        var ranking = athletes
            .Where(athlete => athlete.ValidFinish && athlete.FinishSimSeconds is not null && athlete.ResultSeconds is not null)
            .OrderBy(athlete => athlete.ResultSeconds)
            .ThenBy(athlete => athlete.FinishSimSeconds)
            .ThenBy(athlete => athlete.RegistrationId)
            .Select((athlete, index) => new SimulationRankDto(
                index + 1,
                athlete.RegistrationId,
                athlete.Bib,
                athlete.FullName,
                athlete.ResultSeconds!.Value,
                athlete.FinishSimSeconds!.Value))
            .ToList();

        var leaders = new List<SimulationCheckpointLeaderDto>();
        foreach (var checkpoint in session.Checkpoints)
        {
            var best = view.Athletes
                .Select(athlete => (athlete, split: athlete.Splits.FirstOrDefault(split => split.CheckpointId == checkpoint.Id)))
                .Where(row => row.split is not null)
                .OrderBy(row => row.split!.SimMicros)
                .ThenBy(row => row.athlete.RegistrationId)
                .FirstOrDefault();
            if (best.athlete is null || best.split is null)
            {
                continue;
            }

            leaders.Add(new SimulationCheckpointLeaderDto(
                checkpoint.Id,
                best.athlete.RegistrationId,
                best.athlete.Bib,
                SimulationClockMath.MicrosToSeconds(best.split.SimMicros)));
        }

        var discard = session.Decisions.Count > 0 || view.Phase == SimulationPhase.Finished
                      && view.Athletes.Any(athlete => HasResult(session, athlete)
                                                      && !session.Committed.Contains(athlete.RegistrationId));
        var protection = ReadSnapshotProtection(session);
        var counts = CountSession(session);

        return new SimulationSnapshotDto(
            session.RunId,
            session.Generation,
            session.Version,
            session.EventId,
            session.DistanceId,
            view.Phase.ToString(),
            session.CommitState,
            session.Seed,
            session.PlaybackRate,
            view.SimulatedSeconds,
            session.DistanceKm,
            session.Title,
            discard,
            session.Committed.OrderBy(id => id).ToList(),
            session.Polyline.Select(point => new SimulationPointDto(point.Lat, point.Lng)).ToList(),
            session.Checkpoints.Select(ToCheckpoint).ToList(),
            athletes,
            ranking,
            leaders,
            view.Log.TakeLast(100).Select(op => new SimulationLogDto(op.Sequence, op.SimSeconds, op.Kind, op.Subject)).ToList(),
            session.Decisions.ToArray(),
            session.CommitState != "Committing" && session.Committed.Count == 0 && session.Unresolved.Count == 0,
            protection.Active,
            protection.ExpiresAtUtc,
            protection.Expired,
            SimulationModes.ToApi(session.Mode),
            counts.Total,
            counts.CheckedIn,
            counts.NotCheckedIn,
            counts.EligibleRunners,
            counts.Excluded,
            counts.AutomaticDns);
    }

    private SimulationProtectionState ReadWindow(Session session)
        => ReadWindow(session, UtcNow());

    private static SimulationProtectionState ReadWindow(Session session, DateTime nowUtc)
        => session.Ended
            ? new SimulationProtectionState(false, true, null)
            : SimulationProtection.Evaluate(session.Engine.Phase, session.ProtectionAnchorUtc, nowUtc);

    private SimulationProtectionState ReadSnapshotProtection(Session session)
        => ReadSnapshotProtection(session, ReadWindow(session));

    private static SimulationProtectionState ReadSnapshotProtection(Session session, SimulationProtectionState window)
    {
        if (session.Ended || session.CommitState == "Committed" || !HasUncommittedProtectedRunner(session))
        {
            return new SimulationProtectionState(false, window.Expired, window.ExpiresAtUtc);
        }

        if (session.HoldProtectionDuringCommit)
        {
            return new SimulationProtectionState(true, false, window.ExpiresAtUtc);
        }

        return window;
    }

    private static bool HasUncommittedProtectedRunner(Session session)
        => session.RosterIds.Any(id => !session.Committed.Contains(id));

    private bool IsRunnerProtected(Session session, Guid registrationId)
        => IsRunnerProtected(session, registrationId, ReadWindow(session));

    private static bool IsRunnerProtected(Session session, Guid registrationId, SimulationProtectionState window)
    {
        if (session.Ended
            || session.CommitState == "Committed"
            || !session.RosterIds.Contains(registrationId)
            || session.Committed.Contains(registrationId))
        {
            return false;
        }

        return session.HoldProtectionDuringCommit || window.Active;
    }

    private void NotePhaseClock(Session session, SimulationPhase previous)
    {
        var phase = session.Engine.Phase;
        if (phase == previous)
        {
            return;
        }

        // Idle timeouts start only on the transition into Ready (create/reset/new), Paused or Finished.
        // Resume returns to Running and does not keep the pause clock. Repeated reads do not move the anchor.
        if (phase is SimulationPhase.Paused or SimulationPhase.Finished or SimulationPhase.Ready)
        {
            session.ProtectionAnchorUtc = UtcNow();
        }
    }

    public SimulationParticipantPageDto ListParticipants(Guid runId, int page, int pageSize, bool excludedOnly = false)
    {
        var session = Find(runId);
        lock (session.Gate)
        {
            EnsureCurrent(session, runId);
            var counts = CountSession(session);
            var items = session.Participants
                .Where(row => !excludedOnly || row.ReadOnly || !row.Eligible)
                .OrderBy(row => row.Bib, StringComparer.Ordinal)
                .ThenBy(row => row.RegistrationId)
                .ToList();
            var p = page < 1 ? 1 : page;
            var size = pageSize < 1 ? 20 : Math.Min(pageSize, 100);
            return new SimulationParticipantPageDto(
                session.RunId,
                SimulationModes.ToApi(session.Mode),
                p,
                size,
                items.Count,
                counts.Total,
                counts.CheckedIn,
                counts.NotCheckedIn,
                counts.EligibleRunners,
                counts.Excluded,
                counts.AutomaticDns,
                items.Skip((p - 1) * size).Take(size).Select(row => ToParticipantDto(session, row)).ToList());
        }
    }

    private async Task<Dictionary<Guid, bool>> RefreshAttendanceAsync(Session session, CancellationToken cancellationToken)
    {
        List<Guid> ids;
        lock (session.Gate)
        {
            ids = session.RosterIds.Concat(session.Participants.Select(row => row.RegistrationId)).Distinct().ToList();
        }

        return await ReadAttendanceAsync(ids, requireComplete: false, cancellationToken);
    }

    private async Task<Dictionary<Guid, bool>> ReadAttendanceAsync(
        IEnumerable<Guid> registrationIds, bool requireComplete, CancellationToken cancellationToken)
    {
        if (_attendance is null)
        {
            throw new DomainException(AttendanceRefreshFailedMessage);
        }

        var ids = registrationIds.ToList();
        IReadOnlyList<SimulationAttendanceState> rows;
        try
        {
            rows = await _attendance.LoadAttendanceAsync(ids, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new DomainException(AttendanceRefreshFailedMessage);
        }

        var map = new Dictionary<Guid, bool>();
        foreach (var row in rows)
        {
            map[row.RegistrationId] = row.IsCheckedIn;
        }

        foreach (var id in ids)
        {
            if (map.TryAdd(id, false) && requireComplete)
            {
                throw new DomainException("Thiếu thông tin check-in. Vui lòng tạo lượt lại.");
            }
        }

        return map;
    }

    private void FreezeAttendance(Session session, Dictionary<Guid, bool> attendance)
    {
        session.Attendance.Clear();
        foreach (var pair in attendance)
        {
            session.Attendance[pair.Key] = pair.Value;
        }

        session.Participants = session.Participants
            .Select(row => row with { IsCheckedIn = attendance.GetValueOrDefault(row.RegistrationId, row.IsCheckedIn) })
            .ToList();

        session.AutoDnsIds.Clear();
        foreach (var athlete in session.Athletes)
        {
            var checkedIn = attendance.TryGetValue(athlete.RegistrationId, out var present) && present;
            if (checkedIn)
            {
                continue;
            }

            session.Engine.SetRaceStatus(athlete.RegistrationId, AthleteMotion.Dns);
            session.AutoDnsIds.Add(athlete.RegistrationId);
        }

        session.AutomaticDnsAtUtc = UtcNow();
        session.AttendanceFrozen = true;
    }

    private static void EnsureNotAutomaticDns(Session session, Guid registrationId)
    {
        if (session.AutoDnsIds.Contains(registrationId))
        {
            throw new DomainException("VĐV DNS tự động không tham gia giả lập.");
        }
    }

    private static IReadOnlyList<SimulationParticipantSeed> ParticipantsOf(
        SimulationField field,
        IReadOnlyList<SimulationAthleteSeed> selected,
        SimulationMode mode)
    {
        if (mode != SimulationMode.Standard && field.Participants.Count > 0)
        {
            return field.Participants;
        }

        return selected.Select(athlete => new SimulationParticipantSeed(
            athlete.RegistrationId, athlete.Bib, athlete.FullName, false, true, null, false)).ToList();
    }

    private static (int Total, int CheckedIn, int NotCheckedIn, int EligibleRunners, int Excluded, int AutomaticDns)
        CountField(SimulationField field, SimulationMode mode)
    {
        if (mode == SimulationMode.Standard)
        {
            var eligible = field.Eligible.Count;
            return (eligible, 0, 0, eligible, 0, 0);
        }

        var participants = field.Participants.Count > 0
            ? field.Participants
            : field.Eligible.Select(athlete => new SimulationParticipantSeed(
                athlete.RegistrationId, athlete.Bib, athlete.FullName, false, true, null, false)).ToList();
        var checkedIn = participants.Count(row => row.IsCheckedIn);
        var eligibleRunners = participants.Count(row => row.Eligible && row.IsCheckedIn);
        var automaticDns = participants.Count(row => row.Eligible && !row.IsCheckedIn);
        var excluded = participants.Count(row => row.ReadOnly || !row.Eligible);
        return (participants.Count, checkedIn, participants.Count - checkedIn, eligibleRunners, excluded, automaticDns);
    }

    private static (int Total, int CheckedIn, int NotCheckedIn, int EligibleRunners, int Excluded, int AutomaticDns)
        CountSession(Session session)
    {
        var participants = session.Participants;
        if (session.Mode == SimulationMode.Standard)
        {
            var eligible = session.Athletes.Count;
            return (eligible, 0, 0, eligible, 0, 0);
        }

        var checkedIn = participants.Count(row => row.IsCheckedIn);
        var eligibleRunners = session.AttendanceFrozen
            ? session.Athletes.Count - session.AutoDnsIds.Count
            : participants.Count(row => row.Eligible && row.IsCheckedIn);
        var automaticDns = session.AttendanceFrozen
            ? session.AutoDnsIds.Count
            : participants.Count(row => row.Eligible && !row.IsCheckedIn);
        var excluded = participants.Count(row => row.ReadOnly || !row.Eligible);
        return (participants.Count, checkedIn, participants.Count - checkedIn, eligibleRunners, excluded, automaticDns);
    }

    private static SimulationParticipantDto ToParticipantDto(Session session, SimulationParticipantSeed row)
    {
        var autoDns = session.AutoDnsIds.Contains(row.RegistrationId);
        var status = autoDns ? "Dns" : row.ReadOnly ? "ReadOnly" : session.Engine.Capture().Athletes
            .FirstOrDefault(item => item.RegistrationId == row.RegistrationId)?.Motion.ToString() ?? "Ready";
        return new SimulationParticipantDto(
            row.RegistrationId,
            row.Bib,
            row.FullName,
            row.IsCheckedIn,
            row.Eligible && !row.ReadOnly,
            autoDns && session.Mode == SimulationMode.CheckInAtCreation ? CreationDnsReason : row.ExclusionReason,
            autoDns,
            status,
            row.ReadOnly || !row.Eligible);
    }

    private static SimulationCheckpointDto ToCheckpoint(SimulationCourseCheckpoint checkpoint)
        => new(checkpoint.Id, checkpoint.Name, checkpoint.Km, checkpoint.Lat, checkpoint.Lng, checkpoint.Type);

    private sealed class Session
    {
        public object Gate { get; } = new();
        public SemaphoreSlim CommitLock { get; } = new(1, 1);
        public Guid RunId { get; private set; }
        public int Generation { get; private set; }
        public long Version { get; set; }
        public Guid EventId { get; private set; }
        public Guid DistanceId { get; private set; }
        public string Title { get; set; } = "";
        public double DistanceKm { get; set; }
        public int Seed { get; private set; }
        public double PlaybackRate { get; set; } = InitialPlaybackRate;
        public string CommitState { get; set; } = "Idle";
        public bool HoldProtectionDuringCommit { get; set; }
        public HashSet<Guid> Committed { get; } = [];
        public HashSet<Guid> Unresolved { get; } = [];
        public List<SimulationCoursePoint> Polyline { get; set; } = [];
        public List<SimulationCourseCheckpoint> Checkpoints { get; set; } = [];
        public List<SimulationDecisionDto> Decisions { get; } = [];
        public List<SimulationAthleteSeed> Athletes { get; private set; } = [];
        public HashSet<Guid> RosterIds { get; private set; } = [];
        public RaceSimulationEngine Engine { get; private set; } = null!;
        public DateTime ProtectionAnchorUtc { get; set; }
        public bool Ended { get; set; }
        public SimulationMode Mode { get; set; } = SimulationMode.Standard;
        public List<SimulationParticipantSeed> Participants { get; set; } = [];
        public Dictionary<Guid, bool> Attendance { get; } = [];
        public HashSet<Guid> AutoDnsIds { get; } = [];
        public DateTime? AutomaticDnsAtUtc { get; set; }
        public bool AttendanceFrozen { get; set; }

        public void ClearAutomaticDns()
        {
            AutoDnsIds.Clear();
            Attendance.Clear();
            AutomaticDnsAtUtc = null;
            AttendanceFrozen = false;
        }

        public static Session Create(
            SimulationField field,
            IReadOnlyList<SimulationAthleteSeed> athletes,
            int seed,
            DateTime createdAtUtc,
            SimulationMode mode = SimulationMode.Standard)
        {
            var session = new Session
            {
                RunId = Guid.NewGuid(),
                Generation = 1,
                Version = 1,
                EventId = field.EventId,
                DistanceId = field.DistanceId,
                Title = field.Title,
                DistanceKm = field.DistanceKm,
                Seed = seed,
                Polyline = field.Polyline.ToList(),
                Checkpoints = field.Checkpoints.ToList(),
                Athletes = athletes.ToList(),
                RosterIds = athletes.Select(athlete => athlete.RegistrationId).ToHashSet(),
                Engine = new RaceSimulationEngine(seed, field.DistanceKm, field.Polyline, field.Checkpoints, athletes),
                ProtectionAnchorUtc = createdAtUtc,
                Mode = mode,
                Participants = ParticipantsOf(field, athletes, mode).ToList()
            };
            foreach (var participant in session.Participants)
            {
                session.Attendance[participant.RegistrationId] = participant.IsCheckedIn;
            }

            return session;
        }

        public void ReplaceEngine(
            int seed,
            IReadOnlyList<SimulationAthleteSeed> athletes,
            double distanceKm,
            IReadOnlyList<SimulationCourseCheckpoint> checkpoints,
            DateTime replacedAtUtc)
        {
            Seed = seed;
            Athletes = athletes.ToList();
            RosterIds = athletes.Select(athlete => athlete.RegistrationId).ToHashSet();
            DistanceKm = distanceKm;
            Checkpoints = checkpoints.ToList();
            Engine = new RaceSimulationEngine(seed, distanceKm, Polyline, Checkpoints, Athletes);
            RunId = Guid.NewGuid();
            Generation++;
            Version = 1;
            ProtectionAnchorUtc = replacedAtUtc;
            Ended = false;
            ClearAutomaticDns();
        }
    }
}
