using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Shared.Web.Auth;

namespace RaceDay.Modules.RaceMonitoring.Api;

internal static class StaffRfidEndpoints
{
    public const string SessionHeader = "X-Staff-Session";

    public static void MapStaffRfidEndpoints(this RouteGroupBuilder api)
    {
        var staff = api.MapGroup("/rfid/staff")
            .RequireAuthorization(AuthPolicies.HumanUser)
            .RequireRateLimiting("authenticated");
        staff.AddEndpointFilter(async (context, next) =>
            HasServiceKey(context.HttpContext.Request) ? Mixed() : await next(context));

        staff.MapGet("/assignments", async (StaffRfidService service, CancellationToken ct) =>
            await Send(() => service.ListAssignmentsAsync(ct)))
            .WithSummary("Phân công checkpoint của Race-staff đang đăng nhập");

        staff.MapGet("/readers", async (Guid eventId, StaffRfidService service, CancellationToken ct) =>
            await Send(() => service.ListReadersAsync(eventId, ct)))
            .WithSummary("Đầu đọc Paired đúng trạm của giải đã chọn");

        staff.MapGet("/readers/{readerId}", async (string readerId, StaffRfidService service, CancellationToken ct) =>
            await Send(() => service.GetReaderAsync(readerId, ct)))
            .WithSummary("Tải một đầu đọc sau khi kiểm lại quyền");

        staff.MapPost("/sessions", async (StaffSessionOpenRequest body, HttpContext http, StaffRfidService service, CancellationToken ct) =>
        {
            if (HasServiceKey(http.Request))
            {
                return Mixed();
            }

            return await Send(() => service.OpenAsync(body.EventId, body.ReaderId ?? "", JwtExpiry(http), ct));
        }).WithSummary("Mở phiên điều khiển idle. Không inventory.");

        staff.MapGet("/sessions/{sessionId:guid}", async (Guid sessionId, HttpContext http, StaffRfidService service, CancellationToken ct) =>
            await Session(http, () => service.StatusAsync(sessionId, Secret(http), ct)))
            .WithSummary("Trạng thái phiên. Không gia hạn.");

        staff.MapPost("/sessions/{sessionId:guid}/renew", async (Guid sessionId, HttpContext http, StaffRfidService service, CancellationToken ct) =>
            await Session(http, () => service.RenewAsync(sessionId, Secret(http), JwtExpiry(http), ct)))
            .WithSummary("Gia hạn phiên khi JWT và phân công còn hiệu lực");

        staff.MapPost("/sessions/{sessionId:guid}/scan", async (Guid sessionId, HttpContext http, StaffRfidService service, CancellationToken ct) =>
            await Session(http, () => service.SetScanningAsync(sessionId, Secret(http), true, ct)))
            .WithSummary("Bật quét checkpoint trên phiên đã mở");

        staff.MapPost("/sessions/{sessionId:guid}/scan/stop", async (Guid sessionId, HttpContext http, StaffRfidService service, CancellationToken ct) =>
            await Session(http, () => service.SetScanningAsync(sessionId, Secret(http), false, ct)))
            .WithSummary("Dừng quét và giữ phiên idle");

        staff.MapDelete("/sessions/{sessionId:guid}", async (Guid sessionId, HttpContext http, StaffRfidService service, CancellationToken ct) =>
            await Session(http, async () =>
            {
                await service.CloseAsync(sessionId, Secret(http), ct);
                return new { released = true };
            })).WithSummary("Đóng phiên và nhả đầu đọc");

        staff.MapPost("/sessions/{sessionId:guid}/timing-reads", async (
            Guid sessionId,
            TimingReadRequest body,
            HttpContext http,
            StaffRfidService service,
            CancellationToken ct) =>
            await Session(http, () => service.SubmitTimingAsync(sessionId, Secret(http), body, ct)))
            .WithSummary("Ghi timing trong phạm vi phiên Staff");

        staff.MapGet("/sessions/{sessionId:guid}/timeline", async (
            Guid sessionId,
            long? afterSequence,
            HttpContext http,
            StaffRfidService service,
            CancellationToken ct) =>
            await Session(http, () => service.TimelineAsync(sessionId, Secret(http), afterSequence, ct)))
            .WithSummary("Timeline của đúng checkpoint trong phiên");
    }

    private static async Task<IResult> Session<T>(HttpContext http, Func<Task<T>> action)
    {
        if (HasServiceKey(http.Request))
        {
            return Mixed();
        }

        return await Send(action);
    }

    private static async Task<IResult> Send<T>(Func<Task<T>> action)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (StaffSessionUnauthorizedException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (StaffRfidForbiddenException ex)
        {
            return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: StatusCodes.Status403Forbidden);
        }
        catch (StaffCheckpointUnavailableException ex)
        {
            return Results.Json(
                new { error = ex.Message, code = StaffCheckpointGateway.UnavailableCode },
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (RfidConflictException ex)
        {
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict);
        }
    }

    private static bool HasServiceKey(HttpRequest http)
        => http.Headers.ContainsKey(RfidGatewayAuthenticator.HeaderName);

    private static IResult Mixed()
        => Results.BadRequest(new { error = "Phiên Staff không dùng chung khóa đầu đọc." });

    private static string? Secret(HttpContext http)
        => http.Request.Headers.TryGetValue(SessionHeader, out var header) ? header.ToString() : null;

    private static DateTime JwtExpiry(HttpContext http)
    {
        var raw = http.User.FindFirst("exp")?.Value
            ?? http.User.FindFirst(ClaimTypes.Expiration)?.Value;
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds))
        {
            return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        }

        if (DateTime.TryParse(
                raw,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out var parsed))
        {
            return parsed.ToUniversalTime();
        }

        throw new StaffRfidForbiddenException("Không đọc được hạn JWT.");
    }

    private sealed record StaffSessionOpenRequest(Guid EventId, string? ReaderId);
}
