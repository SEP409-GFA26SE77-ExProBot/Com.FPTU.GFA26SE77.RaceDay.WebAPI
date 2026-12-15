namespace RaceDay.Modules.Event.Contracts.Finance;

/// <summary>Release or restore distance slot during refund / late-payment reconciliation.</summary>
public interface IRegistrationCapacityPort
{
    Task CancelForRefundAsync(Guid registrationId, CancellationToken cancellationToken = default);
    Task MarkRegistrationCancelledAfterRefundAsync(Guid registrationId, CancellationToken cancellationToken = default);
    Task<bool> TryRestoreLateRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default);
}
