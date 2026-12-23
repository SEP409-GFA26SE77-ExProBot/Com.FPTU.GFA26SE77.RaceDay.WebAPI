using System.Runtime.ExceptionServices;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Simulation;

public sealed class EfSimulationAtomicFinishWriter(
    EventDbContext db,
    ISimulationDemoGate gate,
    IStartScanExistsQuery startScans,
    ISimulationResultsPublicationQuery publication) : ISimulationAtomicFinishWriter
{
    public async Task<int> CommitAsync(
        SimulationAtomicFinishRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!gate.Enabled)
        {
            throw new DomainException("Giả lập đang tắt.");
        }

        if (request.RunId == Guid.Empty)
        {
            throw new DomainException("RunId không hợp lệ.");
        }

        if (await publication.PublishedLockReasonAsync(request.EventId, request.DistanceId, cancellationToken) is not null)
        {
            return 0;
        }

        await EnsureNoRealStartScanAsync(request.RegistrationId, request.DistanceId, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var committed = false;
        try
        {
            var written = await WriteFinishAsync(request, cancellationToken);
            if (written != 1)
            {
                await RollbackQuietlyAsync(transaction);
                db.ChangeTracker.Clear();
                return 0;
            }

            await EnsureNoRealStartScanAsync(request.RegistrationId, request.DistanceId, cancellationToken);

            var details = await BuildDetailsAsync(request, cancellationToken);
            var header = SimulationRunResult.CreateActive(
                request.RunId,
                request.EventId,
                request.DistanceId,
                request.RegistrationId,
                request.Bib,
                request.RunnerName,
                request.DistanceKm,
                request.ResultSeconds,
                request.FinishSimMicroseconds,
                request.OfficialStartAtUtc,
                DateTime.UtcNow,
                request.CommittedByUserId,
                request.Seed,
                request.ExpectedCheckpointCount,
                details);

            db.SimulationRunResults.Add(header);
            db.SimulationRunCheckpointHistories.AddRange(details);
            await InsertMissingPassagesAsync(
                request.RegistrationId,
                request.EventId,
                request.DistanceId,
                request.OfficialStartAtUtc,
                request.Splits,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            committed = true;
            db.ChangeTracker.Clear();
            return 1;
        }
        catch (Exception ex)
        {
            if (!committed)
            {
                await RollbackQuietlyAsync(transaction);
            }

            db.ChangeTracker.Clear();
            ExceptionDispatchInfo.Capture(ex).Throw();
            throw;
        }
    }

    private async Task EnsureNoRealStartScanAsync(
        Guid registrationId,
        Guid distanceId,
        CancellationToken cancellationToken)
    {
        var startCheckpointIds = await db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && checkpoint.Type == CheckpointType.Start)
            .Select(checkpoint => checkpoint.Id)
            .ToListAsync(cancellationToken);
        var scanned = await startScans.FindRegistrationsWithScansAsync(
            [registrationId], startCheckpointIds, cancellationToken);
        if (scanned.Contains(registrationId))
        {
            throw new DomainException(SimulationEligibility.RealStartScanBlockedMessage);
        }
    }

    private async Task<int> WriteFinishAsync(
        SimulationAtomicFinishRequest request,
        CancellationToken cancellationToken)
    {
        var entity = await db.Registrations.FirstOrDefaultAsync(
            registration => registration.Id == request.RegistrationId, cancellationToken);
        if (entity is null)
        {
            return 0;
        }

        bool finished;
        try
        {
            finished = entity.Finish(request.FinishedAtUtc, request.ResultSeconds);
        }
        finally
        {
            db.Entry(entity).State = EntityState.Detached;
        }

        if (!finished)
        {
            return 0;
        }

        return await db.Registrations
            .Where(SimulationEligibility.CanUpdateFinish(
                request.RegistrationId, request.EventId, request.DistanceId, request.Bib))
            .Where(registration => !db.Distances.Any(distance =>
                distance.Id == registration.DistanceId
                && distance.EventId == registration.EventId
                && distance.ResultsPublished))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(registration => registration.FinishedAtUtc, request.FinishedAtUtc)
                .SetProperty(registration => registration.ResultSeconds, request.ResultSeconds)
                .SetProperty(registration => registration.Status, RegistrationStatus.Finished)
                .SetProperty(registration => registration.RaceStatus, RaceStatus.Finished)
                .SetProperty(registration => registration.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
    }

    private async Task<List<SimulationRunCheckpointHistory>> BuildDetailsAsync(
        SimulationAtomicFinishRequest request,
        CancellationToken cancellationToken)
    {
        var created = DateTime.UtcNow;
        var details = new List<SimulationRunCheckpointHistory>(request.Splits.Count);
        var resolved = await ResolveCheckpointIdsAsync(request.DistanceId, request.Splits, cancellationToken);
        for (var i = 0; i < request.Splits.Count; i++)
        {
            var split = request.Splits[i];
            if (split.SimMicroseconds is not long micros)
            {
                throw new DomainException("History cần SimMicroseconds gốc từ engine.");
            }

            var sequence = split.Sequence ?? i;
            var name = string.IsNullOrWhiteSpace(split.CheckpointName)
                ? split.CheckpointExternalId
                : split.CheckpointName;
            var type = string.IsNullOrWhiteSpace(split.CheckpointType) ? "cp" : split.CheckpointType;
            var km = split.CheckpointKm ?? 0;
            Guid? eventCheckpointId = split.EventCheckpointId
                ?? (resolved.TryGetValue(split.CheckpointExternalId, out var known) ? known : null);

            details.Add(SimulationRunCheckpointHistory.Create(
                split.CheckpointExternalId,
                eventCheckpointId,
                name,
                type,
                km,
                sequence,
                micros,
                request.OfficialStartAtUtc,
                created));
        }

        return details;
    }

    private async Task InsertMissingPassagesAsync(
        Guid registrationId,
        Guid eventId,
        Guid distanceId,
        DateTime startUtc,
        IReadOnlyList<SimulationSplitDraft> splits,
        CancellationToken cancellationToken)
    {
        if (splits.Count == 0)
        {
            return;
        }

        var map = await ResolveCheckpointIdsAsync(distanceId, splits, cancellationToken);
        var checkpointIds = splits
            .Where(split => !string.IsNullOrWhiteSpace(split.CheckpointExternalId))
            .Select(split => map.TryGetValue(split.CheckpointExternalId, out var known)
                ? known
                : EfSimulationPassageWriter.StableCheckpointId(distanceId, split.CheckpointExternalId))
            .Distinct()
            .ToList();

        var existing = await db.RegistrationCheckpointPassages.AsNoTracking()
            .Where(passage => passage.RegistrationId == registrationId && checkpointIds.Contains(passage.CheckpointId))
            .Select(passage => passage.CheckpointId)
            .ToListAsync(cancellationToken);
        var existingSet = existing.ToHashSet();

        foreach (var split in splits)
        {
            if (string.IsNullOrWhiteSpace(split.CheckpointExternalId))
            {
                continue;
            }

            var checkpointId = map.TryGetValue(split.CheckpointExternalId, out var known)
                ? known
                : EfSimulationPassageWriter.StableCheckpointId(distanceId, split.CheckpointExternalId);
            if (!existingSet.Add(checkpointId))
            {
                continue;
            }

            var passedAt = PassageTime(startUtc, split);
            db.RegistrationCheckpointPassages.Add(
                RegistrationCheckpointPassage.Create(
                    registrationId, eventId, distanceId, checkpointId, passedAt));
        }
    }

    private async Task<Dictionary<string, Guid>> ResolveCheckpointIdsAsync(
        Guid distanceId,
        IReadOnlyList<SimulationSplitDraft> splits,
        CancellationToken cancellationToken)
    {
        var externalIds = splits
            .Select(split => split.CheckpointExternalId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (externalIds.Count == 0)
        {
            return new Dictionary<string, Guid>(StringComparer.Ordinal);
        }

        var rows = await db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && externalIds.Contains(checkpoint.ExternalId))
            .Select(checkpoint => new { checkpoint.Id, checkpoint.ExternalId })
            .ToListAsync(cancellationToken);
        return rows
            .GroupBy(row => row.ExternalId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Id, StringComparer.Ordinal);
    }

    private static DateTime PassageTime(DateTime startUtc, SimulationSplitDraft split)
    {
        if (split.SimMicroseconds is long micros)
        {
            return SimulationHistoryClock.AddMicroseconds(startUtc, micros);
        }

        var elapsed = split.ElapsedSeconds;
        if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < 0)
        {
            throw new DomainException("Split checkpoint không hợp lệ.");
        }

        return DateTime.SpecifyKind(startUtc.AddSeconds(elapsed), DateTimeKind.Utc);
    }

    private static async Task RollbackQuietlyAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        catch
        {
            // Keep the original persistence exception. Cleanup still clears the tracker.
        }
    }
}
