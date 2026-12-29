using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>One finished runner with the rank it shows on the leaderboard.</summary>
public sealed record RankedResult(EventRegistration Registration, int Rank);

/// <summary>
/// Ranking rule used by every event (2026-11-28):
/// <list type="bullet">
/// <item>Time is always chip time: <see cref="EventRegistration.ResultSeconds"/> = finish − the runner's own start crossing.</item>
/// <item>Categories are distance and gender only (no age groups).</item>
/// <item>Equal chip time (to a hundredth of a second) shares the rank (1, 2, 2, 4). Inside a tie the list shows the
/// earlier finish-line crossing first, then BIB, then Id, so the order never changes between requests.</item>
/// </list>
/// </summary>
public static class LeaderboardRanking
{
    public const string Male = "Male";
    public const string Female = "Female";

    public static bool IsRanked(EventRegistration registration, Guid distanceId)
        => registration.DistanceId == distanceId
           && registration.Status == RegistrationStatus.Finished
           && registration.RaceStatus == RaceStatus.Finished
           && registration.ResultSeconds.HasValue;

    /// <summary>"Male" / "Female" for the spellings the apps store (Male, Nam, M, Female, Nữ, Nu, F); otherwise null.</summary>
    public static string? NormalizeGender(string? value)
    {
        var g = value?.Trim().ToLowerInvariant();
        return g switch
        {
            "male" or "nam" or "m" => Male,
            "female" or "nữ" or "nu" or "f" => Female,
            _ => null
        };
    }

    /// <summary>True when no gender filter is set ("All" or empty) or the runner's gender matches it.</summary>
    public static bool MatchesGender(string? runnerGender, string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || filter.Trim().Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var wanted = NormalizeGender(filter);
        return wanted is not null
            ? NormalizeGender(runnerGender) == wanted
            : string.Equals(runnerGender?.Trim(), filter.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Ranked finishers of one distance, filtered by gender when <paramref name="gender"/> is set.</summary>
    public static IReadOnlyList<RankedResult> Rank(
        IEnumerable<EventRegistration> registrations,
        Guid distanceId,
        string? gender = null)
    {
        var ordered = registrations
            .Where(r => IsRanked(r, distanceId) && MatchesGender(r.Gender, gender))
            .OrderBy(r => r.ResultSeconds!.Value)
            .ThenBy(r => r.FinishedAtUtc ?? DateTime.MaxValue)
            .ThenBy(r => r.BibNumber ?? string.Empty, BibComparer.Instance)
            .ThenBy(r => r.Id)
            .ToList();

        var ranked = new List<RankedResult>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var rank = i > 0 && ordered[i].ResultSeconds == ordered[i - 1].ResultSeconds
                ? ranked[i - 1].Rank
                : i + 1;
            ranked.Add(new RankedResult(ordered[i], rank));
        }

        return ranked;
    }

    /// <summary>Shorter BIB first, then ordinal, so "099" sorts before "100" and leading zeros are kept.</summary>
    private sealed class BibComparer : IComparer<string>
    {
        public static readonly BibComparer Instance = new();

        public int Compare(string? x, string? y)
        {
            var byLength = (x?.Length ?? 0).CompareTo(y?.Length ?? 0);
            return byLength != 0 ? byLength : string.CompareOrdinal(x, y);
        }
    }
}
