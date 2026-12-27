using System.Text.Json;

namespace RaceDay.Modules.Event.Domain.Prizes;

// Only the prize dispute workflow writes this object. Ordinary evidence remains a JSON array.
public sealed record PrizeDisputeLink(
    Guid AwardId, Guid RegistrationId, int Attempt, Guid[] EvidenceIds, string[] Links)
{
    // The original command supplied the same UTC instant to Attach and EventReport.Create.
    public static int HistoricalAttempt(IEnumerable<PrizeEvidence> files, DateTime reported)
    {
        var matches = files.Where(f => f.Purpose == PrizeEvidence.Dispute && f.AttachedAtUtc == reported)
            .Select(f => f.Attempt).Distinct().ToArray();
        if (matches.Length != 0) return matches.Length == 1 ? matches[0] : 0;

        // A dispute may have no photo. Never pick a later transfer or another dispute's images.
        var payments = files.Where(f => f.Purpose == PrizeEvidence.Payment && f.AttachedAtUtc <= reported)
            .GroupBy(f => f.AttachedAtUtc).OrderByDescending(g => g.Key).FirstOrDefault();
        var attempts = payments?.Select(f => f.Attempt).Distinct().ToArray();
        return attempts is [var attempt] && !files.Any(f => f.Attempt == attempt && f.Purpose == PrizeEvidence.Dispute)
            ? attempt : 0;
    }

    public static PrizeDisputeLink? Parse(string json)
    {
        if (!json.TrimStart().StartsWith('{')) return null;
        try
        {
            var link = JsonSerializer.Deserialize<PrizeDisputeLink>(json);
            return link is { Attempt: > 0, EvidenceIds: not null, Links: not null } ? link : null;
        }
        catch (JsonException) { return null; }
    }

    public static IReadOnlyList<string> OrdinaryLinks(string json)
    {
        if (json.TrimStart().StartsWith('{')) return Parse(json)?.Links ?? [];
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? []; }
        catch (JsonException) { return []; }
    }
}
