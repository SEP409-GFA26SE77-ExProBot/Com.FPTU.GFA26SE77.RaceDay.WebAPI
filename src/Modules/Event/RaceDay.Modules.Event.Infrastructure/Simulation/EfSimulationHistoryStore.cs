using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Simulation;

public sealed class EfSimulationHistoryStore(EventDbContext db)
    : ISimulationHistoryLookup, ISimulationHistoryLifecycle, IOfficialRegistrationSnapshotQuery
{
    public async Task<SimulationHistorySnapshot?> FindAsync(
        Guid runId,
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var row = await db.SimulationRunResults.AsNoTracking()
            .Where(result => result.RunId == runId && result.RegistrationId == registrationId)
            .Select(result => new SimulationHistorySnapshot(
                result.Id,
                result.RunId,
                result.RegistrationId,
                result.Status,
                result.ResultSeconds,
                result.FinishedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
        return row;
    }

    public async Task<SimulationHistorySnapshot?> FindActiveAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return await db.SimulationRunResults.AsNoTracking()
            .Where(result => result.RegistrationId == registrationId
                             && result.Status == SimulationRunResultStatus.Active)
            .Select(result => new SimulationHistorySnapshot(
                result.Id,
                result.RunId,
                result.RegistrationId,
                result.Status,
                result.ResultSeconds,
                result.FinishedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task InvalidateActiveAsync(
        Guid registrationId,
        Guid? actorUserId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        var active = await db.SimulationRunResults
            .FirstOrDefaultAsync(
                result => result.RegistrationId == registrationId
                          && result.Status == SimulationRunResultStatus.Active,
                cancellationToken);
        active?.Invalidate(DateTime.UtcNow, actorUserId, reason);
    }

    public async Task SupersedeActiveAsync(
        Guid registrationId,
        Guid? supersededByResultId,
        CancellationToken cancellationToken = default)
    {
        var active = await db.SimulationRunResults
            .FirstOrDefaultAsync(
                result => result.RegistrationId == registrationId
                          && result.Status == SimulationRunResultStatus.Active,
                cancellationToken);
        active?.Supersede(DateTime.UtcNow, supersededByResultId);
    }

    public async Task AlignActiveWithOfficialAsync(
        Guid registrationId,
        decimal? resultSeconds,
        DateTime? finishedAtUtc,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var active = await db.SimulationRunResults
            .FirstOrDefaultAsync(
                result => result.RegistrationId == registrationId
                          && result.Status == SimulationRunResultStatus.Active,
                cancellationToken);
        if (active is null)
        {
            return;
        }

        if (resultSeconds is null || finishedAtUtc is null)
        {
            active.Invalidate(DateTime.UtcNow, actorUserId, SimulationRunResult.LeaderboardDeletedReason);
        }
        else if (!active.MatchesOfficial(resultSeconds, finishedAtUtc))
        {
            active.Supersede(DateTime.UtcNow, null);
        }
    }

    public async Task ReconcileAfterOfficialChangeAsync(
        Guid registrationId,
        Guid? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var official = await db.Registrations.AsNoTracking()
            .Where(registration => registration.Id == registrationId)
            .Select(registration => new { registration.ResultSeconds, registration.FinishedAtUtc })
            .FirstOrDefaultAsync(cancellationToken);
        if (official is null)
        {
            return;
        }

        await AlignActiveWithOfficialAsync(
            registrationId, official.ResultSeconds, official.FinishedAtUtc, actorUserId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<OfficialRegistrationSnapshot?> GetAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        return await db.Registrations.AsNoTracking()
            .Where(registration => registration.Id == registrationId)
            .Select(registration => new OfficialRegistrationSnapshot(
                registration.ResultSeconds,
                registration.FinishedAtUtc,
                registration.UpdatedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
