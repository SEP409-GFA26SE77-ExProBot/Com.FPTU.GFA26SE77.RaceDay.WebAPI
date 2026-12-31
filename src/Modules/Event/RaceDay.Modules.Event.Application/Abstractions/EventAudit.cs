using System.Text.Json;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Event.Application.Abstractions;

/// <summary>Audit rows for BIB and result changes (admin-fe "Nhật ký"). Publish after SaveChanges.</summary>
public static class EventAudit
{
    public const string BibAssigned = "BibAssigned";
    public const string BibConfigUpdated = "BibConfigUpdated";
    public const string ApparelConfigUpdated = "ApparelConfigUpdated";
    public const string ResultRecorded = "ResultRecorded";
    public const string ResultCreated = "ResultCreated";
    public const string ResultUpdated = "ResultUpdated";
    public const string ResultDeleted = "ResultDeleted";
    public const string ResultsPublished = "ResultsPublished";
    public const string ResultsUnpublished = "ResultsUnpublished";
    public const string KitReceivedConfirmed = "KitReceivedConfirmed";
    public const string KitNotReceivedReported = "KitNotReceivedReported";
    public const string RunnerAutoStarted = "RunnerAutoStarted";
    public const string RunnerAutoDns = "RunnerAutoDns";
    public const string PrizesUpdated = "PrizesUpdated";
    public const string PrizeAwardsCreated = "PrizeAwardsCreated";
    public const string PrizeAwardsCleared = "PrizeAwardsCleared";
    public const string PrizeBankAccountSubmitted = "PrizeBankAccountSubmitted";
    public const string PrizePaidConfirmed = "PrizePaidConfirmed";
    public const string PrizeReceivedConfirmed = "PrizeReceivedConfirmed";
    public const string PrizeNotReceivedReported = "PrizeNotReceivedReported";
    public const string EventCancelled = "EventCancelled";
    public const string IdentityPhotoViewed = "IdentityPhotoViewed";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Task PublishAsync(
        IEventBus? bus, string action, Guid? actorUserId, string resourceType, Guid resourceId, object details,
        CancellationToken cancellationToken)
        => bus is null
            ? Task.CompletedTask
            : bus.PublishAsync(
                new AuditRecordIntegrationEvent(action, actorUserId, resourceType, resourceId.ToString(),
                    JsonSerializer.Serialize(details, Json)),
                cancellationToken);
}
