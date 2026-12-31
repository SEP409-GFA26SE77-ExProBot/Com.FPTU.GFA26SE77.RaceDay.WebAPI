using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>Runner presses «Tôi muốn check-in»: the check-in QR is issued from this moment. Idempotent.</summary>
public sealed record ActivateTicketCommand(Guid RegistrationId) : IRequest<RegistrationDto>;

public sealed class ActivateTicketCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    ISender sender,
    IProfileCompletenessQuery? profiles = null) : IRequestHandler<ActivateTicketCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(ActivateTicketCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken);
        if (reg is null || reg.RunnerUserId != userId)
        {
            throw new DomainException("Không tìm thấy đăng ký.");
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (race.Status == RaceEventStatus.Cancelled)
        {
            throw new DomainException("Giải đã hủy, không thể check-in.");
        }

        // Thành viên được đăng ký hộ và vé mua trước khi có quy định này bổ sung hồ sơ ở bước này.
        // Vé đã có QR thì không chặn lại, để VĐV mở được mã tại quầy.
        if (reg.CanActivateTicket)
        {
            await ProfileCompletenessGuard.EnsureAsync(profiles, userId, "lấy mã QR check-in", cancellationToken);
        }

        var now = DateTime.UtcNow;
        if (reg.CanActivateTicket && reg.CheckedInAtUtc is null)
        {
            race.Distances.FirstOrDefault(d => d.Id == reg.DistanceId)?.EnsureCheckInOpen(now);
        }

        if (reg.ActivateTicket(userId, now))
        {
            registrations.Update(reg);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await sender.Send(new GetMyRegistrationByIdQuery(reg.Id), cancellationToken);
    }
}
