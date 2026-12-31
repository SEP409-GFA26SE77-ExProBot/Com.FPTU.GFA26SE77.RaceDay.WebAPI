using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record DistanceResultsPublishStatusDto(
    Guid DistanceId,
    string Name,
    double DistanceKm,
    bool ResultsPublished,
    DateTime? ResultsPublishedAtUtc,
    int FinishedCount);

public sealed record GetDistanceResultsPublishStatusQuery(
    Guid EventId,
    Guid DistanceId) : IRequest<DistanceResultsPublishStatusDto>;

public sealed record SetDistanceResultsPublishedCommand(
    Guid EventId,
    Guid DistanceId,
    bool Published) : IRequest<DistanceResultsPublishStatusDto>;

public sealed class SetDistanceResultsPublishedCommandValidator
    : AbstractValidator<SetDistanceResultsPublishedCommand>
{
    public SetDistanceResultsPublishedCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.DistanceId).NotEmpty();
    }
}

public sealed class GetDistanceResultsPublishStatusQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetDistanceResultsPublishStatusQuery, DistanceResultsPublishStatusDto>
{
    public async Task<DistanceResultsPublishStatusDto> Handle(
        GetDistanceResultsPublishStatusQuery request,
        CancellationToken cancellationToken)
    {
        var race = await LoadAuthorizedEventAsync(
            request.EventId, events, currentUser, cancellationToken);
        var distance = race.GetDistance(request.DistanceId);
        var finished = await CountFinishedAsync(
            registrations, request.EventId, request.DistanceId, cancellationToken);
        return ToDto(distance, finished);
    }

    internal static async Task<Domain.Events.RaceEvent> LoadAuthorizedEventAsync(
        Guid eventId,
        IRaceEventRepository events,
        ICurrentUserAccessor currentUser,
        CancellationToken cancellationToken)
    {
        var actor = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        if (!currentUser.IsAdmin && race.OrganizerUserId != actor)
        {
            throw new DomainException("Bạn không có quyền quản lý kết quả của giải này.");
        }

        return race;
    }

    internal static async Task<int> CountFinishedAsync(
        IEventRegistrationRepository registrations,
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken)
    {
        var all = await registrations.ListByEventAsync(eventId, cancellationToken);
        return all.Count(r =>
            r.DistanceId == distanceId
            && r.Status == RegistrationStatus.Finished
            && r.RaceStatus == RaceStatus.Finished
            && r.ResultSeconds.HasValue);
    }

    internal static DistanceResultsPublishStatusDto ToDto(
        Domain.Events.EventDistance distance,
        int finishedCount) =>
        new(
            distance.Id,
            distance.Name,
            distance.DistanceKm,
            distance.ResultsPublished,
            distance.ResultsPublishedAtUtc,
            finishedCount);
}

/// <summary>
/// Công bố: tạo danh sách trúng giải (nếu cự ly chưa có). Hủy công bố: xóa danh sách trúng giải, bị chặn khi BTC
/// đã chuyển tiền thưởng cho ít nhất một VĐV của cự ly.
/// </summary>
public sealed class SetDistanceResultsPublishedCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventPrizeRepository prizes,
    IEventPrizeAwardRepository prizeAwards,
    IEventUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IEventBus eventBus,
    DistanceCloseOut closeOut,
    RaceNotificationService? notificationService = null)
    : IRequestHandler<SetDistanceResultsPublishedCommand, DistanceResultsPublishStatusDto>
{
    public async Task<DistanceResultsPublishStatusDto> Handle(
        SetDistanceResultsPublishedCommand request,
        CancellationToken cancellationToken)
    {
        var race = await GetDistanceResultsPublishStatusQueryHandler.LoadAuthorizedEventAsync(
            request.EventId, events, currentUser, cancellationToken);
        var distance = race.GetDistance(request.DistanceId);
        var now = DateTime.UtcNow;
        var existingAwards = await prizeAwards.ListByDistanceAsync(distance.Id, cancellationToken);
        IReadOnlyList<Domain.Prizes.EventPrizeAward> createdAwards = [];
        IReadOnlyList<EventRegistration>? loadedRegistrations = null;
        IReadOnlyList<ClosedRunner> closedRunners = [];

        if (request.Published)
        {
            distance.PublishResults(now);
            // Cự ly công bố trước khi có tính năng trao giải (hoặc chưa có ai trúng): tính lúc này.
            if (existingAwards.Count == 0)
            {
                var eventPrizes = await prizes.ListByEventAsync(race.Id, cancellationToken);
                loadedRegistrations = await registrations.ListByEventAsync(race.Id, cancellationToken);
                createdAwards = PrizeAwarding.Compute(distance.Id, eventPrizes, loadedRegistrations, now);
                await prizeAwards.AddRangeAsync(createdAwards, cancellationToken);
            }

            // Công bố kết quả = cự ly đã chạy xong; chưa có ai hoàn thành thì chưa coi là kết thúc.
            loadedRegistrations ??= await registrations.ListByEventAsync(race.Id, cancellationToken);
            if (loadedRegistrations.Any(r => r.DistanceId == distance.Id && r.Status == RegistrationStatus.Finished))
            {
                race.FinishDistance(distance.Id, DistanceCompletion.DistancesWithRunners(loadedRegistrations), now);
                closedRunners = await closeOut.ApplyAsync(distance, loadedRegistrations, now, null, cancellationToken);
            }
        }
        else
        {
            if (existingAwards.Any(a => a.HasBeenPaid))
            {
                throw new DomainException(
                    $"Đã có VĐV cự ly «{distance.Name}» được chuyển tiền thưởng nên không thể hủy công bố kết quả.");
            }

            prizeAwards.RemoveRange(existingAwards);
            distance.UnpublishResults();
        }

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await closeOut.NotifyAsync(race, distance, closedRunners, cancellationToken);
        if (request.Published && notificationService is not null)
        {
            loadedRegistrations ??= await registrations.ListByEventAsync(race.Id, cancellationToken);
            await notificationService.NotifyResultsPublishedAsync(
                race, distance, loadedRegistrations, now, cancellationToken);
        }
        if (createdAwards.Count > 0)
        {
            await EventAudit.PublishAsync(eventBus, EventAudit.PrizeAwardsCreated, currentUser.UserId!.Value,
                "EventDistance", distance.Id,
                new { request.EventId, distanceName = distance.Name, count = createdAwards.Count }, cancellationToken);
        }
        else if (!request.Published && existingAwards.Count > 0)
        {
            await EventAudit.PublishAsync(eventBus, EventAudit.PrizeAwardsCleared, currentUser.UserId!.Value,
                "EventDistance", distance.Id,
                new { request.EventId, distanceName = distance.Name, count = existingAwards.Count }, cancellationToken);
        }

        var finished = await GetDistanceResultsPublishStatusQueryHandler.CountFinishedAsync(
            registrations, request.EventId, request.DistanceId, cancellationToken);
        await EventAudit.PublishAsync(eventBus,
            request.Published ? EventAudit.ResultsPublished : EventAudit.ResultsUnpublished,
            currentUser.UserId!.Value, "EventDistance", distance.Id,
            new { request.EventId, distanceName = distance.Name, finished }, cancellationToken);
        return GetDistanceResultsPublishStatusQueryHandler.ToDto(distance, finished);
    }
}
