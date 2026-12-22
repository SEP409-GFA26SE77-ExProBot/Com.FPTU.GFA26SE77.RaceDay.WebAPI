using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Contracts.Profiles;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

public sealed class ClaimedRunnerProfileQuery(EventDbContext db) : IClaimedRunnerProfileQuery
{
    public Task<ClaimedRunnerProfile?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
        => db.Registrations.AsNoTracking()
            .Where(r => r.RequiresTicketClaim && r.ParticipantUserId == userId && r.ClaimedAtUtc != null
                && !r.TicketSuspended
                && (r.Status == RegistrationStatus.PendingApproval || r.Status == RegistrationStatus.Confirmed
                    || r.Status == RegistrationStatus.Finished)
                && db.RaceEvents.Any(e => e.Id == r.EventId && e.Status != RaceEventStatus.Cancelled))
            .OrderByDescending(r => r.ClaimedAtUtc).ThenByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id)
            .Select(r => new ClaimedRunnerProfile(r.RecipientEmailNormalized!, r.FullName, r.Phone,
                r.DateOfBirth, r.Gender, r.IdNumber))
            .FirstOrDefaultAsync(cancellationToken);
}
