using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Application.Reports;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Api;

internal static class PrizeEvidenceEndpoints
{
    private static ITimeLimitedDataProtector Tickets(HttpContext context) =>
        context.RequestServices.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Event.PrizeEvidence.v1").ToTimeLimitedDataProtector();

    public static async Task<IResult> Read(Guid id, string ticket, HttpContext context,
        [Microsoft.AspNetCore.Mvc.FromServices] PrizeEvidenceService service, CancellationToken ct)
    {
        try
        {
            var target = Tickets(context).Unprotect(ticket);
            if (target.StartsWith("manager-report/", StringComparison.Ordinal))
            {
                var viewer = context.RequestServices.GetRequiredService<ICurrentUserAccessor>();
                if (!viewer.IsManager || viewer.UserId == null || target != $"manager-report/{viewer.UserId}/{id}")
                    return Results.Forbid();
                var store = context.RequestServices.GetRequiredService<IPrizeEvidenceStore>();
                var legacy = await store.FindLegacyAsync(id, ct);
                if (legacy?.AttachedAtUtc == null || legacy.Purpose is not
                    (Domain.Prizes.PrizeEvidence.Payment or Domain.Prizes.PrizeEvidence.Dispute))
                    return Results.NotFound();
                context.Response.Headers.CacheControl = "private, no-store";
                context.Response.Headers.XContentTypeOptions = "nosniff";
                return Results.File(await store.ReadLegacyAsync(id, ct), legacy.ContentType);
            }
            if (target != PrizeEvidenceService.Prefix + id)
                return Results.Forbid();
        }
        catch (CryptographicException)
        {
            return Results.Json(new { error = "Liên kết hết hạn hoặc không hợp lệ.", code = "EVIDENCE_ACCESS_DENIED" }, statusCode: 403);
        }

        var (bytes, mime) = await service.ReadAsync(id, ct);
        context.Response.Headers.CacheControl = "private, no-store";
        context.Response.Headers.XContentTypeOptions = "nosniff";
        return Results.File(bytes, mime);
    }

    public static RouteHandlerBuilder WithPrizeEvidence(this RouteHandlerBuilder route) =>
        route.Produces(400).Produces(401).Produces(403).Produces(404).Produces(409).Produces(503)
            .AddEndpointFilter(async (context, next) =>
            {
                try
                {
                    var result = await next(context);
                    var value = (result as IValueHttpResult)?.Value;
                    // Only DTOs returned by an authorized detail handler or scoped report GET reach here.
                    IReadOnlyList<IPrizeCaseDto> cases = value switch
                    {
                        IPrizeCaseDto detail => [detail],
                        MyEventReportsDto mine => mine.Items,
                        ManagerEventReportPageDto page => page.Items,
                        _ => []
                    };
                    if (cases.Count != 0)
                    {
                        var reader = context.HttpContext.RequestServices.GetRequiredService<IPrizeDisputeReader>();
                        await reader.PopulateAsync(cases, cases[0] is EventReportDto, context.HttpContext.RequestAborted);
                    }
                    IEnumerable<IPrizeEvidenceLinks> items = value switch
                    {
                        OrganizerPrizeAwardsDto list => list.Items,
                        IEnumerable<RegistrationDto> registrations => registrations.Select(r => r.Prize).OfType<IPrizeEvidenceLinks>(),
                        RegistrationDto { Prize: { } prize } => [prize],
                        IPrizeEvidenceLinks single => [single],
                        _ => cases
                    };
                    // Never sign ordinary evidenceLinks supplied by users.
                    var arrays = items.SelectMany(item => new[] { item.PaymentEvidenceLinks,
                        item.ReceiptEvidenceLinks, item.DisputeEvidenceLinks }).ToArray();
                    var references = arrays.SelectMany(a => a)
                        .Where(l => l.StartsWith(PrizeEvidenceService.Prefix, StringComparison.Ordinal))
                        .Distinct().ToArray();
                    if (arrays.Length > 0)
                        context.HttpContext.Response.Headers.CacheControl = "private, no-store";
                    if (references.Length == 0) return result;

                    var store = context.HttpContext.RequestServices.GetRequiredService<IPrizeEvidenceStore>();
                    var files = await store.FindByUrlsAsync(references, context.HttpContext.RequestAborted);
                    var keys = files.Where(f => f.AttachedAtUtc != null && f.ObjectKey != null)
                        .ToDictionary(f => PrizeEvidenceService.Prefix + f.Id, f => f.ObjectKey!);
                    var manager = value is ManagerEventReportPageDto
                        ? context.HttpContext.RequestServices.GetRequiredService<ICurrentUserAccessor>().UserId : null;
                    foreach (var links in arrays)
                    for (var i = 0; i < links.Length; i++)
                    {
                        var link = links[i];
                        if (!link.StartsWith(PrizeEvidenceService.Prefix, StringComparison.Ordinal)) continue;
                        links[i] = keys.TryGetValue(link, out var key)
                            ? store.SignGet(key)
                            : link + "?ticket=" + Tickets(context.HttpContext).Protect(
                                manager == null ? link : $"manager-report/{manager}/{link[PrizeEvidenceService.Prefix.Length..]}",
                                TimeSpan.FromMinutes(5));
                    }
                    return result;
                }
                catch (DomainException ex) when (ex.Code != null)
                {
                    var status = ex.Code switch
                    {
                        "PRIZE_ACCESS_DENIED" or "EVIDENCE_ACCESS_DENIED" => 403,
                        "PRIZE_AWARD_NOT_FOUND" => 404,
                        "EVIDENCE_STORAGE_UNAVAILABLE" => 503,
                        "INVALID_PRIZE_STATUS" or "CONCURRENT_PRIZE_UPDATE" => 409,
                        _ => 400
                    };
                    return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: status);
                }
            });
}
