using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.Application;

public sealed partial class SimulationSessionBook
{
    public const string EndConfirmationMessage = "Phiên hiện tại vẫn còn dữ liệu chưa lưu.";
    public const string EndReasonOrganizer = "OrganizerEnded";

    public bool IsProtected(Guid eventId, Guid distanceId, Guid registrationId)
    {
        lock (_slots)
        {
            if (!_bySlot.TryGetValue((eventId, distanceId), out var session))
            {
                return false;
            }

            lock (session.Gate)
            {
                var window = ReadWindow(session);
                return IsRunnerProtected(session, registrationId, window);
            }
        }
    }

    public ActiveSimulationProtection? GetProtection(Guid eventId, Guid distanceId)
    {
        lock (_slots)
        {
            if (!_bySlot.TryGetValue((eventId, distanceId), out var session))
            {
                return null;
            }

            lock (session.Gate)
            {
                if (session.Ended)
                {
                    return null;
                }

                var window = ReadWindow(session);
                var state = ReadSnapshotProtection(session, window);
                var protectedIds = session.RosterIds
                    .Where(id => IsRunnerProtected(session, id, window))
                    .ToHashSet();
                return new ActiveSimulationProtection(
                    session.EventId,
                    session.DistanceId,
                    session.RunId,
                    session.Generation,
                    state.Active,
                    state.Expired,
                    state.ExpiresAtUtc,
                    protectedIds);
            }
        }
    }

    /// <summary>
    /// Drop the live session for this run. Does not create a replacement, commit, or write DNS.
    /// </summary>
    public async Task<EndSimulationRunResponse> EndAsync(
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
            EndSimulationRunResponse response;
            SimulationRunEndedDto? ended = null;
            lock (_slots)
            {
                lock (session.Gate)
                {
                    if (session.Ended || session.RunId != runId || !_byRun.ContainsKey(runId))
                    {
                        throw new DomainException("Không tìm thấy lượt giả lập.");
                    }

                    if (session.CommitState == "Committing")
                    {
                        throw new SimulationBusyException();
                    }

                    if (RequiresEndConfirmation(session) && !confirmDiscard)
                    {
                        return new EndSimulationRunResponse(
                            false,
                            true,
                            EndConfirmationMessage,
                            session.RunId,
                            session.EventId,
                            session.DistanceId);
                    }

                    var endedAt = UtcNow();
                    session.Ended = true;
                    _byRun.Remove(session.RunId);
                    if (_bySlot.TryGetValue((session.EventId, session.DistanceId), out var slotted)
                        && ReferenceEquals(slotted, session))
                    {
                        _bySlot.Remove((session.EventId, session.DistanceId));
                    }

                    ended = new SimulationRunEndedDto(
                        session.RunId,
                        session.EventId,
                        session.DistanceId,
                        endedAt,
                        EndReasonOrganizer);
                    response = new EndSimulationRunResponse(
                        true,
                        false,
                        null,
                        session.RunId,
                        session.EventId,
                        session.DistanceId,
                        endedAt);
                }
            }

            try
            {
                await _broadcaster.PublishEndedAsync(ended!, cancellationToken);
            }
            catch (Exception)
            {
                // Session is already gone. A failed broadcast must not restore it.
            }

            return response;
        }
        finally
        {
            session.CommitLock.Release();
        }
    }

    public const string RosterRevalidationFailedMessage =
        "Không kiểm tra lại được danh sách VĐV. Thử lại.";
    public const string RosterNoLongerEligibleMessage =
        "Một số VĐV không còn đủ điều kiện giả lập. Dùng New Run để cập nhật danh sách.";

    private async Task RevalidateRosterIfExpiredAsync(
        Session session,
        Guid runId,
        CancellationToken cancellationToken,
        SimulationPhase? expectedPhase = null)
    {
        Guid eventId;
        Guid distanceId;
        int generation;
        List<(Guid Id, string Bib)> roster;
        lock (session.Gate)
        {
            EnsureCurrent(session, runId);
            if (expectedPhase is { } phase && session.Engine.Phase != phase)
            {
                return;
            }

            if (!ReadWindow(session).Expired)
            {
                return;
            }

            eventId = session.EventId;
            distanceId = session.DistanceId;
            generation = session.Generation;
            roster = session.Athletes.Select(athlete => (athlete.RegistrationId, athlete.Bib)).ToList();
        }

        SimulationField field;
        try
        {
            field = await _fields.LoadAsync(eventId, distanceId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            throw new DomainException(RosterRevalidationFailedMessage);
        }

        lock (_slots)
        {
            lock (session.Gate)
            {
                if (session.Ended
                    || session.RunId != runId
                    || session.Generation != generation
                    || !_bySlot.TryGetValue((session.EventId, session.DistanceId), out var slotted)
                    || !ReferenceEquals(slotted, session)
                    || !_byRun.TryGetValue(runId, out var mapped)
                    || !ReferenceEquals(mapped, session))
                {
                    throw new DomainException("Không tìm thấy lượt giả lập.");
                }

                if (expectedPhase is { } phase && session.Engine.Phase != phase)
                {
                    throw new DomainException("Lượt đã thay đổi. Tải lại checkpoint.");
                }

                var eligible = field.Eligible.ToDictionary(athlete => athlete.RegistrationId, athlete => athlete.Bib);
                foreach (var (id, bib) in roster)
                {
                    if (!eligible.TryGetValue(id, out var currentBib)
                        || !string.Equals(currentBib, bib, StringComparison.Ordinal))
                    {
                        throw new DomainException(RosterNoLongerEligibleMessage);
                    }
                }
            }
        }
    }

    private static bool RequiresEndConfirmation(Session session)
    {
        var view = session.Engine.Capture();
        if (session.Decisions.Count > 0)
        {
            return true;
        }

        if (view.Phase is SimulationPhase.Running or SimulationPhase.Paused)
        {
            return true;
        }

        if (session.CommitState == "Partial")
        {
            return true;
        }

        return view.Phase == SimulationPhase.Finished
               && view.Athletes.Any(athlete => HasResult(session, athlete)
                                               && !session.Committed.Contains(athlete.RegistrationId));
    }
}
