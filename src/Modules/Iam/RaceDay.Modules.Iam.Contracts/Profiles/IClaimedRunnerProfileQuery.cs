namespace RaceDay.Modules.Iam.Contracts.Profiles;

public sealed record ClaimedRunnerProfile(
    string Email,
    string FullName,
    string? Phone,
    DateOnly? DateOfBirth,
    string? Gender,
    string? IdNumber);

public interface IClaimedRunnerProfileQuery
{
    Task<ClaimedRunnerProfile?> GetAsync(Guid userId, CancellationToken cancellationToken = default);
}
