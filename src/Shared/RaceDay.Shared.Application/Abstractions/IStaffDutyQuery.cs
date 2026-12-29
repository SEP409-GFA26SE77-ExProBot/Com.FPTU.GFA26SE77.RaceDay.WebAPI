namespace RaceDay.Shared.Application.Abstractions;

/// <summary>Active staff attendance. Null means operational access is locked.</summary>
public interface IStaffDutyQuery
{
    Task<DateTimeOffset?> GetCheckedInAtAsync(Guid eventId, Guid userId, CancellationToken ct);
}
