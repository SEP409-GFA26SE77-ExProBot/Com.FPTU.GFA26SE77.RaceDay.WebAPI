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
    public async Task CancelForRefundAsync(Guid registrationId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        // Serialize retries for this registration, and save cancellation + slot release together.
        var reg = await db.Registrations.FromSqlInterpolated(
                $"SELECT * FROM event.event_registrations WHERE \"Id\" = {registrationId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        await db.Entry(reg).ReloadAsync(cancellationToken);
        if (reg.Status != RegistrationStatus.Cancelled)
        {
            var distance = await db.Distances.FromSqlInterpolated(
                    $"SELECT * FROM event.event_distances WHERE \"Id\" = {reg.DistanceId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new DomainException("Không tìm thấy cự ly.");
            await db.Entry(distance).ReloadAsync(cancellationToken);
            distance.DecrementRegistered();
            reg.MarkCancelledAfterRefund("Đã hủy vé");
            await db.SaveChangesAsync(cancellationToken);
        }
        if (reg.GroupId is { } groupId && !await db.Registrations.AnyAsync(
            x => x.GroupId == groupId && x.Status != RegistrationStatus.Cancelled, cancellationToken))
        {
            var group = await db.RegistrationGroups.FirstOrDefaultAsync(x => x.Id == groupId, cancellationToken)
                ?? throw new DomainException("Không tìm thấy nhóm đăng ký.");
            group.MarkCancelledAfterRefund();
            await db.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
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
