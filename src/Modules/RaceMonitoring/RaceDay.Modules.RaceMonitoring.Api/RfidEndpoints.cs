using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Shared.Web.Auth;

namespace RaceDay.Modules.RaceMonitoring.Api;

internal static class RfidEndpoints
{
    public static void MapRfidEndpoints(this RouteGroupBuilder api)
    {
        api.MapRfidGatewayEndpoints();
        api.MapRfidOrganizerEndpoints();
        api.MapStaffRfidEndpoints();
    }

    internal static void MapTimingReadEndpoint(this RouteGroupBuilder api)
    {
        api.MapPost("/timing-reads", async (
            TimingReadRequest body,
            HttpRequest http,
            RfidGatewayAccess access,
            IMediator mediator,
            CancellationToken ct) =>
        {
            if (!await access.AllowsAsync(body.ReaderId, ServiceKey(http), ct))
            {
                return Results.Unauthorized();
            }

            return Results.Ok(await mediator.Send(new IngestTimingReadCommand(body), ct));
        })
            .AllowAnonymous()
            .WithSummary("Nhận TimingRead từ RFID Gateway")
            .WithDescription(
                "Header X-Service-Key. Body: { readId, readerId, tagScheme, tagId, observedAtUtc, timestampSource }. "
                + "Reader trong registry chỉ nhận khóa của đúng dòng khi đã ghép. "
                + "Reader chỉ có trong cấu hình demo dùng khóa chung. "
                + "Tra reader → event/checkpoint và tag → registration trong phạm vi giải, "
                + "rồi ghi một lượt checkpoint qua CheckpointScanRecorder. "
                + "Cùng readId trả outcome Duplicate và không tạo dòng timeline thứ hai. "
                + "Checkpoint Start ghi giờ chip; Finish có giờ Start hợp lệ tự tính kết quả và đưa VĐV lên BXH organizer. "
                + "Kết quả dùng thời điểm quét, không dùng thời điểm upload. Không tự công bố BXH public.");
    }

    internal static void MapRfidGatewayEndpoints(this RouteGroupBuilder api)
    {
        var gateway = api.MapGroup("/rfid")
            .AllowAnonymous();

        gateway.MapPost("/readers/pairing-codes/redeem", async (
            RedeemRfidPairingCodeCommand body,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, body, ct))
            .WithSummary("Đổi mã ghép lấy khóa đầu đọc")
            .WithDescription(
                "Ẩn danh. Body: { code }. Không nhận mã trên query. "
                + "Mã sai, hết hạn hoặc đã dùng trả cùng một thông báo. "
                + "Response chỉ có readerId và serviceKey, mỗi khóa một lần.");

        gateway.MapGet("/read-requests/next", async (
            string? readerId,
            Guid? requestId,
            HttpRequest http,
            RfidGatewayAccess access,
            IMediator mediator,
            CancellationToken ct) =>
        {
            if (!await access.AllowsAsync(readerId, ServiceKey(http), ct))
            {
                return Results.Unauthorized();
            }

            return await Send(mediator, new ClaimNextRfidReadRequestQuery(readerId, requestId), ct);
        })
            .WithSummary("Gateway kéo lệnh đọc hoặc chế độ checkpoint")
            .WithDescription(
                "Header X-Service-Key. Query: readerId, requestId?. "
                + "command assign: đang có một yêu cầu của đúng reader. "
                + "command hold: đã xác nhận gán, chờ Bắt đầu quét checkpoint. "
                + "command checkpoint: gửi timing-reads. releaseTagIds là EPC của lượt gán cần xóa khỏi cửa sổ lọc.");

        gateway.MapPost("/read-requests/{requestId:guid}/observations", async (
            Guid requestId,
            RfidObservationRequest body,
            HttpRequest http,
            RfidGatewayAccess access,
            IMediator mediator,
            CancellationToken ct) =>
        {
            if (!await access.AllowsAsync(body.ReaderId, ServiceKey(http), ct))
            {
                return Results.Unauthorized();
            }

            return await Send(
                mediator,
                new SubmitRfidObservationsCommand(requestId, body.ReaderId, body.Epcs),
                ct);
        })
            .WithSummary("Gateway nộp EPC của lượt đọc để gán")
            .WithDescription(
                "Header X-Service-Key. Body: { readerId, epcs: [{ tagId, observedAtUtc }] }. "
                + "Không EPC thì NoTag, một EPC thì Observed, nhiều EPC thì Ambiguous. "
                + "Không ghi timing-reads và không tạo timeline.");

    }

    private static void MapRfidOrganizerEndpoints(this RouteGroupBuilder api)
    {
        var organizer = api.MapGroup("/rfid")
            .RequireAuthorization(AuthPolicies.PublicUser)
            .RequireRateLimiting("authenticated");

        organizer.MapPost("/readers/pairing-codes", async (
            IssueRfidPairingCodeCommand body,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, body, ct))
            .WithSummary("Cấp mã ghép cho một checkpoint")
            .WithDescription(
                "JWT chủ giải hoặc admin. Body: { eventId, distanceId, checkpointId }. "
                + "Checkpoint phải thuộc đúng giải và đúng cự ly. Start, checkpoint giữa và Finish dùng cùng quy trình. "
                + "Mã và readerId chỉ trả trong body lần này. Mã sống 10 phút.");

        organizer.MapPost("/readers/{readerId}/pairing-codes", async (
            string readerId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new ReissueRfidPairingCodeCommand(readerId), ct))
            .WithSummary("Cấp lại mã ghép cho cùng đầu đọc")
            .WithDescription(
                "Chủ giải. Xóa khóa hiện tại và cấp mã mới. Checkpoint không đổi. "
                + "Dùng khi Gateway đã đổi mã nhưng không lưu được file.");

        organizer.MapPost("/readers/{readerId}/revoke", async (
            string readerId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new RevokeRfidReaderCommand(readerId), ct))
            .WithSummary("Thu hồi đầu đọc")
            .WithDescription("Chủ giải. Xóa hash khóa và chuyển trạng thái revoked.");

        organizer.MapPost("/read-requests", async (
            CreateRfidReadRequestCommand body,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, body, ct))
            .WithSummary("Tạo yêu cầu đọc thẻ để gán")
            .WithDescription(
                "JWT chủ giải hoặc admin. Body: { eventId, registrationId, readerId }. "
                + "Registration Confirmed, có BIB, thuộc đúng giải. "
                + "Một reader chỉ một yêu cầu chưa kết thúc; yêu cầu thứ hai trả 409.");

        organizer.MapGet("/read-requests/{requestId:guid}", async (
            Guid requestId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new GetRfidReadRequestQuery(requestId), ct))
            .WithSummary("Xem trạng thái yêu cầu đọc");

        organizer.MapPost("/read-requests/{requestId:guid}/cancel", async (
            Guid requestId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new CancelRfidReadRequestCommand(requestId), ct))
            .WithSummary("Hủy yêu cầu đọc chưa xác nhận")
            .WithDescription("Chỉ người tạo yêu cầu, và phải là chủ giải. Đã Confirmed thì không hủy.");

        organizer.MapPost("/assignments", async (
            ConfirmRfidAssignmentCommand body,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, body, ct))
            .WithSummary("Xác nhận gán EPC")
            .WithDescription(
                "Body: { requestId, tagId }. Chỉ khi yêu cầu Observed với đúng một EPC. "
                + "Cùng cặp đăng ký và EPC trả dòng hiện có. Xung đột trả 409. "
                + "Không tạo checkpoint_scans.");

        organizer.MapPut("/assignments", async (
            SyncRfidAssignmentCommand body,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, body, ct))
            .WithSummary("Đồng bộ một cặp EPC đã gán trên máy")
            .WithDescription(
                "JWT chủ giải hoặc admin. Body: { eventId, registrationId, tagId }. "
                + "Không tạo read request hay observation. Service key của đầu đọc không gọi được lệnh này. "
                + "Registration phải thuộc đúng giải, Confirmed và có BIB. BIB lấy từ đăng ký, giữ dạng chuỗi. "
                + "Chưa có cặp thì tạo và created=true. Đúng cặp đã có, kể cả gửi lại sau khi mất phản hồi, trả cùng assignmentId và created=false. "
                + "Cùng đăng ký khác EPC, hoặc cùng EPC khác đăng ký trong giải, trả 409 và giữ dòng đang có. "
                + "Chưa Confirmed hoặc thiếu BIB trả 400. Không thấy giải, sai giải hoặc không phải chủ giải dùng cùng lỗi với GET.");

        organizer.MapGet("/assignments", async (
            Guid eventId,
            Guid registrationId,
            IMediator mediator,
            CancellationToken ct) =>
        {
            try
            {
                var found = await mediator.Send(new GetRfidAssignmentQuery(eventId, registrationId), ct);
                return found is null
                    ? Results.NotFound(new { error = "Chưa gán EPC cho đăng ký này." })
                    : Results.Ok(found);
            }
            catch (RfidConflictException ex)
            {
                return Conflict(ex);
            }
        })
            .WithSummary("Xem EPC đã gán cho một đăng ký");

        organizer.MapGet("/checkpoints", async (
            Guid eventId,
            Guid distanceId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new ListRfidCheckpointsQuery(eventId, distanceId), ct))
            .WithSummary("Checkpoint của một cự ly")
            .WithDescription(
                "JWT chủ giải hoặc admin. Query: eventId, distanceId. "
                + "Trả checkpointId của event_checkpoints, tên hiển thị, loại và km. "
                + "START, checkpoint giữa và FINISH dùng cùng danh sách. Không trả mã ghép hay khóa.");

        organizer.MapGet("/readers", async (
            Guid eventId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new ListRfidReadersQuery(eventId), ct))
            .WithSummary("Đầu đọc của giải")
            .WithDescription(
                "Reader registry của đúng giải, cộng reader demo nếu ReaderId chưa có trong registry. "
                + "Trả readerId, eventId, distanceId, checkpointId, mode và status. "
                + "Không trả hash, mã ghép hay khóa.");

        organizer.MapPost("/readers/{readerId}/checkpoint-scan", async (
            string readerId,
            IMediator mediator,
            CancellationToken ct) =>
            await Send(mediator, new StartRfidCheckpointScanCommand(readerId), ct))
            .WithSummary("Bắt đầu quét checkpoint")
            .WithDescription(
                "Chủ giải của reader. Gateway đang chờ sau khi xác nhận gán sẽ gửi timing-reads. "
                + "EPC của lượt gán không bị cửa sổ lọc 15 giây chặn ở lượt quét đầu.");
    }

    private static string? ServiceKey(HttpRequest http) =>
        http.Headers.TryGetValue(RfidGatewayAuthenticator.HeaderName, out var header)
            ? header.ToString()
            : null;

    private static async Task<IResult> Send<T>(IMediator mediator, IRequest<T> request, CancellationToken cancellationToken)
    {
        try
        {
            return Results.Ok(await mediator.Send(request, cancellationToken));
        }
        catch (RfidConflictException ex)
        {
            return Conflict(ex);
        }
    }

    private static IResult Conflict(RfidConflictException ex) =>
        Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status409Conflict);

    private sealed record RfidObservationRequest(string? ReaderId, IReadOnlyList<RfidObservedEpc>? Epcs);
}
