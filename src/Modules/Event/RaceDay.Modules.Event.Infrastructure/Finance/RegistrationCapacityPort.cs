using MediatR;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Contracts.Finance;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Finance;

public sealed class RegistrationCapacityPort(EventDbContext db, IMediator mediator) : IRegistrationCapacityPort
{
    public async Task ReleaseSlotAsync(Guid registrationId, CancellationToken cancellationToken = default)
    {
        var reg = await db.Registrations.FirstOrDefaultAsync(x => x.Id == registrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        // Đã Cancelled (vd: hết hạn giữ chỗ / hủy chưa TT) thì slot đã được nhả trước đó — không trừ lần 2.
        if (reg.Status == RegistrationStatus.Cancelled)
        {
            return;
        }

        var race = await db.RaceEvents
            .Include(x => x.Distances)
            .FirstOrDefaultAsync(x => x.Id == reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var distance = race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId);
        distance?.DecrementRegistered();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkRegistrationCancelledAfterRefundAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
    {
        var reg = await db.Registrations.FirstOrDefaultAsync(x => x.Id == registrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        // Reject + refund (hoặc 0% vẫn hủy): Rejected → Cancelled, xóa BIB.
        reg.MarkCancelledAfterRefund();
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<bool> TryRestoreLateRegistrationAsync(
        Guid registrationId,
        CancellationToken cancellationToken = default)
        => mediator.Send(new RestoreLateRegistrationCommand(registrationId), cancellationToken);
}
