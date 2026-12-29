using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Simulation;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>Payload for adding or replacing a runner's leaderboard result.</summary>
public sealed record UpsertLeaderboardResultRequest
{
    public required Guid UserId { get; init; }
    public required string TotalTime { get; init; }
    public required DateTimeOffset StartAtUtc { get; init; }
    public required DateTimeOffset FinishedAtUtc { get; init; }
}

/// <summary>Payload for updating a runner's leaderboard result.</summary>
public sealed record UpdateLeaderboardResultRequest
{
    public required string TotalTime { get; init; }
    public required DateTimeOffset StartAtUtc { get; init; }
    public required DateTimeOffset FinishedAtUtc { get; init; }
}

public sealed record CreateLeaderboardResultCommand(
    Guid EventId,
    Guid DistanceId,
    Guid UserId,
    string TotalTime,
    DateTimeOffset StartAtUtc,
    DateTimeOffset FinishedAtUtc) : IRequest<LeaderboardItemDto>;

public sealed record UpdateLeaderboardResultCommand(
    Guid EventId,
    Guid DistanceId,
    Guid UserId,
    string TotalTime,
    DateTimeOffset StartAtUtc,
    DateTimeOffset FinishedAtUtc) : IRequest<LeaderboardItemDto>;

public sealed record DeleteLeaderboardResultCommand(
    Guid EventId,
    Guid DistanceId,
    Guid UserId) : IRequest;

internal static class LeaderboardCommandHelper
{
    private static readonly string[] TotalTimeFormats = [@"hh\:mm\:ss", @"hh\:mm\:ss\.f", @"hh\:mm\:ss\.ff"];

    public static async Task<(RaceDay.Modules.Event.Domain.Events.RaceEvent Race, EventRegistration Registration)> LoadAuthorizedAsync(
        Guid eventId,
        Guid distanceId,
        Guid userId,
        IRaceEventRepository events,
        IEventRegistrationRepository registrations,
        ICurrentUserAccessor currentUser,
        CancellationToken cancellationToken)
    {
        var actorUserId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != actorUserId)
        {
            throw new DomainException("Bạn không có quyền quản lý bảng xếp hạng của giải này.");
        }

        var registration = await registrations.GetByEventDistanceAndUserAsync(
            eventId, distanceId, userId, cancellationToken);
        if (registration is null)
        {
            throw new DomainException("Không tìm thấy đăng ký cho UserId này trong cự ly.");
        }
        if (registration.EventId != eventId || registration.DistanceId != distanceId)
        {
            throw new DomainException("Đăng ký không thuộc giải hoặc cự ly này.");
        }

        // Kết quả đã công bố là cơ sở trao giải — khóa sửa cho tới khi BTC hủy công bố.
        race.GetDistance(distanceId).EnsureResultsEditable();
        return (race, registration);
    }

    public static async Task EnsureOfficialUnchangedAsync(
        EventRegistration registration,
        IOfficialRegistrationSnapshotQuery? snapshots,
        CancellationToken cancellationToken)
    {
        if (snapshots is null)
        {
            return;
        }

        var current = await snapshots.GetAsync(registration.Id, cancellationToken);
        if (current is null)
        {
            throw new DomainException("Không tìm thấy đăng ký.");
        }

        if (current.UpdatedAtUtc != registration.UpdatedAtUtc
            || current.ResultSeconds != registration.ResultSeconds
            || current.FinishedAtUtc != registration.FinishedAtUtc)
        {
            throw new DomainException("Kết quả đã thay đổi. Tải lại trước khi ghi.");
        }
    }

    public static LeaderboardItemDto ToDto(
        RaceDay.Modules.Event.Domain.Events.RaceEvent race,
        RaceDay.Modules.Event.Domain.Events.EventDistance distance,
        EventRegistration registration,
        int rank)
    {
        var seconds = registration.ResultSeconds
            ?? throw new DomainException("Đăng ký chưa có kết quả.");
        var pace = distance.DistanceKm > 0
            ? TimeSpan.FromSeconds((double)seconds / distance.DistanceKm)
            : TimeSpan.Zero;

        return new LeaderboardItemDto(
            rank,
            race.Name,
            distance.Name,
            registration.BibNumber ?? string.Empty,
            registration.FullName,
            registration.Gender,
            GetDistanceLeaderboardQueryHandler.ResolveLeaderboardStartAtUtc(registration),
            registration.FinishedAtUtc,
            ResultTime.Format(seconds),
            distance.DistanceKm > 0 ? $"{(int)pace.TotalMinutes:D2}:{pace.Seconds:D2}" : "--:--");
    }

    public static decimal ParseTotalTime(string totalTime, DateTimeOffset startAtUtc, DateTimeOffset finishAtUtc)
    {
        if (!TimeSpan.TryParseExact(totalTime, TotalTimeFormats,
                System.Globalization.CultureInfo.InvariantCulture, out var duration)
            || duration < TimeSpan.Zero
            || duration >= TimeSpan.FromDays(1))
        {
            throw new DomainException("totalTime phải có định dạng HH:mm:ss hoặc HH:mm:ss.ff và nằm trong khoảng 00:00:00 đến 23:59:59.99.");
        }

        var actualDuration = finishAtUtc.UtcDateTime - startAtUtc.UtcDateTime;
        // Giờ start/finish có thể lẻ hơn phần trăm giây; so ở đúng độ chính xác của kết quả.
        if (actualDuration < TimeSpan.Zero
            || ResultTime.RoundBetween(startAtUtc.UtcDateTime, finishAtUtc.UtcDateTime) != ResultTime.RoundElapsed(duration.TotalSeconds))
        {
            throw new DomainException("totalTime phải khớp với finishAtUtc - startAtUtc (tới phần trăm giây).");
        }

        return ResultTime.RoundElapsed(duration.TotalSeconds);
    }

    public static async Task<int> GetRankAsync(
        Guid eventId,
        Guid distanceId,
        Guid registrationId,
        IEventRegistrationRepository registrations,
        CancellationToken cancellationToken)
    {
        var results = await registrations.ListByEventAsync(eventId, cancellationToken);
        var ranked = LeaderboardRanking.Rank(results, distanceId)
            .FirstOrDefault(x => x.Registration.Id == registrationId);

        return ranked?.Rank ?? throw new DomainException("Không thể tính thứ hạng của kết quả.");
    }

    public static Task SaveOfficialAndHistoryAsync(
        IEventUnitOfWork unitOfWork,
        ISimulationHistoryLifecycle? history,
        EventRegistration registration,
        Guid? actorUserId,
        CancellationToken cancellationToken)
        => SaveOfficialAndHistoryCoreAsync(unitOfWork, history, registration, actorUserId, cancellationToken);

    private static async Task SaveOfficialAndHistoryCoreAsync(
        IEventUnitOfWork unitOfWork,
        ISimulationHistoryLifecycle? history,
        EventRegistration registration,
        Guid? actorUserId,
        CancellationToken cancellationToken)
    {
        if (history is not null)
        {
            await history.AlignActiveWithOfficialAsync(
                registration.Id,
                registration.ResultSeconds,
                registration.FinishedAtUtc,
                actorUserId,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

public sealed class CreateLeaderboardResultCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    ISimulationHistoryLifecycle? history = null,
    IOfficialRegistrationSnapshotQuery? snapshots = null)
    : IRequestHandler<CreateLeaderboardResultCommand, LeaderboardItemDto>
{
    public async Task<LeaderboardItemDto> Handle(CreateLeaderboardResultCommand request, CancellationToken cancellationToken)
    {
        var (race, registration) = await LeaderboardCommandHelper.LoadAuthorizedAsync(
            request.EventId, request.DistanceId, request.UserId,
            events, registrations, currentUser, cancellationToken);
        await LeaderboardCommandHelper.EnsureOfficialUnchangedAsync(registration, snapshots, cancellationToken);
        var distance = race.GetDistance(request.DistanceId);
        var resultSeconds = LeaderboardCommandHelper.ParseTotalTime(
            request.TotalTime, request.StartAtUtc, request.FinishedAtUtc);
        var previousSeconds = registration.ResultSeconds;
        registration.SetLeaderboardResult(
            request.StartAtUtc.UtcDateTime, request.FinishedAtUtc.UtcDateTime, resultSeconds);
        registrations.Update(registration);
        await LeaderboardCommandHelper.SaveOfficialAndHistoryAsync(
            unitOfWork, history, registration, currentUser.UserId, cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ResultCreated, currentUser.UserId!.Value, "Registration", registration.Id,
            new { request.EventId, request.DistanceId, registration.BibNumber, previousSeconds, resultSeconds,
                startAtUtc = request.StartAtUtc.UtcDateTime, finishedAtUtc = request.FinishedAtUtc.UtcDateTime },
            cancellationToken);
        var rank = await LeaderboardCommandHelper.GetRankAsync(
            request.EventId, request.DistanceId, registration.Id, registrations, cancellationToken);
        return LeaderboardCommandHelper.ToDto(race, distance, registration, rank);
    }
}

public sealed class UpdateLeaderboardResultCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    ISimulationHistoryLifecycle? history = null,
    IOfficialRegistrationSnapshotQuery? snapshots = null)
    : IRequestHandler<UpdateLeaderboardResultCommand, LeaderboardItemDto>
{
    public async Task<LeaderboardItemDto> Handle(UpdateLeaderboardResultCommand request, CancellationToken cancellationToken)
    {
        var (race, registration) = await LeaderboardCommandHelper.LoadAuthorizedAsync(
            request.EventId, request.DistanceId, request.UserId,
            events, registrations, currentUser, cancellationToken);
        await LeaderboardCommandHelper.EnsureOfficialUnchangedAsync(registration, snapshots, cancellationToken);
        var distance = race.GetDistance(request.DistanceId);
        var resultSeconds = LeaderboardCommandHelper.ParseTotalTime(
            request.TotalTime, request.StartAtUtc, request.FinishedAtUtc);
        var previousSeconds = registration.ResultSeconds;
        registration.SetLeaderboardResult(
            request.StartAtUtc.UtcDateTime, request.FinishedAtUtc.UtcDateTime, resultSeconds);
        registrations.Update(registration);
        await LeaderboardCommandHelper.SaveOfficialAndHistoryAsync(
            unitOfWork, history, registration, currentUser.UserId, cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ResultUpdated, currentUser.UserId!.Value, "Registration", registration.Id,
            new { request.EventId, request.DistanceId, registration.BibNumber, previousSeconds, resultSeconds,
                startAtUtc = request.StartAtUtc.UtcDateTime, finishedAtUtc = request.FinishedAtUtc.UtcDateTime },
            cancellationToken);
        var rank = await LeaderboardCommandHelper.GetRankAsync(
            request.EventId, request.DistanceId, registration.Id, registrations, cancellationToken);
        return LeaderboardCommandHelper.ToDto(race, distance, registration, rank);
    }
}

public sealed class DeleteLeaderboardResultCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    ISimulationHistoryLifecycle? history = null,
    IOfficialRegistrationSnapshotQuery? snapshots = null)
    : IRequestHandler<DeleteLeaderboardResultCommand>
{
    public async Task Handle(DeleteLeaderboardResultCommand request, CancellationToken cancellationToken)
    {
        var (_, registration) = await LeaderboardCommandHelper.LoadAuthorizedAsync(
            request.EventId, request.DistanceId, request.UserId,
            events, registrations, currentUser, cancellationToken);
        await LeaderboardCommandHelper.EnsureOfficialUnchangedAsync(registration, snapshots, cancellationToken);
        var previousSeconds = registration.ResultSeconds;
        registration.RemoveLeaderboardResult();
        registrations.Update(registration);
        await LeaderboardCommandHelper.SaveOfficialAndHistoryAsync(
            unitOfWork, history, registration, currentUser.UserId, cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ResultDeleted, currentUser.UserId!.Value, "Registration", registration.Id,
            new { request.EventId, request.DistanceId, registration.BibNumber, previousSeconds }, cancellationToken);
    }
}
