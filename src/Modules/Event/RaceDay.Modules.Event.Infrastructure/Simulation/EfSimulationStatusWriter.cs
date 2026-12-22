using RaceDay.Modules.Event.Domain.Events;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Simulation;

public sealed class EfSimulationStatusWriter(
    EventDbContext db,
    ISimulationDemoGate gate,
    ISimulationResultsPublicationQuery publication,
    IStartScanExistsQuery startScans) : ISimulationStatusWriter
{
    public async Task<SimulationCommitItemResult> WriteAsync(Guid eventId, Guid distanceId,
        SimulationFinishDraft draft, CancellationToken cancellationToken = default)
    {
        if (!gate.Enabled) throw new DomainException("Giả lập đang tắt.");
        var decision = draft.Decision ?? throw new DomainException("Thiếu quyết định.");
        if (!Enum.TryParse<RaceStatus>(decision.Status, out var target)
            || target is not (RaceStatus.DNF or RaceStatus.DNS or RaceStatus.DQ))
            throw new DomainException("Quyết định không hợp lệ.");

        var locked = await publication.PublishedLockReasonAsync(eventId, distanceId, cancellationToken);
        if (locked is not null)
            return Result(SimulationCommitOutcomes.Skipped, locked);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var row = await db.Registrations.AsNoTracking().SingleOrDefaultAsync(x => x.Id == draft.RegistrationId, cancellationToken);
        if (row is null || row.EventId != eventId || row.DistanceId != distanceId || row.BibNumber != draft.Bib)
            return Result(SimulationCommitOutcomes.Skipped, "Đăng ký, cự ly hoặc BIB đã thay đổi.");
        // Durable source identity makes a retry after an uncertain response idempotent.
        if (row.RaceStatus == target && await db.RaceStatusChanges.AsNoTracking().AnyAsync(
                x => x.RegistrationId == row.Id && x.SimulationRunId == decision.RunId && x.Status == target, cancellationToken))
            return Result(SimulationCommitOutcomes.CommittedThisRun);

        var startCheckpointIds = await db.Checkpoints.AsNoTracking()
            .Where(checkpoint => checkpoint.DistanceId == distanceId && checkpoint.Type == CheckpointType.Start)
            .Select(checkpoint => checkpoint.Id)
            .ToListAsync(cancellationToken);
        var scanned = await startScans.FindRegistrationsWithScansAsync(
            [row.Id], startCheckpointIds, cancellationToken);
        var blocked = SimulationEligibility.RaceDecisionBlockReason(row, scanned.Contains(row.Id));
        if (blocked is not null)
            return Result(SimulationCommitOutcomes.Skipped, blocked);

        var audit = row.ApplySimulationDecision(target, decision.Reason, decision.ActorId,
            decision.ChangedAtUtc, decision.RunId, decision.CheckpointId);
        var affected = await db.Registrations
            .Where(SimulationEligibility.CanUpdateRaceDecision(row.Id, eventId, distanceId, draft.Bib))
            .Where(x => !db.Distances.Any(distance =>
                distance.Id == x.DistanceId && distance.EventId == x.EventId && distance.ResultsPublished))
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.RaceStatus, target)
                .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow), cancellationToken);
        if (affected != 1)
        {
            var lockedNow = await publication.PublishedLockReasonAsync(eventId, distanceId, cancellationToken);
            return Result(
                lockedNow is null ? SimulationCommitOutcomes.Retryable : SimulationCommitOutcomes.Skipped,
                lockedNow ?? "Đăng ký vừa thay đổi, hãy tải lại.");
        }

        db.RaceStatusChanges.Add(audit);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            // A failed item must not leave its audit pending in the next item's transaction.
            db.Entry(audit).State = EntityState.Detached;
        }
        return Result(SimulationCommitOutcomes.CommittedThisRun);

        SimulationCommitItemResult Result(string outcome, string? reason = null)
            => new(draft.RegistrationId, outcome, reason, null);
    }
}
