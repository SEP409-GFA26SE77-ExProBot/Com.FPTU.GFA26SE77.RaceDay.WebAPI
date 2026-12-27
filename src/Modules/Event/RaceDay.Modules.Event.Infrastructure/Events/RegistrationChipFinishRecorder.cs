using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class RegistrationChipFinishRecorder(
    EventDbContext db,
    ISimulationHistoryLifecycle? history = null) : IRegistrationChipFinishRecorder
{
    public async Task<bool> RecordAsync(
        Guid registrationId,
        Guid eventId,
        DateTime? startedAtUtc,
        DateTime finishedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var registration = await db.Registrations
            .FirstOrDefaultAsync(r => r.Id == registrationId && r.EventId == eventId, cancellationToken);
        if (registration is null) return false;

        // Recover a delayed/previously failed Start write from the persisted scan.
        var changed = startedAtUtc.HasValue && registration.RecordChipStart(startedAtUtc.Value);
        var finished = registration.RecordChipFinish(finishedAtUtc);
        changed |= finished;
        if (!changed) return false;

        await using var transaction = db.Database.CurrentTransaction is null
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;
        try
        {
            if (finished && history is not null)
            {
                await history.AlignActiveWithOfficialAsync(
                    registrationId, registration.ResultSeconds, registration.FinishedAtUtc, null, cancellationToken);
            }

            await db.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            db.ChangeTracker.Clear();
            throw;
        }

        return true;
    }
}
