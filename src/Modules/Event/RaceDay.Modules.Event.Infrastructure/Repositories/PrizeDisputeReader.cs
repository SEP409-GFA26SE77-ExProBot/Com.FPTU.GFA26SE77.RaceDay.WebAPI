using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class PrizeDisputeReader(EventDbContext db) : IPrizeDisputeReader
{
    private sealed record Case(Guid Id, Guid EventId, Guid Runner, Guid? Distance, Guid? Registration, string Json);
    private sealed record History(Guid ComplaintId, Guid ReportId, Guid AwardId, Guid RegistrationId,
        Guid EventId, Guid Runner, Guid Distance, DateTime Reported);

    public async Task PopulateAsync(IReadOnlyList<IPrizeCaseDto> authorized, bool reports, CancellationToken ct)
    {
        var targets = authorized.Where(x => x.Title == ReportPrizeNotReceivedCommandHandler.Title)
            .ToDictionary(x => x.Id);
        if (targets.Count == 0) return;

        var ids = targets.Keys.ToArray();
        var cases = reports
            ? await db.Reports.Where(r => ids.Contains(r.Id)).Select(r =>
                new Case(r.Id, r.EventId, r.ReporterUserId, null, r.RegistrationId, r.EvidenceLinksJson)).ToListAsync(ct)
            : await db.Complaints.Where(c => ids.Contains(c.Id)).Select(c =>
                new Case(c.Id, c.EventId, c.UserId, c.DistanceId, null, c.EvidenceLinksJson)).ToListAsync(ct);

        var old = cases.Where(c => c.Json.TrimStart().StartsWith('[')).Select(c => c.Id).ToArray();
        var history = await HistoricalAsync(old, reports, ct);
        var links = cases.ToDictionary(c => c.Id, c => PrizeDisputeLink.Parse(c.Json));
        var awardIds = links.Values.OfType<PrizeDisputeLink>().Select(l => l.AwardId)
            .Concat(history.Values.Select(h => h.AwardId)).Distinct().ToArray();
        if (awardIds.Length == 0) return;

        var awards = await db.PrizeAwards.AsNoTracking().Where(a => awardIds.Contains(a.Id))
            .Include(a => a.Evidence.Where(f => f.AttachedAtUtc != null))
            .ToDictionaryAsync(a => a.Id, ct);
        foreach (var item in cases)
        {
            var link = links[item.Id];
            history.TryGetValue(item.Id, out var prior);
            if (!awards.TryGetValue(link?.AwardId ?? prior?.AwardId ?? Guid.Empty, out var award)
                || award.EventId != item.EventId || award.RunnerUserId != item.Runner
                || award.RegistrationId != (link?.RegistrationId ?? prior?.RegistrationId)
                || item.Registration is Guid registration && award.RegistrationId != registration
                || item.Distance is Guid distance && award.DistanceId != distance
                || prior != null && (prior.EventId != award.EventId || prior.Runner != award.RunnerUserId
                    || prior.Distance != award.DistanceId)) continue;

            var attempt = link?.Attempt ?? PrizeDisputeLink.HistoricalAttempt(award.Evidence, prior!.Reported);
            if (attempt <= 0) continue;
            var files = award.Evidence.Where(f => f.Attempt == attempt &&
                (link == null || link.EvidenceIds.Contains(f.Id))).OrderBy(f => f.UploadedAtUtc).ToArray();
            string[] SelectLinks(string purpose) => files.Where(f => f.Purpose == purpose
                    && (purpose != PrizeEvidence.Dispute || f.UploaderId == item.Runner))
                .Select(f => f.FileUrl ?? PrizeEvidenceService.Prefix + f.Id).ToArray();

            targets[item.Id].PaymentEvidenceLinks = SelectLinks(PrizeEvidence.Payment);
            targets[item.Id].DisputeEvidenceLinks = SelectLinks(PrizeEvidence.Dispute);
        }
    }

    private async Task<Dictionary<Guid, History>> HistoricalAsync(Guid[] ids, bool reports, CancellationToken ct)
    {
        if (ids.Length == 0 || !db.Database.IsNpgsql()) return [];
        // Never infer a relationship from user-editable complaint text or a title alone.
        var rows = await db.Database.SqlQuery<History>($"""
            SELECT c."Id" AS "ComplaintId", r."Id" AS "ReportId", a."Id" AS "AwardId",
                   r."RegistrationId", c."EventId", c."UserId" AS "Runner",
                   c."DistanceId" AS "Distance", r."CreatedAtUtc" AS "Reported"
            FROM (SELECT resource_id, actor_id, payload_json::jsonb AS data
                  FROM audit.audit_entries
                  WHERE action = {EventAudit.PrizeNotReceivedReported} AND resource_type = 'PrizeAward') log
            JOIN event.event_prize_awards a ON a."Id"::text = log.resource_id
            JOIN event.event_complaints c ON c."Id"::text = log.data->>'complaintId'
            JOIN event.event_reports r ON r."Id"::text = log.data->>'reportId'
            WHERE log.actor_id = c."UserId"::text AND c."UserId" = r."ReporterUserId"
              AND c."EventId" = r."EventId" AND c."EventId"::text = log.data->>'eventId'
              AND r."RegistrationId"::text = log.data->>'registrationId'
              AND (CASE WHEN {reports} THEN r."Id" ELSE c."Id" END) = ANY({ids})
            """).ToListAsync(ct);
        return rows.Distinct().GroupBy(h => reports ? h.ReportId : h.ComplaintId)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
    }
}
