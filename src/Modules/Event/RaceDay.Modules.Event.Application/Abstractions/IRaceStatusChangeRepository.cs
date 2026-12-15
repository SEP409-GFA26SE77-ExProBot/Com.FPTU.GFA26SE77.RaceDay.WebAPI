using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Abstractions;

/// <summary>One DNS/DNF/DQ decision with the runner it applies to and the staff name of the person who made it.</summary>
public sealed record RaceStatusChangeRow(RaceStatusChange Change, string? BibNumber, string RunnerName, string? ChangedByStaffName);

public interface IRaceStatusChangeRepository
{
    Task<RaceStatusChange?> GetLatestAsync(Guid registrationId, CancellationToken cancellationToken = default);
    Task AddAsync(RaceStatusChange change, CancellationToken cancellationToken = default);
    /// <summary>All DNS/DNF/DQ decisions of one event, newest first.</summary>
    Task<IReadOnlyList<RaceStatusChangeRow>> ListByEventAsync(Guid eventId, int take, CancellationToken cancellationToken = default);
}
