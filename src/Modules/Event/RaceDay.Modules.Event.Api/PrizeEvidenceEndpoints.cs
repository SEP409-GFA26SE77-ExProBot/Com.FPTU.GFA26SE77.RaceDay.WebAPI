using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using RaceDay.Modules.Event.Application.Prizes;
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
            if (Tickets(context).Unprotect(ticket) != PrizeEvidenceService.Prefix + id)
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
                    IEnumerable<IPrizeEvidenceLinks> items = value switch
                    {
                        OrganizerPrizeAwardsDto list => list.Items,
                        IEnumerable<RegistrationDto> registrations => registrations.Select(r => r.Prize).OfType<IPrizeEvidenceLinks>(),
                        RegistrationDto { Prize: { } prize } => [prize],
                        IPrizeEvidenceLinks single => [single],
                        _ => []
                    };
                    ITimeLimitedDataProtector? tickets = null;
                    foreach (var item in items)
                    foreach (var links in new[] { item.PaymentEvidenceLinks, item.ReceiptEvidenceLinks, item.DisputeEvidenceLinks })
                    for (var i = 0; i < links.Length; i++)
                        if (links[i].StartsWith(PrizeEvidenceService.Prefix, StringComparison.Ordinal))
                        {
                            tickets ??= Tickets(context.HttpContext);
                            links[i] += "?ticket=" + tickets.Protect(links[i], TimeSpan.FromMinutes(5));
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
