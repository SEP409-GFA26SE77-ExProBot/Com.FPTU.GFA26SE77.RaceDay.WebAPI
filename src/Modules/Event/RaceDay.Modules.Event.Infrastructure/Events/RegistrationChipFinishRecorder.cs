using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class RegistrationChipFinishRecorder(EventDbContext db) : IRegistrationChipFinishRecorder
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
        changed |= registration.RecordChipFinish(finishedAtUtc);
        if (!changed) return false;

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
