using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

public sealed class WaitingTicketClaimer(EventDbContext db, IUserRepository accounts,
    IEventRegistrationRepository registrations, ILogger<WaitingTicketClaimer> logger) : IWaitingTicketClaimer
{
    public async Task ClaimMineAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(userId, cancellationToken);
        if (account is not { EmailVerified: true, Status: UserStatus.Active }) return;

        var email = TicketClaimPolicy.Normalize(account.Email);
        var waiting = await db.Registrations
            .Where(r => r.RequiresTicketClaim && r.IsProxy && r.ParticipantUserId == null && !r.TicketSuspended
                && r.RecipientEmailNormalized == email
                && (r.Status == RegistrationStatus.PendingApproval || r.Status == RegistrationStatus.Confirmed)
                && db.RaceEvents.Any(e => e.Id == r.EventId && e.Status != RaceEventStatus.Cancelled))
            .ToListAsync(cancellationToken);

        foreach (var reg in waiting)
        {
            if (!await TicketAutoClaim.TryClaimAsync(reg, account, registrations, DateTime.UtcNow, cancellationToken)) continue;
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) // gồm cả lưu trùng lúc (DbUpdateConcurrencyException): lần mở sau gắn tiếp
            {
                db.ChangeTracker.Clear();
                logger.LogInformation("Ticket {RegistrationId} was not attached ({FailureType}); it will be retried.",
                    reg.Id, ex.GetType().Name);
                return;
            }
        }
    }
}
