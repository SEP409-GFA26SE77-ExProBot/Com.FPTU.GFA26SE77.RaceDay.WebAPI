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
                return !session.Ended
                       && session.RosterIds.Contains(registrationId)
                       && ReadProtection(session).Active;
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

                var state = ReadProtection(session);
                return new ActiveSimulationProtection(
                    session.EventId,
                    session.DistanceId,
                    session.RunId,
                    session.Generation,
                    state.Active,
                    state.Expired,
                    state.ExpiresAtUtc,
                    session.RosterIds.ToHashSet());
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
