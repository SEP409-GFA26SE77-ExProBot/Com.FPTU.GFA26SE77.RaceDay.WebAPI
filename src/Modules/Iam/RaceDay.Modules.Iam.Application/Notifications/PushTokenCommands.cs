using FluentValidation;
using MediatR;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Modules.Iam.Domain.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.Application.Notifications;

public sealed record PushTokenSummaryDto(
    Guid Id,
    string Platform,
    string? DeviceLabel,
    string TokenSuffix,
    DateTime LastSeenAtUtc);

public sealed record MyPushTokensResponseDto(
    bool IsFcmConfigured,
    IReadOnlyList<PushTokenSummaryDto> Devices);

public sealed record RegisterPushTokenCommand(
    string Token,
    string Platform = "web",
    string? DeviceLabel = null) : IRequest<PushTokenSummaryDto>;

public sealed class RegisterPushTokenCommandValidator : AbstractValidator<RegisterPushTokenCommand>
{
    public RegisterPushTokenCommandValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(512);
        RuleFor(x => x.Platform).NotEmpty().MaximumLength(20)
            .Must(p => p.Trim().ToLowerInvariant() is "web" or "android" or "ios")
            .WithMessage("Platform phải là web, android hoặc ios.");
        RuleFor(x => x.DeviceLabel).MaximumLength(120);
    }
}

public sealed class RegisterPushTokenCommandHandler(
    IUserDeviceTokenRepository repo,
    ICurrentUserAccessor currentUser,
    IUnitOfWork unitOfWork) : IRequestHandler<RegisterPushTokenCommand, PushTokenSummaryDto>
{
    public async Task<PushTokenSummaryDto> Handle(RegisterPushTokenCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var now = DateTime.UtcNow;
        var cleanToken = request.Token.Trim();

        var existing = await repo.GetByTokenAsync(cleanToken, cancellationToken);
        if (existing is not null)
        {
            existing.Reassign(userId, request.Platform, request.DeviceLabel, now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return ToDto(existing);
        }

        var entity = UserDeviceToken.Create(userId, cleanToken, request.Platform, request.DeviceLabel, now);
        await repo.AddAsync(entity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToDto(entity);
    }

    internal static PushTokenSummaryDto ToDto(UserDeviceToken x) =>
        new(
            x.Id,
            x.Platform,
            x.DeviceLabel,
            x.Token.Length <= 10 ? x.Token : "…" + x.Token[^10..],
            x.LastSeenAtUtc);
}

public sealed record UnregisterPushTokenCommand(string Token) : IRequest<int>;

public sealed class UnregisterPushTokenCommandHandler(
    IUserDeviceTokenRepository repo,
    ICurrentUserAccessor currentUser) : IRequestHandler<UnregisterPushTokenCommand, int>
{
    public async Task<int> Handle(UnregisterPushTokenCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (string.IsNullOrWhiteSpace(request.Token))
        {
            return 0;
        }

        return await repo.RemoveByUserAndTokenAsync(userId, request.Token.Trim(), cancellationToken);
    }
}

public sealed record ListMyPushTokensQuery() : IRequest<MyPushTokensResponseDto>;

public sealed class ListMyPushTokensQueryHandler(
    IUserDeviceTokenRepository repo,
    ICurrentUserAccessor currentUser,
    IUserPushNotifier pushNotifier) : IRequestHandler<ListMyPushTokensQuery, MyPushTokensResponseDto>
{
    public async Task<MyPushTokensResponseDto> Handle(ListMyPushTokensQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var rows = await repo.ListByUserIdAsync(userId, cancellationToken);
        return new MyPushTokensResponseDto(
            pushNotifier.IsPushConfigured,
            rows.Select(RegisterPushTokenCommandHandler.ToDto).ToList());
    }
}

public sealed record SendTestPushResultDto(
    bool IsFcmConfigured,
    int DeviceCount,
    int SentCount,
    int FailedCount,
    int PrunedCount);

public sealed record SendTestPushCommand() : IRequest<SendTestPushResultDto>;

public sealed class SendTestPushCommandHandler(
    IUserDeviceTokenRepository repo,
    ICurrentUserAccessor currentUser,
    IUserPushNotifier pushNotifier) : IRequestHandler<SendTestPushCommand, SendTestPushResultDto>
{
    public async Task<SendTestPushResultDto> Handle(SendTestPushCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var tokens = await repo.ListTokensByUserIdsAsync([userId], cancellationToken);
        var res = await pushNotifier.SendToUserAsync(
            userId,
            new PushMessage(
                Title: "RaceDay · Thông báo thử nghiệm",
                Body: "Kênh FCM Web Push của bạn đang hoạt động bình thường.",
                ClickUrl: "/my-registrations",
                Data: new Dictionary<string, string> { ["type"] = "test_push" }),
            cancellationToken);

        return new SendTestPushResultDto(
            pushNotifier.IsPushConfigured,
            tokens.Count,
            res.SentCount,
            res.FailedCount,
            res.InvalidTokens.Count);
    }
}
