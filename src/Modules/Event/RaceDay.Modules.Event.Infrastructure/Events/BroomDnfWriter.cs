using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Events;

public sealed class BroomDnfWriter(
    EventDbContext db,
    ILogger<BroomDnfWriter> logger,
    IOpsNotificationSink? notifications = null) : IBroomDnfWriter
{
    public async Task<IReadOnlyList<BroomDnfResult>> MarkDnfAsync(
        Guid eventId,
        IReadOnlyCollection<Guid> registrationIds,
        string reason,
        Guid actorUserId,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        if (registrationIds.Count == 0) return [];
        var ids = registrationIds.Distinct().ToArray();
        var registrations = await db.Registrations
            .Where(x => x.EventId == eventId
                        && ids.Contains(x.Id)
                        && x.Status == RegistrationStatus.Confirmed
                        && x.RaceStatus == RaceStatus.Running
                        && x.FinishedAtUtc == null)
            .ToListAsync(cancellationToken);

        var changed = new List<BroomDnfResult>();
        var notes = new List<(EventRegistration Reg, RaceStatusChange Change)>();
        foreach (var registration in registrations)
        {
            try
            {
                var change = registration.ChangeRaceStatus(RaceStatus.DNF, reason, actorUserId, nowUtc, null);
                db.RaceStatusChanges.Add(change);
                changed.Add(new BroomDnfResult(registration.Id, registration.BibNumber ?? string.Empty));
                notes.Add((registration, change));
            }
            catch (DomainException ex)
            {
                logger.LogWarning("Bỏ qua DNF xe chốt đoàn cho đăng ký {RegistrationId}: {Message}", registration.Id, ex.Message);
            }
        }

        if (changed.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            var race = await db.RaceEvents.AsNoTracking().Include(x => x.Distances)
                .FirstOrDefaultAsync(x => x.Id == eventId, cancellationToken);
            await RaceDayNotifier.SendAsync(notifications, logger,
                notes.Select(x => RaceDayNotifier.RaceStatus(x.Reg, race?.Name ?? string.Empty,
                    race?.Distances.FirstOrDefault(d => d.Id == x.Reg.DistanceId)?.Name,
                    RaceStatus.DNF, x.Change.Reason, x.Change.ChangedAtUtc)).ToList(),
                cancellationToken);
        }

        return changed;
    }
}
