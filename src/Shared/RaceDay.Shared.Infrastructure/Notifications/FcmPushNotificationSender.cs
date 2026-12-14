using System.Text;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Shared.Infrastructure.Notifications;

public sealed class FcmPushNotificationSender(
    IConfiguration configuration,
    ILogger<FcmPushNotificationSender> logger) : IPushNotificationSender
{
    private const string AppName = "raceday-fcm";
    private const int MaxBatchSize = 500;
    private readonly Lock _initLock = new();
    private FirebaseMessaging? _messaging;

    public bool IsConfigured => ResolveMessaging() is not null;

    public async Task<PushDispatchResult> SendToTokensAsync(
        IReadOnlyList<string> tokens,
        PushMessage message,
        CancellationToken cancellationToken = default)
    {
        var distinct = tokens
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (distinct.Count == 0)
        {
            return new PushDispatchResult(0, 0, []);
        }

        var messaging = ResolveMessaging();
        if (messaging is null)
        {
            logger.LogWarning(
                "FCM credentials not configured or invalid — skipped push '{Title}' to {Count} token(s).",
                message.Title,
                distinct.Count);
            return new PushDispatchResult(0, distinct.Count, []);
        }

        var dataPayload = BuildDataPayload(message);
        var sentCount = 0;
        var failedCount = 0;
        var invalidTokens = new List<string>();

        foreach (var chunk in distinct.Chunk(MaxBatchSize))
        {
            var multicast = new MulticastMessage
            {
                Tokens = chunk,
                Notification = new Notification
                {
                    Title = message.Title,
                    Body = message.Body
                },
                Data = dataPayload,
                Android = new AndroidConfig
                {
                    Priority = Priority.High,
                    Notification = new AndroidNotification
                    {
                        ChannelId = "raceday_default",
                        Sound = "default"
                    }
                },
                Apns = new ApnsConfig
                {
                    Aps = new Aps
                    {
                        Sound = "default"
                    }
                }
            };

            if (TryGetHttpsUrl(message.ClickUrl, out var httpsLink))
            {
                multicast.Webpush = new WebpushConfig
                {
                    FcmOptions = new WebpushFcmOptions
                    {
                        Link = httpsLink
                    }
                };
            }

            var batch = await messaging.SendEachForMulticastAsync(multicast, cancellationToken);
            sentCount += batch.SuccessCount;
            failedCount += batch.FailureCount;

            for (var i = 0; i < batch.Responses.Count; i++)
            {
                var response = batch.Responses[i];
                if (response.IsSuccess)
                {
                    continue;
                }

                var code = response.Exception?.MessagingErrorCode;
                if (code is MessagingErrorCode.Unregistered or MessagingErrorCode.InvalidArgument)
                {
                    invalidTokens.Add(chunk[i]);
                }

                logger.LogWarning(
                    response.Exception,
                    "FCM token send failed (code={ErrorCode}) for token prefix {Prefix}",
                    code,
                    chunk[i][..Math.Min(12, chunk[i].Length)]);
            }
        }

        logger.LogInformation(
            "FCM push '{Title}': sent={Sent}, failed={Failed}, pruned={Invalid}",
            message.Title,
            sentCount,
            failedCount,
            invalidTokens.Count);

        return new PushDispatchResult(sentCount, failedCount, invalidTokens);
    }

    private FirebaseMessaging? ResolveMessaging()
    {
        if (_messaging is not null)
        {
            return _messaging;
        }

        lock (_initLock)
        {
            if (_messaging is not null)
            {
                return _messaging;
            }

            var existing = FirebaseApp.GetInstance(AppName);
            if (existing is not null)
            {
                _messaging = FirebaseMessaging.GetMessaging(existing);
                return _messaging;
            }

            var credential = LoadCredential();
            if (credential is null)
            {
                return null;
            }

            var app = FirebaseApp.Create(new AppOptions { Credential = credential }, AppName);
            _messaging = FirebaseMessaging.GetMessaging(app);
            return _messaging;
        }
    }

    private GoogleCredential? LoadCredential()
    {
        try
        {
            var json = configuration["Fcm:ServiceAccountJson"];
            if (!string.IsNullOrWhiteSpace(json))
            {
                var trimmed = json.Trim();
                if (!trimmed.StartsWith('{'))
                {
                    // Allow base64-encoded service account JSON in env vars
                    trimmed = Encoding.UTF8.GetString(Convert.FromBase64String(trimmed));
                }

                return CredentialFactory.FromJson<ServiceAccountCredential>(trimmed).ToGoogleCredential();
            }

            var path = configuration["Fcm:CredentialsPath"];
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                return CredentialFactory.FromFile<ServiceAccountCredential>(path).ToGoogleCredential();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to load FCM service account credential.");
        }

        return null;
    }

    public static Dictionary<string, string> BuildDataPayload(PushMessage message)
    {
        var data = new Dictionary<string, string>(StringComparer.Ordinal);
        if (message.Data is not null)
        {
            foreach (var (k, v) in message.Data)
            {
                if (!string.IsNullOrWhiteSpace(k) && v is not null)
                {
                    data[k] = v;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(message.ClickUrl))
        {
            data.TryAdd("url", message.ClickUrl);
        }

        data.TryAdd("title", message.Title);
        data.TryAdd("body", message.Body);
        return data;
    }

    public static bool TryGetHttpsUrl(string? url, out string httpsUrl)
    {
        httpsUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        if (Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            && string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            httpsUrl = uri.ToString();
            return true;
        }

        return false;
    }
}

/// <summary>Dev/test fallback — logs push notifications when FCM service account is not configured.</summary>
public sealed class LoggingPushNotificationSender(
    ILogger<LoggingPushNotificationSender> logger) : IPushNotificationSender
{
    public bool IsConfigured => false;

    public Task<PushDispatchResult> SendToTokensAsync(
        IReadOnlyList<string> tokens,
        PushMessage message,
        CancellationToken cancellationToken = default)
    {
        var count = tokens.Count(t => !string.IsNullOrWhiteSpace(t));
        if (count > 0)
        {
            logger.LogWarning(
                "FCM not configured — push to {Count} device(s) | {Title} | {Body} | {Url}",
                count,
                message.Title,
                message.Body,
                message.ClickUrl ?? "/");
        }

        return Task.FromResult(new PushDispatchResult(0, 0, []));
    }
}
