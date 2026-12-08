using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Simulation;

/// <summary>Kết quả sau khi đặt giờ xuất phát = bây giờ (giờ Việt Nam).</summary>
public sealed record SimulationStartNowDto(Guid EventId, Guid DistanceId, string EventDate, string StartAt);

/// <summary>
/// Organizer đặt ngày giải = hôm nay và giờ xuất phát của cự ly = bây giờ + LeadMinutes theo giờ Việt Nam:
/// LeadMinutes = 0 để mốc xuất phát chính thức của mô phỏng (EventDate + StartAt) trùng lúc bấm,
/// LeadMinutes = <see cref="OpenCheckInLeadMinutes"/> để check-in nhân sự (mở 1 giờ trước xuất phát) mở ngay lúc bấm.
/// </summary>
public sealed record SimulationStartNowCommand(Guid EventId, Guid DistanceId, int LeadMinutes = 0)
    : IRequest<SimulationStartNowDto>
{
    /// <summary>Check-in nhân sự mở 1 giờ trước giờ xuất phát (PositioningAccess.RaceDayOpensAt).</summary>
    public const int OpenCheckInLeadMinutes = 60;
}

public sealed class SimulationStartNowCommandValidator : AbstractValidator<SimulationStartNowCommand>
{
    public SimulationStartNowCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.DistanceId).NotEmpty();
        RuleFor(x => x.LeadMinutes).InclusiveBetween(0, 24 * 60);
    }
}

public sealed class SimulationStartNowCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    ISimulationDemoGate gate,
    IEventUnitOfWork unitOfWork,
    TimeProvider clock) : IRequestHandler<SimulationStartNowCommand, SimulationStartNowDto>
{
    public async Task<SimulationStartNowDto> Handle(SimulationStartNowCommand request, CancellationToken cancellationToken)
    {
        if (!gate.Enabled)
        {
            throw new DomainException("Mô phỏng chưa được bật trên máy chủ.");
        }

        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var utcNow = clock.GetUtcNow().UtcDateTime;
        var localStart = TimeZoneInfo.ConvertTimeFromUtc(utcNow, RaceLocalTime.Zone).AddMinutes(request.LeadMinutes);
        var date = DateOnly.FromDateTime(localStart);
        var time = new TimeOnly(localStart.Hour, localStart.Minute);

        race.RescheduleDistanceStart(request.DistanceId, date, time);
        race.CloseRegistrationForRaceDay(utcNow);
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SimulationStartNowDto(
            race.Id, request.DistanceId, date.ToString("yyyy-MM-dd"), time.ToString("HH:mm"));
    }
}
