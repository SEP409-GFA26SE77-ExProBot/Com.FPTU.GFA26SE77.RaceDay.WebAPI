using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Shared.Application.Messaging;

/// <summary>
/// Generic audit row for module actions that need no dedicated integration event (BIB changes, result edits,
/// photo tag edits…). AuditLog writes it as is: <see cref="Action"/> is the audit action name shown by admin-fe,
/// <see cref="PayloadJson"/> the details; a null actor is written as "system". Publish after SaveChanges, through <see cref="IEventBus"/>.
/// </summary>
public sealed record AuditRecordIntegrationEvent(
    string Action,
    Guid? ActorUserId,
    string ResourceType,
    string ResourceId,
    string PayloadJson) : IIntegrationEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
    public DateTime OccurredOnUtc { get; } = DateTime.UtcNow;
}
