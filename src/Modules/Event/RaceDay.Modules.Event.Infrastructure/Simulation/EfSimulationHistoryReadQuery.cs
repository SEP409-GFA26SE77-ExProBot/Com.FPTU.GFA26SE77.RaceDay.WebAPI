using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Simulation;

public sealed class EfSimulationHistoryReadQuery(EventDbContext db) : ISimulationHistoryReadQuery
{
    public async Task<SimulationCommittedRunPage?> ListCommittedRunsAsync(
        Guid eventId,
        Guid distanceId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (!await DistanceExistsAsync(eventId, distanceId, cancellationToken))
        {
            return null;
        }

        var grouped = db.SimulationRunResults.AsNoTracking()
            .Where(row => row.EventId == eventId && row.DistanceId == distanceId)
            .GroupBy(row => row.RunId)
            .Select(group => new
            {
                RunId = group.Key,
                Seed = group.Max(row => row.Seed),
                OfficialStartAtUtc = group.Min(row => row.OfficialStartAtUtc),
                CommittedAtUtc = group.Max(row => row.CommittedAtUtc),
                RunnerCount = group.Count(),
                ActiveCount = group.Count(row => row.Status == SimulationRunResultStatus.Active),
                InvalidatedCount = group.Count(row => row.Status == SimulationRunResultStatus.Invalidated),
                SupersededCount = group.Count(row => row.Status == SimulationRunResultStatus.Superseded)
            });

        var total = await grouped.CountAsync(cancellationToken);
        var items = await grouped
            .OrderByDescending(row => row.CommittedAtUtc)
            .ThenBy(row => row.RunId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(row => new SimulationCommittedRunDto(
                row.RunId,
                eventId,
                distanceId,
                row.Seed,
                row.OfficialStartAtUtc,
                row.CommittedAtUtc,
                row.RunnerCount,
                row.ActiveCount,
                row.InvalidatedCount,
                row.SupersededCount))
            .ToListAsync(cancellationToken);

        return new SimulationCommittedRunPage(eventId, distanceId, items, page, pageSize, total);
    }

    public async Task<SimulationRunRunnerResultPage?> ListRunResultsAsync(
        Guid runId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var scope = await db.SimulationRunResults.AsNoTracking()
            .Where(row => row.RunId == runId)
            .Select(row => new { row.EventId, row.DistanceId })
            .FirstOrDefaultAsync(cancellationToken);
        if (scope is null)
        {
            return null;
        }

        var query = db.SimulationRunResults.AsNoTracking().Where(row => row.RunId == runId);
        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(row => row.BibNumber)
            .ThenBy(row => row.RegistrationId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new SimulationRunRunnerResultPage(
            runId,
            scope.EventId,
            scope.DistanceId,
            rows.Select(ToRunnerResult).ToList(),
            page,
            pageSize,
            total);
    }

    public async Task<SimulationRunnerHistoryPage?> GetRunnerHistoryAsync(
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        Guid? runId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var registration = await db.Registrations.AsNoTracking()
            .Where(row => row.Id == registrationId && row.EventId == eventId && row.DistanceId == distanceId)
            .Select(row => new { row.BibNumber, row.FullName, row.ResultSeconds, row.FinishedAtUtc })
            .FirstOrDefaultAsync(cancellationToken);
        if (registration is null)
        {
            return null;
        }

        var query = db.SimulationRunResults.AsNoTracking()
            .Where(row => row.EventId == eventId
                          && row.DistanceId == distanceId
                          && row.RegistrationId == registrationId);
        if (runId is Guid selected)
        {
            query = query.Where(row => row.RunId == selected);
        }

        var total = await query.CountAsync(cancellationToken);
        if (runId is not null && total == 0)
        {
            return null;
        }

        var rows = await query
            .OrderByDescending(row => row.CommittedAtUtc)
            .ThenBy(row => row.RunId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var checkpoints = await LoadCheckpointsAsync(rows.Select(row => row.Id).ToList(), cancellationToken);
        var runs = rows.Select(row => ToHistoryRun(row, checkpoints)).ToList();
        // Official status belongs to the registration, not to the current page or RunId filter.
        var officialHistory = await FindOfficialHistoryAsync(
            eventId, distanceId, registrationId, registration.ResultSeconds, registration.FinishedAtUtc, cancellationToken);
        var officialStatus = ResolveOfficialHistoryStatus(
            registration.ResultSeconds, registration.FinishedAtUtc, officialHistory);

        return new SimulationRunnerHistoryPage(
            eventId,
            distanceId,
            registrationId,
            registration.BibNumber ?? string.Empty,
            registration.FullName,
            registration.ResultSeconds,
            registration.FinishedAtUtc,
            officialStatus,
            runs,
            page,
            pageSize,
            total);
    }

    public async Task<SimulationRunnerCheckpointHistoryDto?> GetRunnerCheckpointsAsync(
        Guid runId,
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var row = await db.SimulationRunResults.AsNoTracking()
            .FirstOrDefaultAsync(
                result => result.RunId == runId && result.RegistrationId == registrationId,
                cancellationToken);
        if (row is null)
        {
            return null;
        }

        var checkpoints = await LoadCheckpointsAsync([row.Id], cancellationToken);
        var details = checkpoints.GetValueOrDefault(row.Id) ?? [];
        return new SimulationRunnerCheckpointHistoryDto(
            row.RunId,
            row.EventId,
            row.DistanceId,
            row.RegistrationId,
            row.BibNumber,
            row.RunnerName,
            row.Status.ToString(),
            Completeness(row, details.Count),
            row.ExpectedCheckpointCount,
            row.RecordedCheckpointCount,
            row.CommittedAtUtc,
            details);
    }

    public Task<Guid?> FindEventIdByRunAsync(Guid runId, CancellationToken cancellationToken = default)
        => db.SimulationRunResults.AsNoTracking()
            .Where(row => row.RunId == runId)
            .Select(row => (Guid?)row.EventId)
            .FirstOrDefaultAsync(cancellationToken);

    private Task<bool> DistanceExistsAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken)
        => db.Distances.AsNoTracking().AnyAsync(
            distance => distance.Id == distanceId && distance.EventId == eventId, cancellationToken);

    private async Task<Dictionary<Guid, List<SimulationHistoryCheckpointDto>>> LoadCheckpointsAsync(
        IReadOnlyList<Guid> resultIds,
        CancellationToken cancellationToken)
    {
        if (resultIds.Count == 0)
        {
            return [];
        }

        var details = await db.SimulationRunCheckpointHistories.AsNoTracking()
            .Where(row => resultIds.Contains(row.SimulationRunResultId))
            .OrderBy(row => row.SimulationRunResultId)
            .ThenBy(row => row.Sequence)
            .Select(row => new
            {
                row.SimulationRunResultId,
                Dto = new SimulationHistoryCheckpointDto(
                    row.CheckpointExternalId,
                    row.EventCheckpointId,
                    row.CheckpointName,
                    row.CheckpointType,
                    row.CheckpointKm,
                    row.Sequence,
                    row.SimMicroseconds,
                    row.PassedAtUtc)
            })
            .ToListAsync(cancellationToken);

        return details
            .GroupBy(row => row.SimulationRunResultId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Dto).ToList());
    }

    private static SimulationRunRunnerResultDto ToRunnerResult(SimulationRunResult row)
        => new(
            row.RunId,
            row.EventId,
            row.DistanceId,
            row.RegistrationId,
            row.BibNumber,
            row.RunnerName,
            row.DistanceKm,
            row.Seed,
            row.OfficialStartAtUtc,
            row.FinishedAtUtc,
            row.ResultSeconds,
            row.FinishSimMicroseconds,
            row.CommittedAtUtc,
            row.ExpectedCheckpointCount,
            row.RecordedCheckpointCount,
            Completeness(row, row.RecordedCheckpointCount),
            row.Status.ToString(),
            row.InvalidatedAtUtc,
            row.InvalidationReason,
            row.SupersededAtUtc,
            row.SupersededByResultId);

    private static SimulationRunnerHistoryRunDto ToHistoryRun(
        SimulationRunResult row,
        IReadOnlyDictionary<Guid, List<SimulationHistoryCheckpointDto>> checkpoints)
    {
        var details = checkpoints.GetValueOrDefault(row.Id) ?? [];
        return new SimulationRunnerHistoryRunDto(
            row.RunId,
            row.EventId,
            row.DistanceId,
            row.RegistrationId,
            row.BibNumber,
            row.RunnerName,
            row.DistanceKm,
            row.Seed,
            row.OfficialStartAtUtc,
            row.FinishedAtUtc,
            row.ResultSeconds,
            row.FinishSimMicroseconds,
            row.CommittedAtUtc,
            row.ExpectedCheckpointCount,
            row.RecordedCheckpointCount,
            Completeness(row, details.Count),
            row.Status.ToString(),
            row.InvalidatedAtUtc,
            row.InvalidationReason,
            row.SupersededAtUtc,
            row.SupersededByResultId,
            details);
    }

    private static string Completeness(SimulationRunResult row, int detailCount)
    {
        if (detailCount == 0 || row.RecordedCheckpointCount == 0)
        {
            return SimulationHistoryCompleteness.Unavailable;
        }

        return detailCount >= row.ExpectedCheckpointCount
               && row.RecordedCheckpointCount >= row.ExpectedCheckpointCount
            ? SimulationHistoryCompleteness.Complete
            : SimulationHistoryCompleteness.Incomplete;
    }

    /// <summary>
    /// Loads at most one Active history row for this registration. Pagination and RunId filters
    /// must not change which history is compared with the official result.
    /// An Active row is used only when <see cref="SimulationRunResult.MatchesOfficial"/> holds.
    /// </summary>
    private async Task<SimulationRunResult?> FindOfficialHistoryAsync(
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        decimal? officialSeconds,
        DateTime? officialFinished,
        CancellationToken cancellationToken)
    {
        if (officialSeconds is null || officialFinished is null)
        {
            return null;
        }

        var active = await db.SimulationRunResults.AsNoTracking()
            .Where(row => row.EventId == eventId
                          && row.DistanceId == distanceId
                          && row.RegistrationId == registrationId
                          && row.Status == SimulationRunResultStatus.Active)
            .FirstOrDefaultAsync(cancellationToken);

        return active is not null && active.MatchesOfficial(officialSeconds, officialFinished)
            ? active
            : null;
    }

    private static string ResolveOfficialHistoryStatus(
        decimal? officialSeconds,
        DateTime? officialFinished,
        SimulationRunResult? officialHistory)
    {
        if (officialSeconds is null || officialFinished is null || officialHistory is null)
        {
            return SimulationHistoryCompleteness.Unavailable;
        }

        return Completeness(officialHistory, officialHistory.RecordedCheckpointCount);
    }
}
