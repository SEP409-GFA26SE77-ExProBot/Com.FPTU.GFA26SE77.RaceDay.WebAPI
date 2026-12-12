using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Contracts.Registrations;

/// <summary>Cross-module read model for Payment checkout (Event.Infrastructure implements).</summary>
public interface IRegistrationCheckoutInfoQuery
{
    Task<RegistrationCheckoutInfo?> GetAsync(Guid registrationId, CancellationToken cancellationToken = default);
}

/// <summary>Checkout 1 lần cho cả nhóm đăng ký (Payment module tạo 1 link PayOS + 1 đơn con / VĐV).</summary>
public interface IRegistrationGroupCheckoutInfoQuery
{
    Task<RegistrationGroupCheckoutInfo?> GetAsync(Guid groupId, CancellationToken cancellationToken = default);
}

public sealed record RegistrationGroupCheckoutInfo(
    Guid GroupId,
    Guid OwnerUserId,
    Guid EventId,
    string EventName,
    string GroupStatus, // pending_payment | paid | cancelled
    string Currency,
    IReadOnlyList<RegistrationCheckoutInfo> Items);

public sealed record RegistrationCheckoutInfo(
    Guid RegistrationId,
    Guid UserId,
    Guid EventId,
    Guid DistanceId,
    string EventName,
    string DistanceType,
    string DistanceName,
    double DistanceKm,
    decimal Amount,
    string Currency,
    string RegistrationStatus,
    Guid? GroupId = null);
