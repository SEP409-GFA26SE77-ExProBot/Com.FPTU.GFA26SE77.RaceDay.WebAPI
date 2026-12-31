using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Application.Simulation;

public static class SimulationFeatureFlag
{
    public static bool IsEnabled(string? value)
        => bool.TryParse(value, out var enabled) && enabled;
}

public static class SimulationOfficialStartResolver
{
    public const string UnresolvedReason =
        "Không xác định được mốc UTC. EventDate cùng StartAt/StartTime chỉ là ngày và giờ đồng hồ, không có offset. Đặt Simulation__StartTimeZone đúng nghĩa của giờ đã lưu (UTC nếu giờ đó đã là UTC). Hệ thống không tự chọn múi giờ.";

    public static bool TryResolve(
        bool enabled,
        string? timeZoneId,
        OfficialStartClocks? clocks,
        out DateTime startUtc,
        out string reason)
    {
        startUtc = default;
        if (!enabled)
        {
            reason = "Giả lập đang tắt.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            reason = UnresolvedReason;
            return false;
        }

        if (clocks is null)
        {
            reason = "Không tìm thấy giải hoặc cự ly.";
            return false;
        }

        var clock = clocks.DistanceStartAt ?? clocks.EventStartTime;
        if (clock is null)
        {
            reason = "Giải/cự ly chưa cấu hình giờ xuất phát.";
            return false;
        }

        if (!RaceLocalTime.TryFindZone(timeZoneId, out var zone))
        {
            reason = "Simulation__StartTimeZone không phải mã múi giờ hợp lệ.";
            return false;
        }

        var unspecified = clocks.EventDate.ToDateTime(clock.Value, DateTimeKind.Unspecified);
        if (IsUtcZone(zone))
        {
            startUtc = DateTime.SpecifyKind(unspecified, DateTimeKind.Utc);
            reason = "";
            return true;
        }

        startUtc = TimeZoneInfo.ConvertTimeToUtc(unspecified, zone);
        reason = "";
        return true;
    }

    private static bool IsUtcZone(TimeZoneInfo zone)
        => zone.Equals(TimeZoneInfo.Utc)
           || zone.Id is "UTC" or "Etc/UTC" or "Etc/UCT" or "UCT" or "Coordinated Universal Time";
}

/// <summary>Null means the row is still eligible to write. A non-null value is the outcome, with no write.</summary>
public static class SimulationCommitClassifier
{
    public static bool HasStoredResult(SimulationRegistrationState row)
        => row.ResultSeconds is not null
           || row.FinishedAtUtc is not null
           || row.Status == nameof(RegistrationStatus.Finished)
           || row.RaceStatus == nameof(RaceStatus.Finished);

    public static string? Classify(SimulationRegistrationState? row, Guid eventId, Guid distanceId)
    {
        if (row is null)
        {
            return null;
        }

        if (row.EventId != eventId || row.DistanceId != distanceId)
        {
            return SimulationCommitOutcomes.Skipped;
        }

        if (HasStoredResult(row))
        {
            return SimulationCommitOutcomes.AlreadyRecordedElsewhere;
        }

        if (!SimulationEligibility.CanCommitFinish(row, eventId, distanceId))
        {
            return SimulationCommitOutcomes.Skipped;
        }

        return null;
    }

    public static string FinishSkipReason(SimulationRegistrationState row)
        => row.HasRealStartScan
            ? SimulationEligibility.RealStartScanBlockedMessage
            : "Đăng ký không còn đủ điều kiện ghi finish demo.";
}

/// <summary>
/// Null when this distance is missing or its leaderboard is still editable.
/// Otherwise the same message as <see cref="EventDistance.EnsureResultsEditable"/>.
/// </summary>
public interface ISimulationResultsPublicationQuery
{
    Task<string?> PublishedLockReasonAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default);
}

public interface ISimulationFinishWriter
{
    /// <summary>
    /// Returns 1 when the conditional update wrote the finish.
    /// eventId, distanceId and bib are part of the update predicate.
    /// bib is the simulation run's original bib, not a later value read from the registration.
    /// Does not set gun time or chip time. Gun-only Running may match. A published leaderboard does not.
    /// </summary>
    Task<int> WriteAsync(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        string bib,
        DateTime finishUtc,
        decimal resultSeconds,
        CancellationToken cancellationToken = default);
}

public interface ISimulationPassageWriter
{
    /// <summary>
    /// Persists checkpoint splits after a successful finish write.
    /// Resolves EventCheckpoint by ExternalId when possible; otherwise uses a stable Guid from distance+externalId.
    /// Idempotent per (registration, checkpoint).
    /// </summary>
    Task WriteAsync(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        DateTime startUtc,
        IReadOnlyList<SimulationSplitDraft> splits,
        CancellationToken cancellationToken = default);
}

public sealed class SimulationResultCommitter(
    ISimulationDemoGate gate,
    ISimulationOfficialStartSource starts,
    ISimulationCandidateQuery candidates,
    ISimulationAtomicFinishWriter atomicFinish,
    ISimulationHistoryLookup history,
    ICurrentUserAccessor currentUser,
    IEventSosOpsAccessQuery access,
    ILogger<SimulationResultCommitter> logger,
    ISimulationResultsPublicationQuery publication,
    ISimulationStatusWriter? statusWriter = null,
    IDistanceCompletion? completion = null) : ISimulationResultCommitPort
{
    public const string ChangedDistanceOrEventReason =
        "Đăng ký đã đổi event hoặc cự ly sau khi kiểm tra. Không ghi với dữ liệu mới.";

    public const string ChangedBibReason =
        "Đăng ký đã đổi BIB sau khi kiểm tra. Không ghi với dữ liệu mới.";

    public const string ResultSourceUnknownReason =
        "Đã có kết quả nhưng không xác định được nguồn ghi. Giữ nguyên dữ liệu.";

    public const string HistoryInvalidatedReason =
        "History của lượt này đã bị vô hiệu. Không khôi phục kết quả.";

    public const string HistorySupersededReason =
        "History của lượt này đã bị thay thế. Không ghi đè kết quả hiện tại.";

    public const string HistoryConflictReason =
        "History Active không khớp kết quả chính thức. Không tự sửa dữ liệu.";

    public const string HistoryMissingReason =
        "Cache Commit không có History của lượt này. Không xác nhận thành công.";

    public const string MissingRunIdReason =
        "Thiếu RunId máy chủ. Không ghi Finish giả lập.";

    public async Task<SimulationCommitBatch> CommitAsync(
        SimulationCommitCommand command,
        CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (!await access.CanManageSosAsync(command.EventId, userId, cancellationToken))
        {
            throw new DomainException("Bạn không có quyền ghi nhận kết quả của giải này.");
        }

        var clocks = await starts.GetClocksAsync(command.EventId, command.DistanceId, cancellationToken);
        if (!SimulationOfficialStartResolver.TryResolve(gate.Enabled, gate.StartTimeZone, clocks, out var startUtc, out var reason))
        {
            return new SimulationCommitBatch(false, reason, []);
        }

        var published = await publication.PublishedLockReasonAsync(command.EventId, command.DistanceId, cancellationToken);
        if (published is not null)
        {
            return new SimulationCommitBatch(false, published, []);
        }

        var committed = new HashSet<Guid>(command.AlreadyCommittedByThisRun);
        var unresolved = new HashSet<Guid>(command.UnresolvedRegistrationIds ?? []);
        var items = new List<SimulationCommitItemResult>(command.Drafts.Count);
        foreach (var draft in command.Drafts)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                items.Add(unresolved.Contains(draft.RegistrationId)
                    ? Unknown(draft.RegistrationId)
                    : Retryable(draft.RegistrationId));
                continue;
            }

            if (committed.Contains(draft.RegistrationId) && draft.Decision is null)
            {
                items.Add(await ClassifyCachedCommitAsync(
                    command, draft, cancellationToken));
                continue;
            }

            if (draft.Decision is not null)
            {
                try
                {
                    var decisionDraft = draft;
                    if (draft.Decision.AutomaticCheckInDns && draft.Decision.ActorId == Guid.Empty)
                    {
                        decisionDraft = draft with
                        {
                            Decision = draft.Decision with { ActorId = userId }
                        };
                    }

                    items.Add(statusWriter is null
                        ? Skipped(draft.RegistrationId, "Chưa cấu hình ghi trạng thái giả lập.")
                        : await statusWriter.WriteAsync(command.EventId, command.DistanceId, decisionDraft, cancellationToken));
                }
                catch (DomainException ex) { items.Add(Skipped(draft.RegistrationId, ex.Message)); }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Simulation status outcome unknown for {RegistrationId}", draft.RegistrationId);
                    items.Add(Unknown(draft.RegistrationId));
                }
                continue;
            }

            items.Add(await CommitOneAsync(
                command,
                draft,
                unresolved.Contains(draft.RegistrationId),
                startUtc,
                cancellationToken));
        }

        await FinishDistanceAsync(command, items, cancellationToken);
        return new SimulationCommitBatch(true, null, items);
    }

    /// <summary>
    /// Ghi xong kết quả thì kết thúc cự ly, VĐV không có kết quả được chốt DNF/DNS. Còn kết quả chưa chắc đã ghi
    /// (Retryable / Unknown) thì chờ BTC ghi lại. Lỗi ở bước này không làm mất kết quả đã ghi: lần ghi hoặc công bố sau
    /// sẽ kết thúc cự ly.
    /// </summary>
    private async Task FinishDistanceAsync(
        SimulationCommitCommand command,
        List<SimulationCommitItemResult> items,
        CancellationToken cancellationToken)
    {
        if (completion is null
            || items.All(x => x.Outcome != SimulationCommitOutcomes.CommittedThisRun)
            || items.Any(x => x.Outcome is SimulationCommitOutcomes.Retryable or SimulationCommitOutcomes.Unknown))
        {
            return;
        }

        var skipped = items
            .Where(x => x.Outcome == SimulationCommitOutcomes.Skipped)
            .Select(x => x.RegistrationId)
            .ToHashSet();
        var end = new DistanceEnd(
            RanInSimulation: command.StartedRegistrationIds?.ToHashSet(),
            SimulationDecisions: command.Drafts
                .Where(x => x.Decision is { AutomaticCheckInDns: false } && skipped.Contains(x.RegistrationId))
                .ToDictionary(x => x.RegistrationId, x => x.Decision!));
        try
        {
            var closed = await completion.FinishAsync(command.EventId, command.DistanceId, end, cancellationToken);
            foreach (var runner in closed.Where(x => x.Change.SimulationRunId == command.RunId))
            {
                var index = items.FindIndex(x => x.RegistrationId == runner.Change.RegistrationId);
                items[index] = items[index] with { Outcome = SimulationCommitOutcomes.CommittedThisRun, Reason = null };
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not finish distance {DistanceId} after the simulation commit", command.DistanceId);
        }
    }

    private async Task<SimulationCommitItemResult> CommitOneAsync(
        SimulationCommitCommand command,
        SimulationFinishDraft draft,
        bool unresolved,
        DateTime startUtc,
        CancellationToken cancellationToken)
    {
        var writeSent = false;
        try
        {
            SimulationRegistrationState? row;
            try
            {
                row = await candidates.GetAsync(draft.RegistrationId, cancellationToken);
            }
            catch (Exception ex) when (ex is not DomainException)
            {
                logger.LogError(ex, "Simulation finish read failed for registration {RegistrationId}", draft.RegistrationId);
                return unresolved ? Unknown(draft.RegistrationId) : Retryable(draft.RegistrationId);
            }

            if (row is null)
            {
                return Skipped(draft.RegistrationId, "Không tìm thấy đăng ký.");
            }

            if (command.RunId == Guid.Empty)
            {
                return Skipped(draft.RegistrationId, MissingRunIdReason);
            }

            var historyOutcome = await ClassifyHistoryAsync(
                command, draft, row, cached: false, verifyOnly: unresolved, cancellationToken);
            if (historyOutcome is not null)
            {
                return historyOutcome;
            }

            if (unresolved && SimulationCommitClassifier.HasStoredResult(row))
            {
                return Unknown(draft.RegistrationId, ResultSourceUnknownReason);
            }

            var classified = SimulationCommitClassifier.Classify(row, command.EventId, command.DistanceId);
            if (classified is not null)
            {
                return new SimulationCommitItemResult(
                    draft.RegistrationId,
                    classified,
                    classified == SimulationCommitOutcomes.Skipped
                        ? SimulationCommitClassifier.FinishSkipReason(row)
                        : ReasonFor(classified),
                    null);
            }

            if (!string.Equals(row.Bib, draft.Bib, StringComparison.Ordinal))
            {
                return Skipped(draft.RegistrationId, ChangedBibReason);
            }

            decimal seconds;
            try
            {
                seconds = ResultTime.RoundElapsed(draft.ElapsedSeconds);
            }
            catch (DomainException ex)
            {
                return Skipped(draft.RegistrationId, ex.Message);
            }

            var finishUtc = DateTime.SpecifyKind(ResultTime.AddTo(startUtc, seconds), DateTimeKind.Utc);
            var stored = ResultTime.RoundBetween(startUtc, finishUtc);
            writeSent = true;
            var written = await CommitAtomicAsync(
                command, draft, row, startUtc, finishUtc, stored, cancellationToken);
            if (written != 1)
            {
                var locked = await publication.PublishedLockReasonAsync(
                    command.EventId, command.DistanceId, cancellationToken);
                if (locked is not null)
                {
                    return Skipped(draft.RegistrationId, locked);
                }
            }

            if (written == 1)
            {
                return new SimulationCommitItemResult(
                    draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, stored);
            }

            SimulationRegistrationState? again;
            try
            {
                again = await candidates.GetAsync(draft.RegistrationId, cancellationToken);
            }
            catch (Exception ex) when (ex is not DomainException)
            {
                logger.LogError(ex, "Simulation finish reread failed for registration {RegistrationId}", draft.RegistrationId);
                return unresolved ? Unknown(draft.RegistrationId) : Retryable(draft.RegistrationId);
            }

            if (again is null)
            {
                return Skipped(draft.RegistrationId, "Không tìm thấy đăng ký.");
            }

            var identity = ChangedIdentityReason(row, again, command.EventId, command.DistanceId);
            if (identity is not null)
            {
                return Skipped(draft.RegistrationId, identity);
            }

            var afterHistory = await ClassifyHistoryAsync(
                command, draft, again, cached: false, verifyOnly: unresolved || writeSent, cancellationToken);
            if (afterHistory is not null)
            {
                return afterHistory;
            }

            if (unresolved && SimulationCommitClassifier.HasStoredResult(again))
            {
                return Unknown(draft.RegistrationId, ResultSourceUnknownReason);
            }

            var after = SimulationCommitClassifier.Classify(again, command.EventId, command.DistanceId);
            var outcome = after ?? SimulationCommitOutcomes.Retryable;
            var afterReason = outcome == SimulationCommitOutcomes.Skipped
                ? SimulationCommitClassifier.FinishSkipReason(again)
                : ReasonFor(outcome);
            return new SimulationCommitItemResult(draft.RegistrationId, outcome, afterReason, null);
        }
        catch (DomainException ex)
        {
            return Skipped(draft.RegistrationId, ex.Message);
        }
        catch (Exception ex)
        {
            if (writeSent)
            {
                logger.LogError(
                    ex,
                    "Simulation finish write outcome is unknown for registration {RegistrationId}",
                    draft.RegistrationId);
                return Unknown(draft.RegistrationId);
            }

            logger.LogError(ex, "Simulation finish read failed for registration {RegistrationId}", draft.RegistrationId);
            return unresolved ? Unknown(draft.RegistrationId) : Retryable(draft.RegistrationId);
        }
    }

    private async Task<SimulationCommitItemResult> ClassifyCachedCommitAsync(
        SimulationCommitCommand command,
        SimulationFinishDraft draft,
        CancellationToken cancellationToken)
    {
        if (command.RunId == Guid.Empty)
        {
            return Skipped(draft.RegistrationId, MissingRunIdReason);
        }

        SimulationRegistrationState? row;
        try
        {
            row = await candidates.GetAsync(draft.RegistrationId, cancellationToken);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Simulation cached commit reread failed for {RegistrationId}", draft.RegistrationId);
            return Retryable(draft.RegistrationId);
        }

        var classified = await ClassifyHistoryAsync(
            command, draft, row, cached: true, verifyOnly: true, cancellationToken);
        return classified ?? Unknown(draft.RegistrationId, HistoryMissingReason);
    }

    private async Task<SimulationCommitItemResult?> ClassifyHistoryAsync(
        SimulationCommitCommand command,
        SimulationFinishDraft draft,
        SimulationRegistrationState? row,
        bool cached,
        bool verifyOnly,
        CancellationToken cancellationToken)
    {
        SimulationHistorySnapshot? snapshot;
        try
        {
            snapshot = await history.FindAsync(command.RunId, draft.RegistrationId, cancellationToken);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Simulation history read failed for {RegistrationId}", draft.RegistrationId);
            return Retryable(draft.RegistrationId);
        }

        if (snapshot is null)
        {
            if (cached || (verifyOnly && row is not null && SimulationCommitClassifier.HasStoredResult(row)))
            {
                return Unknown(draft.RegistrationId, HistoryMissingReason);
            }

            return null;
        }

        if (snapshot.Status == Domain.Simulation.SimulationRunResultStatus.Invalidated)
        {
            return Skipped(draft.RegistrationId, HistoryInvalidatedReason);
        }

        if (snapshot.Status == Domain.Simulation.SimulationRunResultStatus.Superseded)
        {
            return new SimulationCommitItemResult(
                draft.RegistrationId,
                SimulationCommitOutcomes.AlreadyRecordedElsewhere,
                HistorySupersededReason,
                null);
        }

        if (row is not null
            && snapshot.MatchesOfficial(row)
            && SimulationCommitClassifier.HasStoredResult(row))
        {
            return new SimulationCommitItemResult(
                draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, snapshot.ResultSeconds);
        }

        return new SimulationCommitItemResult(
            draft.RegistrationId,
            SimulationCommitOutcomes.Unknown,
            HistoryConflictReason,
            null);
    }

    private async Task<int> CommitAtomicAsync(
        SimulationCommitCommand command,
        SimulationFinishDraft draft,
        SimulationRegistrationState row,
        DateTime startUtc,
        DateTime finishUtc,
        decimal stored,
        CancellationToken cancellationToken)
    {
        if (command.DistanceKm <= 0 || double.IsNaN(command.DistanceKm) || double.IsInfinity(command.DistanceKm))
        {
            throw new DomainException("Cự ly history không hợp lệ.");
        }

        if (command.ExpectedCheckpointCount < 2)
        {
            throw new DomainException("Course history phải có ít nhất Start và Finish.");
        }

        var finishMicros = draft.FinishSimMicroseconds
            ?? draft.Splits?.LastOrDefault()?.SimMicroseconds
            ?? throw new DomainException("History cần FinishSimMicroseconds gốc từ engine.");

        return await atomicFinish.CommitAsync(
            new SimulationAtomicFinishRequest(
                command.RunId,
                command.EventId,
                command.DistanceId,
                draft.RegistrationId,
                draft.Bib,
                string.IsNullOrWhiteSpace(draft.RunnerName) ? row.FullName : draft.RunnerName,
                command.Seed,
                command.DistanceKm,
                command.ExpectedCheckpointCount,
                currentUser.UserId ?? throw new DomainException("Cần đăng nhập."),
                startUtc,
                finishUtc,
                stored,
                finishMicros,
                draft.Splits ?? []),
            cancellationToken);
    }

    private static string? ChangedIdentityReason(
        SimulationRegistrationState verified,
        SimulationRegistrationState current,
        Guid eventId,
        Guid distanceId)
    {
        if (current.EventId != eventId || current.DistanceId != distanceId)
        {
            return ChangedDistanceOrEventReason;
        }

        if (!string.Equals(current.Bib, verified.Bib, StringComparison.Ordinal))
        {
            return ChangedBibReason;
        }

        return null;
    }

    private static SimulationCommitItemResult Unknown(Guid registrationId, string? reason = null)
        => new(registrationId, SimulationCommitOutcomes.Unknown, reason ?? ReasonFor(SimulationCommitOutcomes.Unknown), null);

    private static SimulationCommitItemResult Retryable(Guid registrationId)
        => new(registrationId, SimulationCommitOutcomes.Retryable, ReasonFor(SimulationCommitOutcomes.Retryable), null);

    private static SimulationCommitItemResult Skipped(Guid registrationId, string reason)
        => new(registrationId, SimulationCommitOutcomes.Skipped, reason, null);

    private static string ReasonFor(string outcome) => outcome switch
    {
        SimulationCommitOutcomes.AlreadyRecordedElsewhere => "Đăng ký đã có kết quả hoặc đã hoàn thành.",
        SimulationCommitOutcomes.Skipped => "Đăng ký không còn đủ điều kiện ghi finish demo.",
        SimulationCommitOutcomes.Retryable => "Chưa ghi được. Có thể thử lại.",
        SimulationCommitOutcomes.Unknown => "Không rõ đã ghi hay chưa. Hãy đọc lại đăng ký trước khi thử lại.",
        _ => ""
    };
}
