namespace RaceDay.Shared.Application.Abstractions;

public interface IPushNotificationSender
{
    bool IsConfigured { get; }

    Task<PushDispatchResult> SendToTokensAsync(
        IReadOnlyList<string> tokens,
        PushMessage message,
        CancellationToken cancellationToken = default);
}

public sealed record PushMessage(
    string Title,
    string Body,
    string? ClickUrl = null,
    IReadOnlyDictionary<string, string>? Data = null);

public sealed record PushDispatchResult(
    int SentCount,
    int FailedCount,
    IReadOnlyList<string> InvalidTokens);
