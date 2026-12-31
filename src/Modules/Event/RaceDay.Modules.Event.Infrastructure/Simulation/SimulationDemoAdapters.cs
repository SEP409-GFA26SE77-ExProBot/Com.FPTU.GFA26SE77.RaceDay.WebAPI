using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Simulation;

public sealed class ConfigurationSimulationDemoGate(IConfiguration configuration) : ISimulationDemoGate
{
    public bool Enabled => SimulationFeatureFlag.IsEnabled(configuration["Simulation:Enabled"]);

    public string? StartTimeZone => configuration["Simulation:StartTimeZone"];
}

public sealed class SimulationCandidateQuery(EventDbContext db, IStartScanExistsQuery startScans) : ISimulationCandidateQuery
{
    public async Task<IReadOnlyList<SimulationRegistrationState>> ListEligibleAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
    {
        var rows = await db.Registrations.AsNoTracking()
            .Where(SimulationEligibility.EligibleOnDistance(eventId, distanceId))
            .OrderBy(registration => registration.Id)
            .Select(registration => new
            {
                registration.Id,
                registration.EventId,
                registration.DistanceId,
                registration.BibNumber,
                registration.FullName,
                registration.Status,
                registration.RaceStatus,
                GunStartedAtUtc = registration.StartedAtUtc,
                registration.StartChipAtUtc,
                registration.FinishedAtUtc,
                registration.ResultSeconds,
                registration.RequiresTicketClaim,
                registration.CheckedInAtUtc,
                PresentAtUtc = registration.RequiresTicketClaim ? registration.CheckedInAtUtc : null,
                registration.KitCollectedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        var blocked = await startScans.FindRegistrationsWithScansAsync(
            rows.Select(row => row.Id).ToArray(),
            await StartCheckpointIdsAsync(distanceId, cancellationToken),
            cancellationToken);

        return rows
            .Where(row => !blocked.Contains(row.Id))
            .Select(row => Map(
                row.Id, row.EventId, row.DistanceId, row.BibNumber, row.FullName,
                row.Status, row.RaceStatus, row.GunStartedAtUtc, row.StartChipAtUtc,
                row.FinishedAtUtc, row.ResultSeconds, hasRealStartScan: false,
                row.RequiresTicketClaim, row.CheckedInAtUtc, row.PresentAtUtc, row.KitCollectedAtUtc))
            .ToList();
    }

    public async Task<SimulationRegistrationState?> GetAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var row = await db.Registrations.AsNoTracking()
            .Where(registration => registration.Id == registrationId)
            .Select(registration => new
            {
                registration.Id,
                registration.EventId,
                registration.DistanceId,
                registration.BibNumber,
                registration.FullName,
                registration.Status,
                registration.RaceStatus,
                GunStartedAtUtc = registration.StartedAtUtc,
                registration.StartChipAtUtc,
                registration.FinishedAtUtc,
                registration.ResultSeconds,
                registration.RequiresTicketClaim,
                registration.CheckedInAtUtc,
                PresentAtUtc = registration.RequiresTicketClaim ? registration.CheckedInAtUtc : null,
                registration.KitCollectedAtUtc
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        var blocked = await startScans.FindRegistrationsWithScansAsync(
            [row.Id],
            await StartCheckpointIdsAsync(row.DistanceId, cancellationToken),
            cancellationToken);
        return Map(
            row.Id, row.EventId, row.DistanceId, row.BibNumber, row.FullName,
            row.Status, row.RaceStatus, row.GunStartedAtUtc, row.StartChipAtUtc,
            row.FinishedAtUtc, row.ResultSeconds, blocked.Contains(row.Id),
            row.RequiresTicketClaim, row.CheckedInAtUtc, row.PresentAtUtc, row.KitCollectedAtUtc);
    }

    public async Task<IReadOnlyList<SimulationParticipantState>> ListDisplayedAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
    {
        var rows = await db.Registrations.AsNoTracking()
            .Where(registration => registration.EventId == eventId
                                   && registration.DistanceId == distanceId
                                   && registration.BibNumber != null
                                   && registration.BibNumber != ""
                                   && (registration.Status == RegistrationStatus.Confirmed
                                       || registration.Status == RegistrationStatus.Finished))
            .OrderBy(registration => registration.Id)
            .Select(registration => new
            {
                registration.Id,
                registration.EventId,
                registration.DistanceId,
                registration.BibNumber,
                registration.FullName,
                registration.Status,
                registration.RaceStatus,
                GunStartedAtUtc = registration.StartedAtUtc,
                registration.StartChipAtUtc,
                registration.FinishedAtUtc,
                registration.ResultSeconds,
                registration.RequiresTicketClaim,
                registration.CheckedInAtUtc,
                PresentAtUtc = registration.RequiresTicketClaim ? registration.CheckedInAtUtc : null,
                registration.KitCollectedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            return [];
        }

        var blocked = await startScans.FindRegistrationsWithScansAsync(
            rows.Select(row => row.Id).ToArray(),
            await StartCheckpointIdsAsync(distanceId, cancellationToken),
            cancellationToken);

        return rows.Select(row =>
        {
            var scan = blocked.Contains(row.Id);
            var state = Map(
                row.Id, row.EventId, row.DistanceId, row.BibNumber, row.FullName,
                row.Status, row.RaceStatus, row.GunStartedAtUtc, row.StartChipAtUtc,
                row.FinishedAtUtc, row.ResultSeconds, scan,
                row.RequiresTicketClaim, row.CheckedInAtUtc, row.PresentAtUtc, row.KitCollectedAtUtc);
            return new SimulationParticipantState(
                state.RegistrationId, state.EventId, state.DistanceId, state.Bib, state.FullName,
                state.Status, state.RaceStatus, state.GunStartedAtUtc, state.FinishedAtUtc, state.ResultSeconds,
                state.StartChipAtUtc, state.HasRealStartScan, state.RequiresTicketClaim, state.CheckedInAtUtc,
                state.PresentAtUtc, state.KitCollectedAtUtc,
                SimulationEligibility.CanEnter(state, eventId, distanceId));
        }).ToList();
    }

    public async Task<IReadOnlyList<SimulationAttendanceState>> ListAttendanceAsync(
        IReadOnlyCollection<Guid> registrationIds,
        CancellationToken cancellationToken = default)
    {
        if (registrationIds.Count == 0)
        {
            return [];
        }

        var ids = registrationIds.Distinct().ToArray();
        return await db.Registrations.AsNoTracking()
            .Where(registration => ids.Contains(registration.Id))
            .Select(registration => new SimulationAttendanceState(
                registration.Id,
                registration.RequiresTicketClaim,
                registration.CheckedInAtUtc,
                registration.RequiresTicketClaim ? registration.CheckedInAtUtc : null))
            .ToListAsync(cancellationToken);
    }

    private Task<List<Guid>> StartCheckpointIdsAsync(Guid distanceId, CancellationToken cancellationToken)
        => db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && checkpoint.Type == CheckpointType.Start)
            .Select(checkpoint => checkpoint.Id)
            .ToListAsync(cancellationToken);

    private static SimulationRegistrationState Map(
        Guid id,
        Guid eventId,
        Guid distanceId,
        string? bib,
        string fullName,
        RegistrationStatus status,
        RaceStatus raceStatus,
        DateTime? gunStartedAtUtc,
        DateTime? startChipAtUtc,
        DateTime? finishedAtUtc,
        decimal? resultSeconds,
        bool hasRealStartScan,
        bool requiresTicketClaim = false,
        DateTime? checkedInAtUtc = null,
        DateTime? presentAtUtc = null,
        DateTime? kitCollectedAtUtc = null)
        => new(
            id,
            eventId,
            distanceId,
            bib ?? "",
            fullName,
            status.ToString(),
            raceStatus.ToString(),
            gunStartedAtUtc,
            finishedAtUtc,
            resultSeconds,
            startChipAtUtc,
            hasRealStartScan,
            requiresTicketClaim,
            checkedInAtUtc,
            presentAtUtc,
            kitCollectedAtUtc);
}

public sealed class SimulationOfficialStartSource(EventDbContext db) : ISimulationOfficialStartSource
{
    public async Task<OfficialStartClocks?> GetClocksAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
    {
        var row = await (
            from distance in db.Distances.AsNoTracking()
            join race in db.RaceEvents.AsNoTracking() on distance.EventId equals race.Id
            where distance.EventId == eventId && distance.Id == distanceId
            select new { race.EventDate, distance.StartDate, distance.StartAt, race.StartTime }
        ).FirstOrDefaultAsync(cancellationToken);

        return row is null ? null : new OfficialStartClocks(row.StartDate ?? row.EventDate, row.StartAt, row.StartTime);
    }
}

public sealed class EfSimulationFinishWriter(
    EventDbContext db,
    ISimulationDemoGate gate,
    IStartScanExistsQuery startScans,
    ISimulationResultsPublicationQuery publication) : ISimulationFinishWriter
{
    public async Task<int> WriteAsync(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        string bib,
        DateTime finishUtc,
        decimal resultSeconds,
        CancellationToken cancellationToken = default)
    {
        if (!gate.Enabled)
        {
            throw new DomainException("Giả lập đang tắt.");
        }

        if (await publication.PublishedLockReasonAsync(eventId, distanceId, cancellationToken) is not null)
        {
            return 0;
        }

        var startCheckpointIds = await db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && checkpoint.Type == CheckpointType.Start)
            .Select(checkpoint => checkpoint.Id)
            .ToListAsync(cancellationToken);
        var scanned = await startScans.FindRegistrationsWithScansAsync(
            [registrationId], startCheckpointIds, cancellationToken);
        if (scanned.Contains(registrationId))
        {
            return 0;
        }

        var entity = await db.Registrations.FirstOrDefaultAsync(registration => registration.Id == registrationId, cancellationToken);
        if (entity is null)
        {
            return 0;
        }

        bool finished;
        try
        {
            finished = entity.Finish(finishUtc, resultSeconds);
        }
        finally
        {
            db.Entry(entity).State = EntityState.Detached;
        }

        if (!finished)
        {
            return 0;
        }

        // bib is the run's original bib. A registration changed to another bib does not match.
        // The predicate allows gun-only Running and still refuses chip, result, and a published leaderboard.
        // It does not assign StartedAtUtc or StartChipAtUtc.
        return await db.Registrations
            .Where(SimulationEligibility.CanUpdateFinish(registrationId, eventId, distanceId, bib))
            .Where(registration => !db.Distances.Any(distance =>
                distance.Id == registration.DistanceId
                && distance.EventId == registration.EventId
                && distance.ResultsPublished))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(registration => registration.FinishedAtUtc, finishUtc)
                .SetProperty(registration => registration.ResultSeconds, resultSeconds)
                .SetProperty(registration => registration.Status, RegistrationStatus.Finished)
                .SetProperty(registration => registration.RaceStatus, RaceStatus.Finished)
                .SetProperty(registration => registration.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
    }
}

public sealed class SimulationResultsPublicationQuery(EventDbContext db) : ISimulationResultsPublicationQuery
{
    public async Task<string?> PublishedLockReasonAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
    {
        var name = await db.Distances.AsNoTracking()
            .Where(distance => distance.Id == distanceId && distance.EventId == eventId && distance.ResultsPublished)
            .Select(distance => distance.Name)
            .FirstOrDefaultAsync(cancellationToken);
        return name is null ? null : EventDistance.ResultsLockedMessage(name);
    }
}

public sealed class EfSimulationPassageWriter(EventDbContext db, ISimulationDemoGate gate) : ISimulationPassageWriter
{
    public async Task WriteAsync(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        DateTime startUtc,
        IReadOnlyList<SimulationSplitDraft> splits,
        CancellationToken cancellationToken = default)
    {
        if (!gate.Enabled || splits.Count == 0)
        {
            return;
        }

        var start = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc);
        var externalIds = splits
            .Select(split => split.CheckpointExternalId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var byExternal = await db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && externalIds.Contains(checkpoint.ExternalId))
            .Select(checkpoint => new { checkpoint.Id, checkpoint.ExternalId })
            .ToListAsync(cancellationToken);

        var map = byExternal
            .GroupBy(row => row.ExternalId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);

        var added = false;
        foreach (var split in splits)
        {
            if (string.IsNullOrWhiteSpace(split.CheckpointExternalId))
            {
                continue;
            }

            var checkpointId = map.TryGetValue(split.CheckpointExternalId, out var known)
                ? known
                : StableCheckpointId(distanceId, split.CheckpointExternalId);

            var existing = await db.RegistrationCheckpointPassages
                .AsNoTracking()
                .AnyAsync(
                    passage => passage.RegistrationId == registrationId && passage.CheckpointId == checkpointId,
                    cancellationToken);
            if (existing)
            {
                continue;
            }

            double elapsed;
            try
            {
                elapsed = split.ElapsedSeconds;
                if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < 0)
                {
                    continue;
                }
            }
            catch
            {
                continue;
            }

            var passedAt = DateTime.SpecifyKind(start.AddSeconds(elapsed), DateTimeKind.Utc);
            await db.RegistrationCheckpointPassages.AddAsync(
                RegistrationCheckpointPassage.Create(
                    registrationId,
                    eventId,
                    distanceId,
                    checkpointId,
                    passedAt),
                cancellationToken);
            added = true;
        }

        if (added)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>Stable Guid when EventCheckpoint.ExternalId is missing for a map-course id.</summary>
    public static Guid StableCheckpointId(Guid distanceId, string externalId)
    {
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes($"{distanceId:N}:{externalId}"));
        return new Guid(bytes);
    }
}
