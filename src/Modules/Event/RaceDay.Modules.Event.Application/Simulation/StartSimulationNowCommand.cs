using FluentValidation;
using MediatR;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.Notifications;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Simulation;

/// <summary>
/// Kết quả sau khi đặt giờ xuất phát = bây giờ (giờ Việt Nam). EventDate = ngày xuất phát của cự ly,
/// EndAt = cut-off mới của cự ly, trong ngày EndDate (có thể là hôm sau).
/// </summary>
public sealed record SimulationStartNowDto(Guid EventId, Guid DistanceId, string EventDate, string StartAt, string? EndAt, string EndDate,
    /// <summary>Số VĐV chưa check-in vừa bị chuyển DNS.</summary>
    int DnsCount = 0);

/// <summary>
/// Organizer đặt ngày giờ xuất phát của cự ly = bây giờ + LeadMinutes theo giờ Việt Nam. Cự ly khác giữ nguyên ngày giờ, check-in và mốc đã xuất phát.
/// LeadMinutes = 0 để mốc xuất phát chính thức của mô phỏng (ngày của cự ly + StartAt) trùng lúc bấm; VĐV của cự ly chưa check-in
/// chuyển DNS ngay. Từ lúc bấm cự ly không nhận check-in nữa, kể cả VĐV được duyệt sau đó và khi khung giờ check-in còn mở,
/// LeadMinutes = <see cref="OpenCheckInLeadMinutes"/> để check-in nhân sự (mở 3 ngày trước xuất phát) mở ngay lúc bấm.
/// </summary>
public sealed record SimulationStartNowCommand(Guid EventId, Guid DistanceId, int LeadMinutes = 0)
    : IRequest<SimulationStartNowDto>
{
    /// <summary>Check-in nhân sự mở 3 ngày trước giờ xuất phát (StaffCheckInRules.OpensDaysBefore), nên +60 phút là đã mở.</summary>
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
    TimeProvider clock,
    IEventRegistrationRepository registrations,
    IRaceStatusChangeRepository changes,
    IOpsNotificationSink? notifications = null,
    ILogger<SimulationStartNowCommandHandler>? logger = null) : IRequestHandler<SimulationStartNowCommand, SimulationStartNowDto>
{
    public const string NotCheckedInDnsReason = "Chưa check-in khi BTC bấm «Xuất phát = bây giờ».";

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

        if (race.Status is RaceEventStatus.Completed or RaceEventStatus.Cancelled or RaceEventStatus.Suspended)
        {
            throw new DomainException("Giải đã kết thúc, bị huỷ hoặc bị đình chỉ: không đổi được giờ xuất phát.");
        }

        var utcNow = clock.GetUtcNow().UtcDateTime;
        var localStart = TimeZoneInfo.ConvertTimeFromUtc(utcNow, RaceLocalTime.Zone).AddMinutes(request.LeadMinutes);
        var date = DateOnly.FromDateTime(localStart);
        var time = new TimeOnly(localStart.Hour, localStart.Minute);

        race.RescheduleDistanceStart(request.DistanceId, date, time);
        if (request.LeadMinutes == 0)
        {
            race.MarkDistanceStarted(request.DistanceId, utcNow);
        }

        race.CloseRegistrationForRaceDay(utcNow);
        race.TryStartRace(utcNow);
        events.Update(race);

        var distance = race.GetDistance(request.DistanceId);
        var dns = request.LeadMinutes == 0 && !distance.ResultsPublished
            ? await MarkNotCheckedInDnsAsync(race, distance, userId, utcNow, RaceLocalTime.ToUtc(date, time), cancellationToken)
            : [];
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await RaceDayNotifier.SendAsync(notifications, logger, dns, cancellationToken);

        return new SimulationStartNowDto(
            race.Id, request.DistanceId, date.ToString("yyyy-MM-dd"), time.ToString("HH:mm"),
            distance.EndAt?.ToString("HH:mm"),
            distance.EndsOn(race.EventDate).ToString("yyyy-MM-dd"),
            dns.Count);
    }

    /// <summary>VĐV đã duyệt của cự ly, chưa check-in và chưa xuất phát → DNS, có lịch sử như khi BTC ghi tay.</summary>
    private async Task<List<OpsNotificationInput>> MarkNotCheckedInDnsAsync(
        RaceEvent race, EventDistance distance, Guid organizerId, DateTime utcNow, DateTime startUtc, CancellationToken cancellationToken)
    {
        var notices = new List<OpsNotificationInput>();
        foreach (var reg in await registrations.ListByEventAsync(race.Id, cancellationToken))
        {
            if (reg.DistanceId != distance.Id || reg.Status != RegistrationStatus.Confirmed
                || reg.RaceStatus != RaceStatus.NotStarted || reg.CheckedInAtUtc is not null
                || reg.StartChipAtUtc is not null || reg.FinishedAtUtc is not null || reg.ResultSeconds is not null)
            {
                continue;
            }

            var change = reg.ChangeRaceStatus(RaceStatus.DNS, NotCheckedInDnsReason, organizerId, utcNow, startUtc);
            registrations.Update(reg);
            await changes.AddAsync(change, cancellationToken);
            notices.Add(RaceDayNotifier.RaceStatus(reg, race.Name, distance.Name, change.Status, change.Reason, change.ChangedAtUtc));
        }

        return notices;
    }
}
