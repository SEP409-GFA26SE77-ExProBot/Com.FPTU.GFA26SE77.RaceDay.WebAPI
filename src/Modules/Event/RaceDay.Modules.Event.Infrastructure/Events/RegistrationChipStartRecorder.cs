using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

/// <summary>Stores the earliest Start-checkpoint crossing as the registration's chip start.</summary>
public sealed class RegistrationChipStartRecorder(EventDbContext db) : IRegistrationChipStartRecorder
{
    public async Task<bool> RecordAsync(
        Guid registrationId,
        Guid eventId,
        DateTime crossedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var registration = await db.Registrations
            .FirstOrDefaultAsync(r => r.Id == registrationId && r.EventId == eventId, cancellationToken);
        if (registration is null || !registration.RecordChipStart(crossedAtUtc))
        {
            return false;
        }

        await db.SaveChangesAsync(cancellationToken);
        return true;
    }
}
