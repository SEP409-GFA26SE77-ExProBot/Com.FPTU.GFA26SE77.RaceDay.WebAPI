using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Certificates;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Complaints;
using RaceDay.Modules.Event.Application.Disputes;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Events.Suspensions;
using RaceDay.Modules.Event.Application.Events.Update;
using RaceDay.Modules.Event.Application.Packages;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Application.Cancellations;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Application.Reports;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Application.Supplies;
using RaceDay.Modules.Event.Infrastructure;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Shared.Web.Auth;
using RaceDay.Shared.Web.OpenApi;

namespace RaceDay.Modules.Event.Api;

public static class EventModule
{
    public static IServiceCollection AddEventModule(this IServiceCollection services, IConfiguration configuration)
    {
        // MediatR đăng ký tập trung ở Host (Program.cs)
        services.AddValidatorsFromAssembly(typeof(CreateRaceEventCommand).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(StaffDutyBehavior<,>));
        services.AddDataProtection();
        services.AddEventInfrastructure(configuration);
        services.AddSingleton(new KitPhotoPolicy(configuration.GetValue("Event:RequireKitPhoto", true)));
        var ticketQrSecret = configuration["Event:TicketQrSecret"];
        TicketQr.Configure(string.IsNullOrWhiteSpace(ticketQrSecret) ? configuration["Jwt:SigningKey"] : ticketQrSecret);
        return services;
    }

    public static IEndpointRouteBuilder MapEventEndpoints(this IEndpointRouteBuilder app)
    {
        var publicApi = app.MapGroup("/api/v1/event")
            .WithTags(ApiTags.EventPublic)
            .RequireRateLimiting("public");

        publicApi.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListPublicEventsQuery(), ct)))
            .WithSummary("Danh sách giải public (đã duyệt / mở ĐK)");

        // Không bắt đăng nhập: có token hợp lệ thì bỏ giải do chính user tổ chức (lọc ở DB).
        publicApi.MapGet("/discover", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListDiscoverableEventsQuery(), ct)))
            .WithSummary("Danh sách giải public để khám phá, trừ giải do chính người gọi tổ chức")
            .WithDescription("Giống GET /api/v1/event nhưng loại giải có organizerUserId = user_id trong token. Khách chưa đăng nhập nhận đủ danh sách public.")
            .Produces<IReadOnlyList<RaceEventListItemDto>>();

        publicApi.MapGet("/{eventId:guid}", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetRaceEventByIdQuery(eventId), ct)))
            .WithSummary("Chi tiết giải public");

        publicApi.MapGet("/{eventId:guid}/apparel", async (
            Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetPublicEventApparelQuery(eventId), ct)))
            .WithSummary("Mẫu áo, size áo và mẫu BIB public của giải")
            .WithDescription("Trả imageUrl (ảnh áo 2 mặt) và sizeChartImageUrl (ảnh bảng size) để Runner xem; chỉ xem được giải đã public.")
            .Produces<EventApparelDto>();

        publicApi.MapGet("/packages/catalog", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetPackageCatalogQuery(), ct)))
            .WithSummary("Bảng giá gói sự kiện (public) — promo codes from DB");

        publicApi.MapGet("/distances", async ([FromQuery] Guid eventId, IMediator mediator, CancellationToken ct) =>
        {
            var distances = new GetRaceEventDistancesByIdQuery(eventId);
            return Results.Ok(await mediator.Send(distances, ct));
        })
        .WithSummary("Danh sách cự ly tối giản (public) — filter/leaderboard")
        .WithDescription("id, name, distanceKm, type (chip BXH). Không trả giá vé / startAt / endAt. Organizer setup: GET /organizer/{eventId}/distances.");

        // PublicUser = RequireAuthenticatedUser — mọi user đã login (USER/RUNNER/ORGANIZER/…)
        publicApi.MapGet("/{eventId:guid}/distances/{distanceId:guid}/leaderboard", async (
            Guid eventId,
            Guid distanceId,
            string? gender,    // Thêm tham số gender
            int? page,
            int? pageSize,
            IMediator mediator,
            CancellationToken ct) =>
        {
            // Chỉ hiện khi organizer đã Publish kết quả cự ly.
            var query = new GetDistanceLeaderboardQuery(
                eventId, distanceId, gender, page ?? 1, pageSize ?? 50, RequirePublished: true);
            return Results.Ok(await mediator.Send(query, ct));
        })
        .WithSummary("Bảng xếp hạng cự ly đã công bố (Phân trang, Lọc Giới tính)");

        // không bắt role ORGANIZER riêng (không cần duyệt tài khoản organizer).
        var organizerApi = app.MapGroup("/api/v1/event/organizer")
            .WithTags(ApiTags.EventOrganizer)
            .RequireAuthorization(AuthPolicies.PublicUser)
            .RequireRateLimiting("authenticated");

        organizerApi.MapGet("/dashboard", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RaceDay.Modules.Event.Application.Dashboard.GetOrganizerDashboardQuery(), ct)))
            .Produces<RaceDay.Modules.Event.Application.Dashboard.OrganizerDashboardDto>()
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Dashboard tổng quan các giải thuộc Organizer hiện tại");

        organizerApi.MapGet("/{eventId:guid}/dashboard", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RaceDay.Modules.Event.Application.Dashboard.GetEventDashboardQuery(eventId), ct)))
            .Produces<RaceDay.Modules.Event.Application.Dashboard.EventDashboardDto>()
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Dashboard một giải: đăng ký, check-in, thi đấu và chuẩn bị");

        organizerApi.MapGet("/{eventId:guid}/dashboard/registrations-trend", async (
            Guid eventId, DateOnly? from, DateOnly? to, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RaceDay.Modules.Event.Application.Dashboard.GetRegistrationTrendQuery(eventId, from, to), ct)))
            .Produces<RaceDay.Modules.Event.Application.Dashboard.RegistrationTrendDto>()
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Đăng ký mới theo ngày Việt Nam và cự ly, không phải vé đã thanh toán");

        organizerApi.MapGet("/mine", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListOrganizerEventsQuery(), ct)))
            .WithSummary("Danh sách giải của tôi (organizer)");

        organizerApi.MapPost("/uploads", async (
            IFormFile file, string? purpose, [FromForm] Guid? awardId,
            [FromServices] PrizeEvidenceService evidence,
            IFileStorage storage,
            CancellationToken ct) =>
        {
            if (purpose == PrizeEvidence.Payment)
            {
                await using var image = file.OpenReadStream();
                return Results.Ok(await evidence.UploadAsync(awardId, purpose, image, file.Length, file.FileName, file.ContentType, ct));
            }
            if (purpose?.Trim().StartsWith("prize-", StringComparison.OrdinalIgnoreCase) == true)
                return Results.BadRequest(new { error = "Purpose không hợp lệ.", code = "INVALID_EVIDENCE" });

            // Separate R2/local prefixes: banner ≠ hồ sơ giấy phép ≠ runner health-certs.
            var folder = ResolveOrganizerUploadFolder(purpose);
            if (folder is null)
            {
                return Results.BadRequest(new
                {
                    message = "purpose không hợp lệ. Dùng: banner | document (mặc định) | shirt | bib | prize-payment."
                });
            }

            var imageOnly = folder is "event-banners" or "event-apparel";
            var validation = await ValidateSafeUploadAsync(file, imageOnly, ct);
            if (validation.Error is not null)
            {
                return Results.BadRequest(new
                {
                    message = validation.Error,
                    error = validation.Error,
                    code = "INVALID_UPLOAD_FILE"
                });
            }

            await using var stream = file.OpenReadStream();
            var stored = await storage.UploadAsync(
                stream,
                validation.SafeFileName,
                validation.CanonicalContentType,
                folder: folder,
                ct);
            return Results.Ok(stored);
        })
        .WithFormOptions(memoryBufferThreshold: 5 * 1024 * 1024)
        .WithPrizeEvidence().Produces<StoredFile>()
        .DisableAntiforgery()
        .WithSummary("BTC upload file hoặc ảnh chuyển thưởng")
        .WithDescription(
            "Query purpose=prize-payment yêu cầu form awardId, file JPG/PNG/WEBP ≤ 5 MB. purpose=banner → folder event-banners; "
            + "purpose=document (default) → event-docs; purpose=shirt|bib → event-apparel. "
            + "Runner giấy khám: POST /api/v1/event/uploads → health-certs.");

        organizerApi.MapPost("/", async (CreateRaceEventCommand command, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(command, ct);
            return Results.Created($"/api/v1/event/{result.Id}", result);
        })
        .WithSummary("Tạo giải (JSON) — wizard cấp phép + cự ly")
        .WithDescription(
            "Auth: user đã đăng nhập (PublicUser). "
            + "Body gọn: name, location, date, startTime?, totalRunners, organizer (+ beneficiaryAccount khi gửi duyệt), "
            + "distances[] (name, distanceKm, capacity, basePrice), "
            + "documents[] sau /organizer/uploads, rules (checklist an toàn), submitForApproval. "
            + "coordinates optional (mặc định 0,0). Không nhận weather/permitDocument/ticketPricing/merchandise/rewards/route.")
        .Accepts<CreateRaceEventCommand>("application/json")
        .Produces<RaceEventDto>(StatusCodes.Status201Created);

        organizerApi.MapGet("/name-availability", async (
            [FromQuery] string? name,
            [FromQuery] Guid? excludeEventId,
            IRaceEventRepository events,
            CancellationToken ct) =>
        {
            var trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                return Results.Ok(new { available = false, message = "Tên giải không được để trống." });
            }

            var taken = await events.NameExistsAsync(trimmed, excludeEventId, ct);
            return Results.Ok(new
            {
                available = !taken,
                message = taken ? RaceEventNames.TakenMessage(trimmed) : null
            });
        })
        .WithSummary("Kiểm tra tên giải còn trống (duy nhất toàn hệ thống)")
        .WithDescription("excludeEventId = giải đang sửa (không tính trùng với chính nó). So sánh không phân biệt hoa thường.");

        organizerApi.MapPut("/{eventId:guid}/profile", async (Guid eventId, UpdateDraftProfileRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdateDraftRaceEventCommand(
                eventId, body.Name, body.Tagline, body.Location, body.Date,
                body.StartTime, body.Description, body.BannerImage,
                body.TotalRunners, body.Organizer, body.Rules,
                body.TicketPricing,
                body.SetRegistrationWindow,
                body.RegistrationOpensAtUtc,
                body.Documents, body.EndDate, body.ClearEndDate,
                body.SetBibConfig, body.BibPrefix, body.BibRangeStart, body.BibRangeEnd), ct);
            return Results.Ok(result);
        })
        .WithSummary("Cập nhật hồ sơ giải draft/rejected (partial update)")
        .WithDescription(
            "Organizer điền dần: name, tagline, location, date, startTime, description, bannerImage, "
            + "totalRunners, organizer (bank), rules, ticketPricing, documents (giải thưởng: PUT /organizer/{eventId}/prizes). "
            + "setRegistrationWindow + registrationOpensAtUtc/ClosesAtUtc (closes ≤ packageExpires). "
            + "setBibConfig đã ngưng — dùng PUT /organizer/{eventId}/bib-configs (dải theo từng cự ly).");

        organizerApi.MapPut("/{eventId:guid}/prizes", async (
            Guid eventId, ReplaceEventPrizesRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReplaceEventPrizesCommand(eventId, body.Prizes ?? []), ct)))
            .WithSummary("Thay toàn bộ giải thưởng của giải")
            .WithDescription(
                "Body: { prizes: [{ distanceId, gender: male|female, rank, title, amount, reward? }] }. "
                + "Mỗi (cự ly, giới tính, hạng) một dòng; amount là VNĐ nguyên (0 = chỉ hiện vật, cần reward). "
                + "Chủ giải / Admin, chỉ khi giải ở trạng thái nháp hoặc bị từ chối. Đọc qua GET /event/{eventId} (prizes).")
            .Produces<IReadOnlyList<EventPrizeDto>>();

        organizerApi.MapGet("/{eventId:guid}/prize-awards", async (
            Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListOrganizerPrizeAwardsQuery(eventId), ct)))
            .WithPrizeEvidence()
            .WithSummary("Trao giải: danh sách VĐV trúng giải + STK nhận tiền")
            .WithDescription(
                "Chủ giải / Admin. Danh sách tạo khi công bố kết quả cự ly. "
                + "status = notified (chờ chuyển) | paid | not_received (VĐV báo chưa nhận) | received.")
            .Produces<OrganizerPrizeAwardsDto>();

        organizerApi.MapPost("/{eventId:guid}/prize-awards/{awardId:guid}/confirm-paid", async (
            Guid eventId, Guid awardId, ConfirmPrizeEvidenceRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ConfirmPrizePaidCommand(eventId, awardId, body.EvidenceLinks), ct)))
            .Accepts<ConfirmPrizeEvidenceRequest>("application/json")
            .WithPrizeEvidence()
            .WithSummary("BTC xác nhận đã chuyển tiền thưởng")
            .WithDescription("Body evidenceLinks gồm 1–5 fileUrl prize-payment. notified hoặc not_received → paid. Cần VĐV đã nhập số tài khoản.")
            .Produces<OrganizerPrizeAwardDto>();

        organizerApi.MapGet("/{eventId:guid}/distances", async (
            Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetOrganizerDistancesQuery(eventId), ct)))
            .WithSummary("Chi tiết cự ly + ticketPricing (organizer)")
            .WithDescription(
                "Chủ giải / admin. Trả distances (name, km, capacity, basePrice, startAt, endAt) + ticketPricing. "
                + "Không lẫn GET public /event/distances (filter tối giản).")
            .Produces<OrganizerDistancesDetailDto>();

        organizerApi.MapGet("/{eventId:guid}/distances/{distanceId:guid}/leaderboard", async (
            Guid eventId,
            Guid distanceId,
            string? gender,
            int? page,
            int? pageSize,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new GetDistanceLeaderboardQuery(
                    eventId, distanceId, gender, page ?? 1, pageSize ?? 50, RequirePublished: false), ct)))
            .WithSummary("CRUD bảng xếp hạng: đọc bảng xếp hạng theo cự ly")
            .WithDescription("Chủ giải hoặc Admin xem bản nháp/đã ghi finish kể cả khi chưa Publish.");

        organizerApi.MapGet("/{eventId:guid}/distances/{distanceId:guid}/results-publish", async (
            Guid eventId,
            Guid distanceId,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetDistanceResultsPublishStatusQuery(eventId, distanceId), ct)))
            .WithSummary("Trạng thái công bố kết quả cự ly")
            .Produces<DistanceResultsPublishStatusDto>();

        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/results-publish", async (
            Guid eventId,
            Guid distanceId,
            SetDistanceResultsPublishedRequest body,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new SetDistanceResultsPublishedCommand(eventId, distanceId, body.Published), ct)))
            .WithSummary("Publish / Unpublish kết quả cự ly ra BXH public")
            .Produces<DistanceResultsPublishStatusDto>();

        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/leaderboard", async (
            Guid eventId,
            Guid distanceId,
            UpsertLeaderboardResultRequest body,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreateLeaderboardResultCommand(
                eventId, distanceId, body.UserId, body.TotalTime, body.StartAtUtc, body.FinishedAtUtc), ct);
            return Results.Created(
                $"/api/v1/event/organizer/{eventId}/distances/{distanceId}/leaderboard/user/{body.UserId}",
                result);
        })
        .WithSummary("CRUD bảng xếp hạng: thêm kết quả finish")
        .WithDescription("Chủ giải hoặc Admin thêm thủ công kết quả cho một đăng ký đã được duyệt.")
        .Produces<LeaderboardItemDto>(StatusCodes.Status201Created);

        organizerApi.MapPut("/{eventId:guid}/distances/{distanceId}/leaderboard/user/{userId:guid}", async (
            Guid eventId,
            Guid distanceId,
            Guid userId,
            UpdateLeaderboardResultRequest body,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(new UpdateLeaderboardResultCommand(
                eventId, distanceId, userId, body.TotalTime, body.StartAtUtc, body.FinishedAtUtc), ct)))
            .WithSummary("CRUD bảng xếp hạng: cập nhật kết quả theo UserId")
            .Produces<LeaderboardItemDto>();

        organizerApi.MapDelete("/{eventId:guid}/distances/{distanceId:guid}/leaderboard/user/{userId:guid}", async (
            Guid eventId,
            Guid distanceId,
            Guid userId,
            IMediator mediator,
            CancellationToken ct) =>
        {
            await mediator.Send(new DeleteLeaderboardResultCommand(eventId, distanceId, userId), ct);
            return Results.NoContent();
        })
        .WithSummary("CRUD bảng xếp hạng: xóa kết quả theo UserId")
        .WithDescription("Xóa kết quả của UserId khỏi bảng xếp hạng và đưa đăng ký về trạng thái confirmed.");

        organizerApi.MapGet("/{eventId:guid}/distances/{distanceId:guid}/leaderboard/pdf", async (
            Guid eventId,
            Guid distanceId,
            IMediator mediator,
            IRaceEventRepository events,
            ICurrentUserAccessor currentUser,
            ILeaderboardPdfService pdfService,
            CancellationToken ct) =>
        {
            var userId = currentUser.UserId;
            var race = await events.GetByIdWithDetailsAsync(eventId, ct)
                ?? throw new DomainException("Không tìm thấy giải.");
            if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
            {
                throw new DomainException("Bạn không có quyền xuất bảng xếp hạng của giải này.");
            }

            var distance = race.GetDistance(distanceId);
            var items = await LoadAllLeaderboardItemsAsync(eventId, distanceId, mediator, ct);
            var pdf = pdfService.GenerateLeaderboardPdf(race.Name, distance.Name, items);
            var safeEventName = string.Join("_", race.Name.Split(Path.GetInvalidFileNameChars()));
            var safeDistanceName = string.Join("_", distance.Name.Split(Path.GetInvalidFileNameChars()));
            return Results.File(
                pdf,
                "application/pdf",
                $"leaderboard-{safeEventName}-{safeDistanceName}.pdf");
        })
        .WithSummary("Xuất bảng xếp hạng một cự ly của một giải ra PDF")
        .WithDescription("Mỗi lần gọi trả về một file PDF gồm toàn bộ VĐV đã hoàn thành cự ly. Chỉ chủ giải hoặc Admin.");

        organizerApi.MapPut("/{eventId:guid}/kit-pickup", async (
            Guid eventId, UpdateKitPickupRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new UpdateKitPickupCommand(eventId, body), ct)))
            .WithSummary("BTC đặt giờ mở/đóng check-in (chung và riêng từng cự ly) và địa điểm nhận race kit")
            .WithDescription("Body { opensAt, closesAt, location, distances: [{ distanceId, opensAt, closesAt }] } — giờ Việt Nam dạng yyyy-MM-ddTHH:mm. "
                + "Bỏ trống cả opensAt và closesAt = dùng mặc định (giờ xuất phát − 3 giờ → giờ xuất phát). "
                + "Cự ly bỏ trống cả hai mốc thì theo khung chung; cự ly không có trong distances giữ nguyên khung đang lưu.");

        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/simulation/open-runner-check-in", async (
            Guid eventId, Guid distanceId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new OpenSimulationRunnerCheckInCommand(eventId, distanceId), ct)))
            .WithSummary("Mô phỏng: mở check-in của một cự ly trong 60 phút, đóng đăng ký, không đổi lịch giải")
            .WithDescription("Đặt khung check-in riêng của cự ly và bỏ mốc đã xuất phát của lượt trước. Khung chung và cự ly khác giữ nguyên; "
                + "check-in nhân sự cũng mở trong khung này.");

        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/simulation/start-now", async (
            Guid eventId, Guid distanceId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SimulationStartNowCommand(eventId, distanceId), ct)))
            .WithSummary("Mô phỏng: đặt giờ xuất phát cự ly = bây giờ (giờ Việt Nam)")
            .WithDescription("Đặt ngày xuất phát của cự ly = hôm nay và StartAt = giờ:phút hiện tại theo Asia/Ho_Chi_Minh, cut-off tính theo cự ly. "
                + "Ngày giờ của cự ly khác giữ nguyên; EventDate, EndDate và StartTime của giải tính lại từ các cự ly, giải đang mở ĐK chuyển sang Closed. "
                + "Chỉ chủ giải, và chỉ khi Simulation được bật. "
                + "VĐV đã duyệt của cự ly chưa check-in chuyển DNS ngay (dnsCount). Từ lúc này cự ly không nhận check-in nữa "
                + "(DISTANCE_STARTED), kể cả VĐV được duyệt sau đó và khi khung giờ còn mở. Cự ly đã kết thúc mà chưa công bố kết quả thì chạy lại từ đầu.")
            .Produces<SimulationStartNowDto>();

        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/simulation/open-check-in", async (
            Guid eventId, Guid distanceId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SimulationStartNowCommand(
                eventId, distanceId, SimulationStartNowCommand.OpenCheckInLeadMinutes), ct)))
            .WithSummary("Mô phỏng: mở check-in nhân sự ngay (xuất phát = bây giờ + 1 giờ)")
            .WithDescription("Đặt ngày giờ xuất phát của cự ly = bây giờ + 60 phút theo Asia/Ho_Chi_Minh, "
                + "nên check-in nhân sự (mở 3 ngày trước giờ xuất phát) mở ngay. EventDate và StartTime của giải tính lại từ các cự ly, giải đang mở ĐK chuyển sang Closed. "
                + "Chỉ chủ giải, và chỉ khi Simulation được bật.")
            .Produces<SimulationStartNowDto>();

        organizerApi.MapGet("/{eventId:guid}/suspension", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetOrganizerSuspensionQuery(eventId), ct)))
            .WithSummary("Tình trạng đình chỉ của giải + đơn kháng cáo (chủ giải)")
            .WithDescription("kind: manager (kháng cáo được) | package-expired (hết hạn gói, không kháng cáo) | null (không bị đình chỉ).")
            .Produces<OrganizerSuspensionDto>();

        organizerApi.MapPost("/{eventId:guid}/suspension/appeals", async (
            Guid eventId, SubmitAppealRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SubmitSuspensionAppealCommand(eventId, body.Message, body.EvidenceLinks), ct)))
            .WithSummary("BTC gửi giải trình / kháng cáo đình chỉ")
            .WithDescription("Body { message (≤ 2000), evidenceLinks? (≤ 5 URL http/https) }. Mỗi lần đình chỉ chỉ một đơn chờ; "
                + "bị từ chối thì gửi đơn mới.")
            .Produces<OrganizerSuspensionDto>();

        organizerApi.MapGet("/{eventId:guid}/apparel", async (
            Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetEventApparelQuery(eventId), ct)))
            .WithSummary("Mẫu áo, size áo và mẫu thiết kế BIB")
            .WithDescription("Đọc cấu hình thiết kế apparel; độc lập với cấu hình dải số BIB.")
            .Produces<EventApparelDto>();

        organizerApi.MapPut("/{eventId:guid}/apparel", async (
            Guid eventId, ReplaceEventApparelRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReplaceEventApparelCommand(eventId, body.Shirt, body.Bib, body.ShirtSizes), ct)))
            .WithSummary("Thay thế cấu hình mẫu áo, size áo và mẫu BIB")
            .WithDescription("Body gồm shirt (name, description, imageUrl = ảnh áo 2 mặt, sizeChartImageUrl = ảnh bảng size) "
                + "và bib (name, description, imageUrl), shirtSizes (1–20 size cho VĐV chọn, mỗi size ≤ 20 ký tự; bỏ trống = giữ nguyên). Ảnh tải lên R2 qua POST /organizer/{eventId}/apparel/images; DB chỉ lưu URL.")
            .Accepts<ReplaceEventApparelRequest>("application/json")
            .Produces<EventApparelDto>();

        organizerApi.MapPost("/{eventId:guid}/apparel/images", async (
            Guid eventId,
            IFormFile file,
            [FromForm] string kind,
            IMediator mediator,
            CancellationToken ct) =>
        {
            await using var stream = file.OpenReadStream();
            var stored = await mediator.Send(new UploadApparelImageCommand(
                eventId,
                kind,
                stream,
                file.FileName,
                string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType,
                file.Length), ct);
            return Results.Ok(stored);
        })
            .DisableAntiforgery()
            .WithSummary("Tải ảnh race-kit (ảnh áo 2 mặt, ảnh bảng size, ảnh BIB) lên R2 qua API")
            .WithDescription("Multipart: file (JPG/PNG/WEBP ≤ 10 MB) + kind = shirt | size-chart | bib. Chỉ chủ giải hoặc Admin. "
                + "API đẩy file lên storage (R2) và trả fileUrl; gửi fileUrl trong PUT /organizer/{eventId}/apparel để lưu vào DB.")
            .Produces<StoredFile>();

        organizerApi.MapPut("/{eventId:guid}/bib-configs", async (
            Guid eventId, ReplaceDistanceBibConfigsRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ReplaceEventDistanceBibConfigsCommand(
                eventId, body.Distances), ct);
            return Results.Ok(result);
        })
        .WithSummary("Cấu hình dải BIB theo từng cự ly")
        .WithDescription(
            "Mỗi cự ly: prefix (gợi ý số km: 15/21/42…) + từ số/đến số 1–9999 (cấp dạng 0001). "
            + "Không trùng dải số giữa các cự ly; tổng dải ≤ quy mô gói; mỗi dải ≥ sức chứa cự ly.")
        .Accepts<ReplaceDistanceBibConfigsRequest>("application/json")
        .Produces<RaceEventDto>();

        organizerApi.MapPut("/{eventId:guid}/distances", async (
            Guid eventId, ReplaceDistancesRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new ReplaceEventDistancesCommand(
                eventId, body.Distances, body.TicketPricing), ct);
            return Results.Ok(result);
        })
        .WithSummary("Cập nhật / thay thế danh sách cự ly (+ ticketPricing)")
        .WithDescription(
            "Gửi id để giữ cự ly (map/staff/reg không gãy); "
            + "không id = thêm mới; bỏ id khỏi list = xóa (chặn nếu đã có ĐK). "
            + "Body: name, distanceKm, capacity, basePrice, type? (chip BXH: 3KM/HM/M/OTHER), startAt?, endAt?, "
            + "startDate?, endDate? (yyyy-MM-dd, bỏ trống = theo ngày giải). Currency luôn VND. "
            + "Dải BIB đã đặt tự dời theo capacity. "
            + "Tổng capacity ≤ TotalRunnersCap khi có gói. Map route vẫn theo distanceKm.");

        organizerApi.MapPost("/packages/purchases", async (CreatePackagePurchaseRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreatePackagePurchaseCommand(
                body.OrgName, body.OrgIntro, body.OrgAddress, body.InvoiceInfo,
                body.DurationMonths, body.ParticipantCap, body.PromoCode), ct);
            return Results.Created($"/api/v1/event/organizer/packages/purchases/{result.Id}", result);
        })
        .WithSummary("Tạo đơn mua gói sự kiện → pending_payment")
        .WithDescription(
            "Organizer chọn gói (tháng × sức chứa) + thông tin BTC + promo. "
            + "Tiếp: POST /api/v1/payment/checkout/package.")
        .Produces<PackagePurchaseDto>(StatusCodes.Status201Created);

        organizerApi.MapGet("/packages/purchases/{purchaseId:guid}", async (Guid purchaseId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetPackagePurchaseQuery(purchaseId), ct)))
            .WithSummary("Chi tiết đơn mua gói sự kiện");

        organizerApi.MapPost("/packages/purchases/{purchaseId:guid}/cancel", async (Guid purchaseId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CancelPackagePurchaseCommand(purchaseId), ct)))
            .WithSummary("Hủy đơn mua gói đang chờ thanh toán")
            .WithDescription("Chỉ pending_payment. FE: nút «Hủy thanh toán» trên checkout gói.");

        organizerApi.MapPost("/{eventId:guid}/submit", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SubmitRaceEventCommand(eventId), ct)))
            .WithSummary("Gửi duyệt từ Draft / Rejected");

        organizerApi.MapPost("/{eventId:guid}/open-registration", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new OpenRegistrationCommand(eventId), ct)))
            .WithSummary("Mở đăng ký VĐV — bước riêng sau khi admin đã duyệt (Approved)")
            .WithDescription(
                "Duyệt giải không tự mở ĐK. Sau approve, status = approved (public có thể xem). "
                + "Gọi API này để chuyển → registration-open thì VĐV mới POST .../registrations được.");

        organizerApi.MapPost("/{eventId:guid}/close-registration", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CloseRegistrationCommand(eventId), ct)))
            .WithSummary("Đóng đăng ký VĐV (registration-open → closed)");

        organizerApi.MapPost("/{eventId:guid}/cancel", async (
            Guid eventId, CancelRaceEventRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CancelRaceEventCommand(eventId, body.Reason ?? string.Empty), ct)))
            .WithSummary("BTC huỷ giải (có hiệu lực ngay, không cần admin duyệt)")
            .WithDescription(
                "Body: { reason } (10–1000 ký tự). Chỉ khi giải approved / registration-open / closed và chưa tới giờ mở "
                + "check-in (giờ nhận kit) và chưa VĐV nào check-in. Giải → cancelled; đơn chờ thanh toán bị huỷ; "
                + "mỗi vé đã thanh toán → cancelled + khoản hoàn 100% tiền vé (phí gói giải không hoàn). "
                + "Finance tạo yêu cầu hoàn 100% cho từng vé (VĐV nhập STK, Manager duyệt + chuyển VietQR). Email từng VĐV kèm link vé.")
            .Produces<CancelRaceEventResultDto>();


        organizerApi.MapGet("/{eventId:guid}/registrations", async (Guid eventId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return Results.Ok(await mediator.Send(new ListEventRegistrationsQuery(eventId), ct));
        })
            .WithSummary("Danh sách đăng ký của giải")
            .WithDescription("Race-staff đang được phân công chỉ nhận các trường hồ sơ phục vụ ngày đua.");

        organizerApi.MapPost("/registrations/{registrationId:guid}/approve", async (
            Guid registrationId, ApproveRegistrationRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ApproveRegistrationCommand(registrationId, body?.BibNumber), ct)))
            .WithSummary("Duyệt đăng ký VĐV (bibNumber null → tự cấp số)");

        organizerApi.MapPost("/registrations/{registrationId:guid}/reject", async (
            Guid registrationId, RejectRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RejectRegistrationCommand(registrationId, body.Reason), ct)))
            .WithSummary("Từ chối đăng ký VĐV");

        MapOrganizerStaff(organizerApi);

        organizerApi.MapGet("/{eventId:guid}/supplies", async (
            Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListEventSuppliesQuery(eventId), ct)))
            .WithSummary("Danh sách vật phẩm tiếp tế (đơn vị thùng)");

        organizerApi.MapPut("/{eventId:guid}/supplies", async (
            Guid eventId, UpdateEventSuppliesRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReplaceEventSuppliesCommand(eventId, body), ct)))
            .WithSummary("Thay thế toàn bộ danh sách vật phẩm tiếp tế");

        organizerApi.MapPost("/{eventId:guid}/supplies", async (
            Guid eventId, CreateEventSupplyRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new AddEventSupplyCommand(eventId, body), ct)))
            .WithSummary("Thêm 1 vật phẩm tiếp tế");

        organizerApi.MapDelete("/{eventId:guid}/supplies/{supplyId:guid}", async (
            Guid eventId, Guid supplyId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeleteEventSupplyCommand(eventId, supplyId), ct);
            return Results.NoContent();
        })
            .WithSummary("Xóa 1 vật phẩm tiếp tế");

        // ── Endpoints Khiếu Nại cho Organizer ──
        organizerApi.MapGet("/complaints", async (
            [FromQuery] Guid? eventId,
            [FromQuery] string? status,
            [FromQuery] DateTime? fromDate,
            [FromQuery] DateTime? toDate,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListOrganizerComplaintsQuery(eventId, status, fromDate, toDate, page ?? 1, pageSize ?? 10), ct)))
            .WithSummary("Organizer xem danh sách khiếu nại gom nhóm theo giải")
            .WithDescription("Hỗ trợ lọc theo trạng thái (Pending/Accepted/Rejected), khoảng thời gian và phân trang.");

        organizerApi.MapPost("/complaints/{complaintId:guid}/reply", async (
            Guid complaintId,
            ReplyComplaintRequest body,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReplyComplaintCommand(complaintId, body.ResponseContent, body.Decision), ct)))
            .WithSummary("Organizer gửi phản hồi và quyết định khiếu nại (Accepted/Rejected)");

        var userApi = app.MapGroup("/api/v1/event")
            .WithTags(ApiTags.EventRunner)
            .RequireAuthorization(AuthPolicies.PublicUser)
            .RequireRateLimiting("public");

        userApi.MapPost("/uploads", async (
            IFormFile file, string? purpose, [FromForm] Guid? registrationId,
            [FromServices] PrizeEvidenceService evidence,
            IFileStorage storage,
            CancellationToken ct) =>
        {
            if (purpose is PrizeEvidence.Receipt or PrizeEvidence.Dispute)
            {
                await using var image = file.OpenReadStream();
                return Results.Ok(await evidence.UploadAsync(registrationId, purpose, image, file.Length, file.FileName, file.ContentType, ct));
            }
            if (purpose?.Trim().StartsWith("prize-", StringComparison.OrdinalIgnoreCase) == true)
                return Results.BadRequest(new { error = "Purpose không hợp lệ.", code = "INVALID_EVIDENCE" });

            var validation = await ValidateSafeUploadAsync(file, imageOnly: false, ct);
            if (validation.Error is not null)
            {
                return Results.BadRequest(new
                {
                    message = validation.Error,
                    error = validation.Error,
                    code = "INVALID_UPLOAD_FILE"
                });
            }

            await using var stream = file.OpenReadStream();
            var stored = await storage.UploadAsync(
                stream,
                validation.SafeFileName,
                validation.CanonicalContentType,
                folder: "health-certs",
                ct);
            return Results.Ok(stored);
        })
        .WithFormOptions(memoryBufferThreshold: 5 * 1024 * 1024)
        .WithPrizeEvidence().Produces<StoredFile>()
        .DisableAntiforgery()
        .WithSummary("VĐV upload giấy khám hoặc ảnh thưởng")
        .WithDescription("Không truyền purpose cho giấy khám. Query purpose=prize-receipt hoặc prize-dispute yêu cầu form registrationId, file JPG/PNG/WEBP ≤ 5 MB.");

        userApi.MapGet("/prize-evidence/{id:guid}", PrizeEvidenceEndpoints.Read)
            .WithPrizeEvidence()
            .Produces(200, contentType: "image/jpeg", additionalContentTypes: ["image/png", "image/webp"])
            .WithSummary("Xem ảnh cũ trong PostgreSQL với ticket 5 phút và quyền trên giải thưởng");

        userApi.MapGet("/registrations/mine", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListMyRegistrationsQuery(), ct)))
            .WithPrizeEvidence()
            .Produces<IReadOnlyList<RegistrationDto>>()
            .WithSummary("Đăng ký của tôi (FE /my-registrations)");

        userApi.MapGet("/joined/recent", async (int? page, int? pageSize, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListRecentJoinedEventsQuery(page ?? 1, pageSize ?? 20), ct)))
            .WithSummary("Các giải runner đã tham gia trong 1 tháng gần đây")
            .WithDescription("Theo ngày diễn ra giải, từ ngày UTC hiện tại lùi 1 tháng đến hôm nay (bao gồm hai đầu). Chỉ lấy đăng ký confirmed/finished; mỗi giải xuất hiện một lần. Có phân trang.")
            .Produces<RunnerPageDto<RecentJoinedEventDto>>();

        userApi.MapGet("/leaderboards/mine", async (
                Guid? eventId, Guid? distanceId, string? gender, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetMyLeaderboardResultsQuery(eventId, distanceId, gender), ct)))
            .WithSummary("Bảng xếp hạng / Thành tích cá nhân của Runner đang đăng nhập")
            .WithDescription("Trả về danh sách kết quả các giải & cự ly mà Runner đã hoàn thành (Finished) kèm thứ hạng (Rank), Total Time (chip time), Pace. "
                + "eventId/distanceId/gender (All|Male|Female) là bộ lọc tuỳ chọn; có gender thì Rank là hạng trong giới tính đó. Bằng chip time → đồng hạng.");

        userApi.MapGet("/registrations/{registrationId:guid}", async (Guid registrationId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetMyRegistrationByIdQuery(registrationId), ct)))
            .WithPrizeEvidence()
            .Produces<RegistrationDto>()
            .WithSummary("Chi tiết đăng ký / ticket (BIB + qrPayload khi confirmed)");

        userApi.MapPost("/registrations/{registrationId:guid}/cancel", async (Guid registrationId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CancelUnpaidRegistrationCommand(registrationId), ct)))
            .WithSummary("VĐV hủy đơn chờ thanh toán");

        userApi.MapPut("/registrations/{registrationId:guid}/resubmit", async (
            Guid registrationId, ResubmitRegistrationRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(body.ToCommand(registrationId), ct)))
            .WithSummary("Legacy: sửa & nộp lại đơn Rejected cũ (policy mới: reject → hủy + hoàn; ưu tiên đăng ký mới)");

        userApi.MapGet("/staff/events/{eventId:guid}/emergency-contact", async Task<IResult> (
            Guid eventId, string bibNumber, Guid? distanceId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            if (string.IsNullOrWhiteSpace(bibNumber) || bibNumber.Trim().Length > 30)
                return Results.BadRequest(new { error = "BIB phải có từ 1 đến 30 ký tự." });

            var result = await mediator.Send(new LookupEmergencyContactQuery(eventId, bibNumber, distanceId), ct);
            return result.Status switch
            {
                ContactLookupStatus.Found => Results.Ok(result.Contact),
                ContactLookupStatus.NotFound => Results.NotFound(new { error = "Không tìm thấy VĐV." }),
                ContactLookupStatus.Ambiguous => Results.Conflict(new
                {
                    error = distanceId is null ? "BIB bị trùng. Vui lòng chọn cự ly (distanceId)."
                        : "BIB bị trùng trong cùng cự ly. Vui lòng liên hệ BTC."
                }),
                _ => Results.Forbid()
            };
        })
            .WithSummary("Tra cứu hồ sơ, bệnh lý và liên hệ khẩn cấp của VĐV theo BIB")
            .WithDescription("Chỉ Race-staff Active của giải. Nếu BIB trùng giữa các cự ly, truyền thêm distanceId. "
                + "medicalCodes là danh sách mã bệnh lý đã khai báo. Giá trị null nghĩa là không đọc được dữ liệu.")
            .Produces<RunnerEmergencyContactDto>()
            .Produces(400).Produces(401).Produces(403).Produces(404).Produces(409);

        userApi.MapGet("/staff/me", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListMyStaffAssignmentsQuery(), ct)))
            .WithSummary("Các giải staff/volunteer đang được assign (Active)");

        // Race-staff page "Ghi nhận DNS/DNF/DQ": look up a BIB, record a decision by BIB, list the event's decisions.
        userApi.MapGet("/race-status/lookup", async (Guid eventId, string bib, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new LookupRaceStatusRunnerQuery(eventId, bib), ct)))
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Tra BIB → \"BIB-Họ tên\" để ghi nhận DNS / DNF / DQ")
            .WithDescription("Query: eventId, bib. Admin, chủ giải hoặc Race-staff Active của đúng giải.")
            .Produces<RaceStatusRunnerDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        userApi.MapPost("/race-status", async (RecordRaceStatusRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new RecordRaceStatusByBibCommand(body.EventId, body.Bib, body.Status, body.Reason), ct)))
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Ghi nhận DNS / DNF / DQ cho VĐV theo BIB")
            .WithDescription("Body: { eventId, bib, status: dns|dnf|dq, reason: 1–1000 ký tự }. "
                + "Admin, chủ giải hoặc Race-staff Active đã liên kết tài khoản của đúng giải. "
                + "DNS: chưa qua thảm xuất phát, đã đến giờ xuất phát; DNF: đang chạy; DQ: chưa chạy/đang chạy/đã finish. "
                + "Không đảo quyết định. Gửi lại cùng status/reason trả quyết định ban đầu. "
                + "409: trạng thái đã bị cập nhật đồng thời, cần tải lại dữ liệu.")
            .Produces<RaceStatusEntryDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .Produces(StatusCodes.Status409Conflict);

        userApi.MapGet("/race-status", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListEventRaceStatusQuery(eventId), ct)))
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Danh sách DNS / DNF / DQ đã ghi nhận trong giải (mới nhất trước)")
            .WithDescription("Query: eventId. Gồm cả quyết định tự động (source = auto) và giả lập (simulation).")
            .Produces<IReadOnlyList<RaceStatusEntryDto>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        // Endpoint /start
        userApi.MapPost("/start", async (StartRequestDto body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new StartRegistrationCommand(body.EventId, body.Bib), ct)))
            .WithSummary("Staff/organizer ghi nhận xuất phát (Start) cho VĐV")
            .WithDescription("Body: { eventId, bib }.")
            .Produces<StartResultDto>(StatusCodes.Status200OK);

        // Endpoint /finish
        userApi.MapPost("/finish", async (FinishRequestDto body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new FinishRegistrationCommand(body.EventId, body.Bib, body.DistanceId), ct)))
            .WithSummary("Staff/organizer ghi nhận finish cho VĐV")
            .WithDescription("Body: { eventId, bib, distanceId }.")
            .Produces<FinishResultDto>(StatusCodes.Status200OK);

        // FE (SEP_UserWeb2) vẽ canvas + PDF phía client từ JSON — không trả file PDF ở đây.
        userApi.MapGet("/registrations/{registrationId:guid}/certificate", async (
            Guid registrationId,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var certData = await mediator.Send(new GetRunnerCertificateQuery(registrationId), ct);
            return certData is null ? Results.Ok(false) : Results.Ok(certData);
        })
            .WithSummary("Dữ liệu chứng nhận hoàn thành (JSON) cho trang chứng nhận FE")
            .WithDescription(
                "Chỉ chủ đăng ký. Finished + kết quả hợp lệ → CertificateDataDto. "
                + "Chưa đủ điều kiện → HTTP 200 body false.")
            .Produces<CertificateDataDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status200OK, contentType: "application/json")
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        // Báo cáo vi phạm: chỉ VĐV đã đăng ký giải gửi; chỉ Manager xem/xử lý (BTC không thấy).
        userApi.MapPost("/{eventId:guid}/reports", async (
            Guid eventId, CreateReportRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreateEventReportCommand(
                eventId, body.Category, body.Title, body.Content, body.EvidenceLinks), ct);
            return Results.Created($"/api/v1/event/{eventId}/reports/mine", result);
        })
        .WithSummary("VĐV gửi báo cáo vi phạm về giải tới Manager")
        .WithDescription("Body { category: safety|fraud|misinformation|organization|other, title (≤200), content (≤2000), "
            + "evidenceLinks? (≤5 URL) }. Cần có lượt đăng ký Confirmed/Finished của giải; tối đa 3 báo cáo chưa xử lý mỗi giải.")
        .Produces<EventReportDto>(StatusCodes.Status201Created);

        userApi.MapGet("/{eventId:guid}/reports/mine", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetMyEventReportsQuery(eventId), ct)))
            .WithSummary("Báo cáo của tôi cho giải + có được gửi thêm không (canReport)")
            .WithDescription("Mỗi Report chuyển thưởng trả paymentEvidenceLinks và disputeEvidenceLinks theo lần chuyển. URL R2 có hiệu lực 300 giây.")
            .WithPrizeEvidence()
            .Produces<MyEventReportsDto>();

        userApi.MapGet("/{eventId:guid}/kit-pickup", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetKitPickupQuery(eventId), ct)))
            .WithSummary("Giờ và địa điểm nhận race kit (BTC, Admin, staff Active của giải)")
            .WithDescription("opensAtUtc/closesAtUtc là khung hiệu lực: BTC đặt, hoặc mặc định 3 giờ trước giờ xuất phát sớm nhất → giờ xuất phát. "
                + "isDefault = BTC chưa đặt. Vật phẩm phát cho từng VĐV (BIB, áo) nằm trong kết quả POST /check-in.");

        userApi.MapPost("/check-in/preview", async (CheckInRequestDto body, IMediator mediator, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await mediator.Send(
                new PreviewCheckInQuery(body.EventId, body.Bib, body.QrPayload, body.IdNumber), ct));
        })
            .WithSummary("Tra cứu BIB, CCCD và thông tin VĐV trước khi staff xác nhận check-in")
            .Produces<CheckInPreviewDto>();

        userApi.MapPost("/check-in", async (CheckInRequestDto body, IMediator mediator, [FromServices] EventDbContext db, CancellationToken ct) =>
            Results.Ok(await RetryTicketWriteAsync(db, () => mediator.Send(
                new CheckInRegistrationCommand(body.EventId, body.Bib, body.QrPayload, body.IdNumber,
                    body.ProxyName, body.ProxyIdNumber, body.OutsideWindowReason, body.CapturedAtUtc, body.ConfirmPresence), ct))))
            .WithSummary("Staff/organizer check-in VĐV bằng BIB, số CCCD hoặc QR payload")
            .WithDescription(
                "Body: { eventId, bib?, idNumber?, qrPayload? } — gửi một trong ba; thứ tự ưu tiên bib → idNumber → qrPayload. "
                + "idNumber = số CCCD/giấy tờ VĐV khai khi đăng ký (bỏ qua khoảng trắng, dấu chấm, gạch nối). "
                + "Nhiều đăng ký Confirmed trùng CCCD → 400, dùng BIB/QR. QR JSON từ vé: { user_id, bib, event_id, distance }. "
                + "Ngoài khung giờ check-in trả 400 code=KIT_OUTSIDE_WINDOW cho mọi vai trò, không có ngoại lệ bằng lý do. "
                + "capturedAtUtc: giữ giờ quét offline hợp lệ trong 24 giờ; quá hạn hoặc giờ quét không hợp lệ bị từ chối. "
                + "Quyền: Admin, chủ giải, hoặc staff Active đã LinkUser.");

        userApi.MapPost("/check-in/{registrationId:guid}/kit", async (
                Guid registrationId, Guid eventId, [FromBody] KitHandoverRequest? handover, IMediator mediator, [FromServices] EventDbContext db, CancellationToken ct) =>
            Results.Ok(await RetryTicketWriteAsync(db, () => mediator.Send(new ConfirmKitCollectedCommand(eventId, registrationId, handover), ct))))
            .WithSummary("Staff xác nhận VĐV đã nhận kit (sau khi check-in)")
            .WithDescription(
                "Query: eventId. VĐV phải đã check-in (POST /check-in). Ghi một lần; gọi lại trả alreadyConfirmed = true. "
                + "Chỉ phát kit trong khung giờ quy định cho mọi vai trò; ngoài giờ trả KIT_OUTSIDE_WINDOW. "
                + "Sau khi xác nhận, VĐV thấy nút «Chưa nhận kit» trên /my-registrations đến khi chuyển Running. "
                + "Quyền giống POST /check-in.");

        userApi.MapPost("/check-in/{registrationId:guid}/kit/photo",
            [RequestSizeLimit(KitPhotoPolicy.MaxBytes + 64 * 1024)] async (
                Guid registrationId, Guid eventId, IFormFile file,
                IMediator mediator, [FromServices] EventDbContext db, [FromServices] IKitPhotoStorage storage,
                [FromServices] ILoggerFactory logs, CancellationToken ct) =>
            {
                if (file.Length is <= 0 or > KitPhotoPolicy.MaxBytes)
                    return Results.BadRequest(new { message = "Ảnh nhận kit phải có dung lượng tối đa 2 MB." });
                using var photo = new MemoryStream((int)file.Length);
                await file.CopyToAsync(photo, ct);
                var upload = new KitPhotoUpload(Guid.NewGuid(), photo.ToArray());
                var command = new ConfirmKitCollectedCommand(eventId, registrationId, Photo: upload);
                var committed = false;
                try
                {
                    var result = await RetryTicketWriteAsync(db, () => mediator.Send(command, ct));
                    committed = !result.AlreadyConfirmed;
                    return Results.Ok(result);
                }
                finally
                {
                    if (!committed && upload.StorageAttempted)
                        await DeleteUnattachedKitPhotoAsync(upload.Key, registrationId, db, storage, logs);
                }
            })
            .DisableAntiforgery()
            .WithSummary("Xác nhận phát kit cùng ảnh chụp");

        userApi.MapGet("/kit-support", async (Guid eventId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            return Results.Ok(await mediator.Send(new ListKitSupportQuery(eventId), ct));
        }).WithSummary("Yêu cầu hỗ trợ kit trong giải");

        userApi.MapPost("/kit-support/{registrationId:guid}/resolve",
            [RequestSizeLimit(KitPhotoPolicy.MaxBytes + 64 * 1024)] async (
                Guid registrationId, Guid eventId, [FromForm] string outcome, [FromForm] string? note,
                IFormFile? file, IMediator mediator, [FromServices] EventDbContext db,
                [FromServices] IKitPhotoStorage storage, [FromServices] ILoggerFactory logs, CancellationToken ct) =>
            {
                KitPhotoUpload? upload = null;
                if (file is not null)
                {
                    if (file.Length is <= 0 or > KitPhotoPolicy.MaxBytes)
                        return Results.BadRequest(new { message = "Ảnh phải có dung lượng tối đa 2 MB." });
                    using var stream = new MemoryStream((int)file.Length);
                    await file.CopyToAsync(stream, ct);
                    upload = new KitPhotoUpload(Guid.NewGuid(), stream.ToArray());
                }
                try
                {
                    return Results.Ok(await RetryTicketWriteAsync(db, () => mediator.Send(
                        new ResolveKitSupportCommand(eventId, registrationId, outcome, note, upload), ct)));
                }
                finally
                {
                    if (upload?.StorageAttempted == true)
                        await DeleteUnattachedKitPhotoAsync(upload.Key, registrationId, db, storage, logs);
                }
            }).DisableAntiforgery().WithSummary("Hoàn tất xử lý hỗ trợ kit tại quầy");

        userApi.MapGet("/registrations/{registrationId:guid}/kit-support/photo", async (
            Guid registrationId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            var photo = await mediator.Send(new GetKitPhotoQuery(registrationId, Resolution: true), ct);
            return photo is null ? Results.NotFound() : Results.File(photo.Bytes, photo.ContentType);
        }).WithSummary("Ảnh xác nhận trao bổ sung kit");

        userApi.MapGet("/registrations/{registrationId:guid}/kit/photo", async (
            Guid registrationId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            var photo = await mediator.Send(new GetKitPhotoQuery(registrationId), ct);
            return photo is null ? Results.NotFound() : Results.File(photo.Bytes, photo.ContentType);
        }).WithSummary("Ảnh xác nhận nhận kit của VĐV hoặc staff được phân công");

        userApi.MapGet("/registrations/{registrationId:guid}/identity-photo", async (
            Guid registrationId, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            var photo = await mediator.Send(new GetRegistrationIdentityPhotoQuery(registrationId), ct);
            return photo is null ? Results.NotFound() : Results.File(photo, "image/jpeg");
        })
            .RequireRateLimiting("identity-photo-view")
            .WithSummary("Ảnh giấy tờ của VĐV để đối chiếu khi check-in")
            .WithDescription("Staff đã điểm danh, chủ giải hoặc Admin; vé đã xác nhận và trong giờ check-in của cự ly trên vé. "
                + "Trả thẳng ảnh JPEG, không có URL. Mỗi lần mở được ghi nhật ký. Tối đa 30 lượt mỗi phút cho mỗi tài khoản.");

        userApi.MapPut("/registrations/{registrationId:guid}/prize/bank-account", async (
                Guid registrationId, SubmitPrizeBankAccountRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SubmitPrizeBankAccountCommand(
                registrationId, body.BankName, body.AccountNumber, body.AccountHolder), ct)))
            .WithPrizeEvidence()
            .WithSummary("VĐV trúng giải nhập / sửa số tài khoản nhận tiền thưởng")
            .WithDescription("Body: { bankName, accountNumber, accountHolder }. Chỉ chủ đăng ký, khi status notified hoặc not_received.")
            .Produces<RegistrationPrizeDto>();

        userApi.MapPost("/registrations/{registrationId:guid}/prize/received", async (
                Guid registrationId, ConfirmPrizeEvidenceRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ConfirmPrizeReceivedCommand(registrationId, body.EvidenceLinks), ct)))
            .Accepts<ConfirmPrizeEvidenceRequest>("application/json")
            .WithPrizeEvidence()
            .WithDescription("Body evidenceLinks gồm 1–5 fileUrl prize-receipt.")
            .WithSummary("VĐV xác nhận đã nhận tiền thưởng (paid → received)")
            .Produces<RegistrationPrizeDto>();

        userApi.MapPost("/registrations/{registrationId:guid}/prize/not-received", async (
                Guid registrationId, ReportPrizeNotReceivedRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReportPrizeNotReceivedCommand(
                registrationId, body?.Note, body?.EvidenceLinks), ct)))
            .WithPrizeEvidence()
            .WithSummary("VĐV báo chưa nhận được tiền thưởng (paid → not_received)")
            .WithDescription(
                "Body: { note? (≤ 500), evidenceLinks? (≤ 5 fileUrl prize-dispute hoặc link kết quả) }. Tạo báo cáo gửi Manager và khiếu nại gửi BTC "
                + "(tiêu đề «Người chạy chưa nhận thưởng»).")
            .Produces<RegistrationPrizeDto>();

        userApi.MapPost("/registrations/{registrationId:guid}/activate-ticket", async (
                Guid registrationId, IMediator mediator, [FromServices] EventDbContext db, HttpContext context, CancellationToken ct) =>
            {
                context.Response.Headers.CacheControl = "no-store";
                return Results.Ok(await RetryTicketWriteAsync(db, () => mediator.Send(new ActivateTicketCommand(registrationId), ct)));
            })
            .WithSummary("VĐV bấm «Tôi muốn check-in» để sinh QR")
            .WithDescription(
                "Chỉ tài khoản chính chủ (vé nhóm: người đã nhận vé; trưởng nhóm không lấy được QR vé đăng ký hộ). Vé phải confirmed, có BIB, không bị tạm khóa, giải chưa hủy. "
                + "Ghi một lần, không hoàn tác; gọi lại trả cùng vé. Trước khi bấm, qrPayload = null và quét QR trả code=TICKET_NOT_ACTIVATED.")
            .Produces<RegistrationDto>();

        userApi.MapPost("/registrations/{registrationId:guid}/kit-not-received", async (
                Guid registrationId, ReportKitNotReceivedRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ReportKitNotReceivedCommand(registrationId, body?.Note), ct)))
            .WithSummary("VĐV báo chưa nhận được kit")
            .WithDescription(
                "Body: { note? } (≤ 500 ký tự). Chỉ chủ đăng ký, một lần, sau khi staff xác nhận phát kit và trước khi chuyển Running. "
                + "Không đổi trạng thái; Race-staff nhận thông báo KitNotReceived (trang Thông báo).");

        // Path riêng (không dùng GET /check-in) — tránh 405 khi container chưa rebuild
        // hoặc proxy chỉ cho phép POST trên /check-in.
        userApi.MapGet("/check-ins", async (Guid eventId, Guid? groupId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListEventCheckInsQuery(eventId, groupId), ct)))
            .WithSummary("Danh sách VĐV confirmed + trạng thái / thời điểm check-in")
            .WithDescription("Query: eventId, groupId? (xem mọi thành viên trong nhóm, kể cả chưa đủ điều kiện check-in). Quyền giống POST /check-in; chỉ xem nhóm thuộc giải được phân công.");

        userApi.MapGet("/notifications/me", async (
            int? page,
            int? pageSize,
            int? limit,
            bool? onlyUnread,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(
                new GetMyNotificationsQuery(page ?? 1, pageSize ?? limit ?? 20, onlyUnread ?? false), ct)))
            .WithSummary("Hộp thư thông báo cá nhân (phân trang + lọc chưa đọc + tổng số chưa đọc)");

        userApi.MapPost("/notifications/{notificationId:guid}/read", async (
            Guid notificationId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(new { marked = await mediator.Send(new MarkNotificationReadCommand(notificationId), ct) }))
            .WithSummary("Đánh dấu 1 thông báo đã đọc");

        userApi.MapPost("/notifications/read-all", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(new { markedCount = await mediator.Send(new MarkAllNotificationsReadCommand(), ct) }))
            .WithSummary("Đánh dấu tất cả thông báo đã đọc");

        userApi.MapPost("/{eventId:guid}/registrations", async (
            Guid eventId, CreateRegistrationRequest body, IMediator mediator, [FromServices] EventDbContext db, CancellationToken ct) =>
        {
            var result = await CreateWithTicketGuardAsync(db, eventId, () => mediator.Send(body.ToCommand(eventId), ct), ct);
            return Results.Created($"/api/v1/event/registrations/{result.Id}", result);
        })
        .WithSummary("VĐV tạo đăng ký → pending_payment")
        .WithDescription(
            "Giải phải registration-open. Tiếp: POST /api/v1/payment/checkout. "
            + "PayOS PAID → auto confirmed+BIB nếu không bệnh lý đặc biệt; có bệnh lý → pending_approval chờ BTC duyệt.");

        // ── Đăng ký nhóm (đăng ký hộ nhiều người, 1 lần thanh toán) ──
        userApi.MapPost("/{eventId:guid}/registration-groups/check-member", async (
            Guid eventId, CheckGroupMemberRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CheckGroupMemberQuery(eventId, body.IdNumber, body.IsSelf), ct)))
            .WithSummary("Kiểm tra CCCD của 1 người trong nhóm trước khi sang người tiếp theo")
            .WithDescription("Body { idNumber, isSelf }. Trả { ok, message }. Không trả thông tin đơn của người khác.")
            .Produces<GroupMemberCheckDto>();

        userApi.MapPost("/{eventId:guid}/registration-groups/lookup-member", async (
            Guid eventId, LookupGroupMemberRequest body, HttpResponse response, IMediator mediator, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "private, no-store";
            return Results.Ok(await mediator.Send(new LookupGroupMemberQuery(eventId, body.Email), ct));
        })
            .RequireRateLimiting("member-lookup")
            .WithSummary("Tra tài khoản của người được đăng ký hộ theo email để tự điền form")
            .WithDescription("Body { email }. status: found | no_account | already_registered | self | unavailable. "
                + "Khi found: fullName, gender hiện đủ; dateOfBirth, phone, idNumber đã che; missingFields là các ô trưởng nhóm phải nhập. "
                + "Chỉ dùng được khi hồ sơ của trưởng nhóm đã đủ. Tối đa 20 lượt mỗi phút cho mỗi tài khoản.")
            .Produces<GroupMemberLookupDto>();

        userApi.MapPost("/{eventId:guid}/registration-groups", async (
            Guid eventId, CreateRegistrationGroupRequest body, IMediator mediator, [FromServices] EventDbContext db, CancellationToken ct) =>
        {
            var result = await CreateWithTicketGuardAsync(db, eventId, () => mediator.Send(
                new CreateRegistrationGroupCommand(eventId, body.Members ?? [], body.LiabilityAccepted), ct), ct);
            return Results.Created($"/api/v1/event/registration-groups/{result.Id}", result);
        })
        .WithSummary("Đăng ký nhóm → N đơn pending_payment, giữ chỗ cả nhóm")
        .WithDescription(
            "Body { members: [{ distanceId, isSelf, fullName, email, phone, dateOfBirth, gender, idNumber, heightCm, weightKg, "
            + "bloodType, emergencyName, emergencyPhone, shirtType, shirtSize, shirtColor, bibName, medicalCodes, healthCertFileName, healthCertUrl }], "
            + "liabilityAccepted }. 2–10 người; người được đăng ký hộ không cần tài khoản, bắt buộc CCCD; mỗi CCCD 1 cự ly / giải. "
            + "Người đã có tài khoản: để trống fullName, phone, dateOfBirth, gender, idNumber, server lấy từ hồ sơ. "
            + "Thiếu chỗ ở 1 cự ly → không tạo đơn nào. Tiếp: POST /api/v1/payment/checkout/group.")
        .Produces<RegistrationGroupDto>(StatusCodes.Status201Created);

        userApi.MapGet("/registration-groups/{groupId:guid}", async (Guid groupId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetRegistrationGroupQuery(groupId), ct)))
            .WithSummary("Chi tiết nhóm đăng ký (chủ nhóm) — danh sách vé, BIB, QR từng người")
            .Produces<RegistrationGroupDto>();

        userApi.MapPost("/registration-groups/{groupId:guid}/cancel", async (Guid groupId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CancelRegistrationGroupCommand(groupId), ct)))
            .WithSummary("Chủ nhóm hủy nhóm chưa thanh toán (nhả chỗ cả nhóm)")
            .Produces<RegistrationGroupDto>();

        publicApi.MapPost("/ticket-claims/context", async (TicketToken body, [FromServices] TicketClaims claims, CancellationToken ct) =>
            Results.Ok(await claims.ContextAsync(body.Token ?? "", ct)));
        publicApi.MapPost("/ticket-claims/register", async (TicketSignup body, [FromServices] TicketClaims claims, CancellationToken ct) =>
        {
            await claims.RegisterAsync(body.Token ?? "", body.Username ?? "", body.Password ?? "", ct,
                body.FullName, body.Phone);
            return Results.NoContent();
        });
        userApi.MapPost("/ticket-claims/accept", async (TicketToken body, [FromServices] TicketClaims claims, CancellationToken ct) =>
            Results.Ok(new { registrationId = await claims.AcceptAsync(body.Token ?? "", ct) }));
        userApi.MapGet("/registration-groups/mine", async ([FromServices] TicketClaims claims, CancellationToken ct) =>
            Results.Ok(await claims.MyGroupsAsync(ct)));
        userApi.MapPost("/registration-groups/{groupId:guid}/members/{registrationId:guid}/resend", async (
            Guid groupId, Guid registrationId, [FromServices] TicketClaims claims, CancellationToken ct) =>
        {
            await claims.ResendAsync(groupId, registrationId, ct);
            return Results.NoContent();
        });
        organizerApi.MapPatch("/registrations/{registrationId:guid}/recipient-email", async (
            Guid registrationId, TicketCorrection body, [FromServices] TicketClaims claims, CancellationToken ct) =>
        {
            await claims.CorrectAsync(registrationId, body.Email ?? "", body.Reason ?? "", body.Reissue, ct);
            return Results.NoContent();
        });
        organizerApi.MapGet("/{eventId:guid}/distances/{distanceId:guid}/ticket-claim-cutover", async (
            Guid eventId, Guid distanceId, [FromServices] TicketClaims claims, CancellationToken ct) =>
            Results.Ok(await claims.ReviewCutoverAsync(eventId, distanceId, false, ct)));
        organizerApi.MapPost("/{eventId:guid}/distances/{distanceId:guid}/ticket-claim-cutover", async (
            Guid eventId, Guid distanceId, [FromBody] IReadOnlyList<LegacyTicketEmail>? corrections,
            [FromServices] TicketClaims claims, CancellationToken ct) =>
            Results.Ok(await claims.ReviewCutoverAsync(eventId, distanceId, true, ct, corrections)));
        organizerApi.MapPost("/registrations/{registrationId:guid}/suspend-ticket", async (
            Guid registrationId, TicketCorrection body, [FromServices] TicketClaims claims, CancellationToken ct) =>
        {
            await claims.SuspendAsync(registrationId, body.Reason ?? "", ct);
            return Results.NoContent();
        });

        // ── Endpoint Khiếu Nại cho VĐV ──
        userApi.MapPost("/complaints", async (
            CreateComplaintRequest body,
            IMediator mediator,
            CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreateComplaintCommand(body.EventId, body.DistanceId, body.Title, body.Content, body.EvidenceLinks, body.Category), ct);
            return Results.Created($"/api/v1/event/complaints/detail?complaintId={result.Id}", result);
        })
        .WithSummary("VĐV gửi thông tin khiếu nại tới BTC")
        .WithDescription("Body: { eventId, distanceId, category?, title, content, evidenceLinks (1–5 URL HTTP/HTTPS) }. "
            + "category: result-time | ranking | missing-checkpoint | disqualification | certificate | registration-info | checkin-kit | organization | other (mặc định other).")
        .Produces<EventComplaintDto>(StatusCodes.Status201Created);

        userApi.MapPost("/{eventId:guid}/timing-reports", async (
            Guid eventId, StaffTimingReportRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new CreateStaffTimingReportCommand(
                eventId, body.DistanceId, body.BibNumber, body.Title, body.Content, body.EvidenceLinks), ct);
            return Results.Created($"/api/v1/event/complaints/detail?complaintId={result.Id}", result);
        })
        .WithSummary("Race-staff báo lỗi thời gian / kết quả cho BTC (dùng chung luồng khiếu nại)")
        .WithDescription("Body { distanceId, bibNumber?, title, content, evidenceLinks? (0–5 URL) }. Chỉ Race-staff Active của giải. "
            + "BTC xem và phản hồi ở trang khiếu nại (source = race-staff). Staff xem lại qua GET /complaints/mine?eventId=.")
        .Produces<EventComplaintDto>(StatusCodes.Status201Created);

        userApi.MapGet("/complaints/mine", async (
            [FromQuery] Guid? eventId,
            [FromQuery] string? status,
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            IMediator mediator,
            CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetMyComplaintsQuery(eventId, status, page ?? 1, pageSize ?? 10), ct)))
        .WithSummary("VĐV xem danh sách khiếu nại của chính mình")
        .WithDescription("Trả về danh sách khiếu nại có phân trang và lọc theo trạng thái (Pending/Accepted/Rejected).");

        userApi.MapGet("/complaints/detail", async (
            [FromQuery] Guid complaintId, IMediator mediator, CancellationToken ct) =>
        {
            var detail = await mediator.Send(new GetComplaintDetailQuery(complaintId), ct);
            return detail is null
                ? (IResult)Results.NotFound(new { error = "Không tìm thấy khiếu nại hoặc bạn không có quyền xem." })
                : Results.Ok(new ComplaintDetailDto(detail));
        })
        .WithSummary("Chi tiết khiếu nại và phản hồi của ban tổ chức")
        .WithPrizeEvidence()
        .WithDescription("Người gửi, chủ giải hoặc Admin. evidenceLinks giữ URL thông thường. "
            + "paymentEvidenceLinks và disputeEvidenceLinks trả ảnh đúng lần chuyển của khiếu nại. "
            + "URL R2 ký 300 giây; khi hết hạn gọi lại GET này. Ảnh legacy cần JWT và ticket.")
        .Produces<ComplaintDetailDto>()
        .Produces(StatusCodes.Status404NotFound)
        .Produces(StatusCodes.Status401Unauthorized);

        // Manager: duyệt/từ chối giải + catalog gói (promo / duration / capacity). Admin giữ IAM + hệ thống.
        var managerApi = app.MapGroup("/api/v1/event/manager")
            .WithTags(ApiTags.EventManager)
            .RequireAuthorization(AuthPolicies.ManagerOnly)
            .RequireRateLimiting("admin");

        managerApi.MapGet("/pending", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListPendingEventsQuery(), ct)))
            .WithSummary("Danh sách giải chờ duyệt (Manager)");

        managerApi.MapGet("/{eventId:guid}", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetRaceEventByIdQuery(eventId), ct)))
            .WithSummary("Chi tiết giải kể cả chưa public (Manager)");

        managerApi.MapGet("/{eventId:guid}/staff", async (Guid eventId, string? role, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListManagerEventStaffQuery(eventId, role), ct)))
            .WithSummary("Danh sách nhân sự của giải (Manager xem khi xét duyệt)");

        managerApi.MapPost("/{eventId:guid}/approve", async (
            Guid eventId, ApproveEventRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ApproveRaceEventCommand(eventId, body?.OpenRegistration ?? false), ct)))
            .WithSummary("Duyệt giải (Manager; mặc định KHÔNG mở ĐK)")
            .WithDescription(
                "Chỉ chuyển PendingApproval → Approved. Muốn mở ĐK ngay: body { \"openRegistration\": true }. "
                + "Không thì organizer gọi POST .../open-registration sau.");

        // Manager: đình chỉ giải. Gỡ đình chỉ CHỈ qua Approve một đơn kháng cáo của BTC (trang Chi tiết).
        managerApi.MapGet("/events", async (string? status, string? search, int? page, int? pageSize,
            IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListManagerEventsQuery(status, search, page ?? 1, pageSize ?? 20), ct)))
            .WithSummary("Danh sách giải cho Manager (mọi trạng thái trừ nháp)")
            .WithDescription("status: approved | registration-open | closed | suspended | … (bỏ trống / all = tất cả trừ draft). "
                + "search: tên giải, địa điểm, tên/email BTC. canSuspend = được phép đình chỉ; "
                + "appealCount > 0 = có kháng cáo (hiện nút Chi tiết), hasPendingAppeal = đang chờ quyết định.");

        managerApi.MapPost("/{eventId:guid}/suspend", async (
            Guid eventId, SuspendEventRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new SuspendRaceEventCommand(eventId, body.Reason), ct)))
            .WithSummary("Đình chỉ giải (Manager; cần reason)")
            .WithDescription(
                "Approved / RegistrationOpen / Closed → Suspended. Giải bị ẩn khỏi danh sách công khai và không nhận đăng ký mới. "
                + "Không xoá đăng ký, thanh toán, kết quả. Lưu lần đình chỉ để BTC kháng cáo; audit RaceEventSuspended.");

        managerApi.MapGet("/{eventId:guid}/suspension", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetManagerSuspensionDetailQuery(eventId), ct)))
            .WithSummary("Chi tiết đình chỉ + các đơn kháng cáo của giải (Manager)")
            .Produces<ManagerSuspensionDetailDto>();

        managerApi.MapPost("/suspension-appeals/{appealId:guid}/approve", async (
            Guid appealId, DecideAppealRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new DecideSuspensionAppealCommand(appealId, true, body?.Note), ct)))
            .WithSummary("Chấp nhận kháng cáo → gỡ đình chỉ (Manager)")
            .WithDescription("Khôi phục trạng thái trước khi đình chỉ. Lỗi nếu gói tổ chức đã hết hạn. Audit RaceEventSuspensionLifted.")
            .Produces<ManagerSuspensionDetailDto>();

        managerApi.MapPost("/suspension-appeals/{appealId:guid}/decline", async (
            Guid appealId, DecideAppealRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new DecideSuspensionAppealCommand(appealId, false, body.Note), ct)))
            .WithSummary("Từ chối kháng cáo (Manager; cần note)")
            .WithDescription("Giải vẫn bị đình chỉ; BTC có thể gửi đơn mới. Audit RaceEventAppealDeclined.")
            .Produces<ManagerSuspensionDetailDto>();

        managerApi.MapGet("/reports", async (string? status, Guid? eventId, string? search, int? page, int? pageSize,
            IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListManagerEventReportsQuery(status, eventId, search, page ?? 1, pageSize ?? 20), ct)))
            .WithSummary("Báo cáo vi phạm của VĐV (Manager)")
            .WithDescription("status: open | resolved | dismissed | all. openCount = số báo cáo chưa xử lý (theo eventId/search). Với báo cáo thưởng, paymentEvidenceLinks và disputeEvidenceLinks thuộc lần chuyển đã báo. URL R2 có hiệu lực 300 giây.")
            .WithPrizeEvidence()
            .Produces<ManagerEventReportPageDto>();

        managerApi.MapPost("/reports/{reportId:guid}/handle", async (
            Guid reportId, HandleReportRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new HandleEventReportCommand(reportId, body.Decision, body.Note), ct)))
            .WithSummary("Manager đóng báo cáo (resolved / dismissed + note)")
            .Produces<EventReportDto>();

        managerApi.MapPost("/{eventId:guid}/reject", async (
            Guid eventId, RejectRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RejectRaceEventCommand(eventId, body.Reason), ct)))
            .WithSummary("Từ chối giải (Manager; cần reason)");

        var promoApi = app.MapGroup("/api/v1/event/manager/promos")
            .WithTags(ApiTags.EventManager)
            .RequireAuthorization(AuthPolicies.ManagerOnly)
            .RequireRateLimiting("admin");

        promoApi.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListPromoCodesQuery(), ct)))
            .WithSummary("Danh sách tất cả promo codes (Manager)");

        promoApi.MapPost("/", async (CreatePromoCodeRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new CreatePromoCodeCommand(body.Code, body.PercentOff, body.ExpiresAtUtc, body.MaxRedemptions), ct);
            return Results.Created($"/api/v1/event/manager/promos/{result.Id}", result);
        })
        .WithSummary("Tạo promo code mới (Manager)")
        .Produces<PromoCodeDto>(StatusCodes.Status201Created);

        promoApi.MapPatch("/{promoId:guid}", async (Guid promoId, UpdatePromoCodeRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(new UpdatePromoCodeCommand(
                promoId,
                body.Active,
                body.ExpiresAtUtc,
                body.ClearExpiry ?? false,
                body.MaxRedemptions,
                body.ClearMaxRedemptions ?? false), ct);
            return Results.Ok(result);
        })
        .WithSummary("Cập nhật promo code (Manager)");

        var durationApi = app.MapGroup("/api/v1/event/manager/package-durations")
            .WithTags(ApiTags.EventManager)
            .RequireAuthorization(AuthPolicies.ManagerOnly)
            .RequireRateLimiting("admin");

        durationApi.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListPackageDurationsQuery(), ct)))
            .WithSummary("Danh sách thời hạn gói (Manager)");

        durationApi.MapPost("/", async (CreatePackageDurationRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new CreatePackageDurationCommand(
                    body.Name,
                    body.Months,
                    body.Price,
                    body.SortOrder,
                    body.EffectiveFromUtc,
                    body.EffectiveToUtc), ct);
            return Results.Created($"/api/v1/event/manager/package-durations/{result.Id}", result);
        })
        .WithSummary("Tạo thời hạn gói (Manager)")
        .Produces<PackageDurationOptionDto>(StatusCodes.Status201Created);

        durationApi.MapPatch("/{id:guid}", async (Guid id, UpdatePackageDurationRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new UpdatePackageDurationCommand(
                id,
                body.Name,
                body.Price,
                body.SortOrder,
                body.Active,
                body.EffectiveFromUtc,
                body.ClearEffectiveFrom ?? false,
                body.EffectiveToUtc,
                body.ClearEffectiveTo ?? false), ct)))
            .WithSummary("Cập nhật thời hạn gói (Manager)");

        durationApi.MapDelete("/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeletePackageDurationCommand(id), ct);
            return Results.NoContent();
        })
        .WithSummary("Xóa thời hạn gói chưa có đơn đăng ký (Manager)")
        .Produces(StatusCodes.Status204NoContent);

        var capacityApi = app.MapGroup("/api/v1/event/manager/package-capacities")
            .WithTags(ApiTags.EventManager)
            .RequireAuthorization(AuthPolicies.ManagerOnly)
            .RequireRateLimiting("admin");

        capacityApi.MapGet("/", async (IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListPackageCapacitiesQuery(), ct)))
            .WithSummary("Danh sách quy mô VĐV gói (Manager)");

        capacityApi.MapPost("/", async (CreatePackageCapacityRequest body, IMediator mediator, CancellationToken ct) =>
        {
            var result = await mediator.Send(
                new CreatePackageCapacityCommand(
                    body.Name,
                    body.MaxParticipants,
                    body.AddOnFee,
                    body.SortOrder,
                    body.EffectiveFromUtc,
                    body.EffectiveToUtc), ct);
            return Results.Created($"/api/v1/event/manager/package-capacities/{result.Id}", result);
        })
        .WithSummary("Tạo quy mô VĐV gói (Manager)")
        .Produces<PackageCapacityOptionDto>(StatusCodes.Status201Created);

        capacityApi.MapPatch("/{id:guid}", async (Guid id, UpdatePackageCapacityRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new UpdatePackageCapacityCommand(
                id,
                body.Name,
                body.AddOnFee,
                body.SortOrder,
                body.Active,
                body.EffectiveFromUtc,
                body.ClearEffectiveFrom ?? false,
                body.EffectiveToUtc,
                body.ClearEffectiveTo ?? false), ct)))
            .WithSummary("Cập nhật quy mô VĐV gói (Manager)");

        capacityApi.MapDelete("/{id:guid}", async (Guid id, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new DeletePackageCapacityCommand(id), ct);
            return Results.NoContent();
        })
        .WithSummary("Xóa quy mô VĐV gói chưa có đơn đăng ký (Manager)")
        .Produces(StatusCodes.Status204NoContent);

        return app;
    }

    private sealed record TicketToken(string? Token);
    private sealed record TicketSignup(string? Token, string? Username, string? Password, string? FullName, string? Phone);
    private sealed record TicketCorrection(string? Email, string? Reason, bool Reissue = false);

    private static async Task DeleteUnattachedKitPhotoAsync(Guid key, Guid registrationId,
        EventDbContext db, IKitPhotoStorage storage, ILoggerFactory logs)
    {
        try
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            if (!await db.Registrations.AsNoTracking()
                    .AnyAsync(row => row.Id == registrationId && (row.KitPhotoKey == key || row.KitSupportPhotoKey == key), cleanup.Token))
                await storage.DeleteAsync(key, cleanup.Token);
        }
        catch (Exception ex)
        {
            logs.CreateLogger(nameof(EventModule)).LogWarning(ex, "Could not clean up kit photo {PhotoKey}", key);
        }
    }

    private static async Task<T> RetryTicketWriteAsync<T>(EventDbContext db, Func<Task<T>> action)
    {
        try { return await action(); }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return await action();
        }
    }

    private static async Task<T> CreateWithTicketGuardAsync<T>(EventDbContext db,
        Guid eventId, Func<Task<T>> create, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
            return await create();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({eventId.ToString("N")}, 0))", ct);
        try
        {
            var result = await create();
            await transaction.CommitAsync(ct);
            return result;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new RaceDay.Shared.Domain.Exceptions.DomainException("Email, tài khoản hoặc giấy tờ đã có suất trên giải.");
        }
    }

    private const long MaxGeneralUploadBytes = 25L * 1024 * 1024;

    private static readonly Dictionary<string, string> AllowedImageMimeByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".avif"] = "image/avif",
        [".heic"] = "image/heic",
        [".heif"] = "image/heif"
    };

    private static readonly Dictionary<string, string> AllowedDocumentMimeByExtension = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
    };

    private static async Task<(string? Error, string SafeFileName, string CanonicalContentType)> ValidateSafeUploadAsync(
        IFormFile file,
        bool imageOnly,
        CancellationToken ct)
    {
        if (file is null || file.Length <= 0)
        {
            return ("File trống.", string.Empty, string.Empty);
        }

        if (file.Length > MaxGeneralUploadBytes)
        {
            return ("Dung lượng file vượt quá giới hạn 25 MB.", string.Empty, string.Empty);
        }

        var rawName = Path.GetFileName(file.FileName ?? string.Empty);
        var ext = Path.GetExtension(rawName)?.ToLowerInvariant() ?? string.Empty;
        string? canonicalMime = null;
        if (!AllowedImageMimeByExtension.TryGetValue(ext, out canonicalMime)
            && (imageOnly || !AllowedDocumentMimeByExtension.TryGetValue(ext, out canonicalMime)))
        {
            var allowedDesc = imageOnly
                ? "JPG, PNG, WEBP, GIF, AVIF, HEIC"
                : "JPG, PNG, WEBP, HEIC, PDF, DOC, DOCX";
            return ($"Định dạng file không được phép. Chỉ chấp nhận: {allowedDesc}.", string.Empty, string.Empty);
        }

        var header = new byte[512];
        int readTotal = 0;
        await using (var probe = file.OpenReadStream())
        {
            while (readTotal < header.Length)
            {
                var n = await probe.ReadAsync(header.AsMemory(readTotal, header.Length - readTotal), ct);
                if (n == 0)
                {
                    break;
                }

                readTotal += n;
            }
        }

        if (readTotal < 4)
        {
            return ("Nội dung file không hợp lệ hoặc bị hỏng.", string.Empty, string.Empty);
        }

        if (!MatchesSafeFileSignature(ext, header.AsSpan(0, readTotal)))
        {
            return ("Nội dung file không khớp định dạng khai báo hoặc chứa mã không an toàn.", string.Empty, string.Empty);
        }

        var stem = Path.GetFileNameWithoutExtension(rawName);
        var safeStem = string.IsNullOrWhiteSpace(stem) ? "upload" : stem.Trim();
        return (null, $"{safeStem}{ext}", canonicalMime!);
    }

    private static bool MatchesSafeFileSignature(string ext, ReadOnlySpan<byte> header)
    {
        // Reject disguised executables and active web payloads (HTML/SVG/JS/PHP) regardless of extension.
        if ((header.Length >= 2 && header[0] == 0x4D && header[1] == 0x5A) // PE MZ
            || (header.Length >= 4 && header[0] == 0x7F && header[1] == (byte)'E' && header[2] == (byte)'L' && header[3] == (byte)'F')
            || (header.Length >= 2 && header[0] == (byte)'#' && header[1] == (byte)'!'))
        {
            return false;
        }

        var asciiPrefix = System.Text.Encoding.ASCII.GetString(header[..Math.Min(header.Length, 256)])
            .TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (asciiPrefix.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.StartsWith("<script", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.StartsWith("<svg", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.StartsWith("<?php", StringComparison.OrdinalIgnoreCase)
            || asciiPrefix.StartsWith("<iframe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return ext switch
        {
            ".jpg" or ".jpeg" => header.Length >= 3
                && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => header.Length >= 8
                && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            ".gif" => header.Length >= 6
                && (header[..6].SequenceEqual("GIF87a"u8) || header[..6].SequenceEqual("GIF89a"u8)),
            ".webp" => header.Length >= 12
                && header[..4].SequenceEqual("RIFF"u8) && header.Slice(8, 4).SequenceEqual("WEBP"u8),
            ".avif" or ".heic" or ".heif" => header.Length >= 12
                && header.Slice(4, 4).SequenceEqual("ftyp"u8),
            ".pdf" => header[..Math.Min(header.Length, 64)].IndexOf("%PDF-"u8) >= 0,
            ".docx" => header.Length >= 4
                && header[0] == 0x50 && header[1] == 0x4B,
            ".doc" => header.Length >= 8
                && header[..8].SequenceEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }),
            _ => false
        };
    }

    /// <summary>Maps upload purpose → storage folder prefix (same bucket, different keys).</summary>
    private static string? ResolveOrganizerUploadFolder(string? purpose) =>
        (purpose ?? "document").Trim().ToLowerInvariant() switch
        {
            "" or "document" or "doc" or "docs" => "event-docs",
            "banner" or "image" or "cover" => "event-banners",
            "shirt" or "bib" => "event-apparel",
            _ => null
        };

    private static async Task<IReadOnlyList<LeaderboardItemDto>> LoadAllLeaderboardItemsAsync(
        Guid eventId,
        Guid distanceId,
        IMediator mediator,
        CancellationToken cancellationToken)
    {
        const int pageSize = 100;
        var items = new List<LeaderboardItemDto>();
        var page = 1;

        while (true)
        {
            var result = await mediator.Send(
                new GetDistanceLeaderboardQuery(eventId, distanceId, null, page, pageSize),
                cancellationToken);
            items.AddRange(result.Items);
            if (page >= result.TotalPages || result.Items.Count == 0)
            {
                return items;
            }

            page++;
        }
    }

    private sealed record RejectRequest(string Reason);
    private sealed record SuspendEventRequest(string Reason);
    private sealed record DecideAppealRequest(string? Note);
    /// <summary>
    /// Nhân sự thuộc Organizer (/staff…) và phân công theo giải (/{eventId}/staff…).
    /// Xung đột dữ liệu (email vừa được Organizer khác thêm, phân công trùng) trả 409.
    /// </summary>
    private static void MapOrganizerStaff(RouteGroupBuilder organizerApi)
    {
        var staffApi = organizerApi.MapGroup("")
            .AddEndpointFilter(async (context, next) =>
            {
                try
                {
                    return await next(context);
                }
                catch (StaffConflictException ex)
                {
                    return Results.Json(new { error = ex.Message, code = ex.Code }, statusCode: StatusCodes.Status409Conflict);
                }
            });

        staffApi.MapGet("/staff", async (string? role, string? status, string? q, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListOrganizerStaffQuery(role, status, q), ct)))
            .WithSummary("Danh sách nhân sự của Organizer")
            .WithDescription("role = race-staff|photographer; status = invited|active|locked|removed (mặc định: mọi hồ sơ chưa xoá); "
                + "q tìm theo tên hoặc email trong hồ sơ của mình.");

        staffApi.MapGet("/staff/lookup", async (string? email, Guid? eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new LookupOrganizerStaffQuery(email, eventId), ct)))
            .RequireRateLimiting("staff-lookup")
            .WithSummary("Tìm nhân sự theo email")
            .WithDescription("status = found (hồ sơ của mình, kèm alreadyInEvent, conflicts khi có eventId) | removed (hồ sơ của mình đã xoá) | "
                + "released (Organizer khác đã xoá, thêm lại được, chỉ trả role) | not_found | taken (đang thuộc Organizer khác). "
                + "Giới hạn 30 lần/phút mỗi Organizer.");

        staffApi.MapGet("/staff/{staffId:guid}", async (Guid staffId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetOrganizerStaffQuery(staffId), ct)))
            .WithSummary("Chi tiết nhân sự: hồ sơ, tài khoản, phân công sắp tới và đã qua");

        staffApi.MapPost("/staff", async (CreateOrganizerStaffRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new CreateOrganizerStaffCommand(body with
            {
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim(),
                Password = string.IsNullOrWhiteSpace(body.Password) ? null : body.Password
            }), ct)))
            .WithSummary("Tạo nhân sự (email mới: tạo tài khoản và gửi về email; email đã giải phóng: dùng lại tài khoản cũ)")
            .Produces(StatusCodes.Status409Conflict);

        staffApi.MapPost("/staff/{staffId:guid}/update", async (
            Guid staffId, UpdateOrganizerStaffRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new UpdateOrganizerStaffCommand(staffId, body with
            {
                Phone = string.IsNullOrWhiteSpace(body.Phone) ? null : body.Phone.Trim()
            }), ct)))
            .WithSummary("Sửa tên, SĐT (email chỉ sửa được với hồ sơ cũ chưa có email thật)")
            .Produces(StatusCodes.Status409Conflict);

        staffApi.MapPost("/staff/{staffId:guid}/provision", async (
            Guid staffId, ProvisionOrganizerStaffRequest? body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ProvisionOrganizerStaffAccountCommand(staffId, body), ct)))
            .WithSummary("Cấp tài khoản cho hồ sơ chưa có tài khoản");

        staffApi.MapPost("/staff/{staffId:guid}/reset-password", async (Guid staffId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ResetOrganizerStaffPasswordCommand(staffId), ct)))
            .WithSummary("Đặt lại mật khẩu nhân sự, gửi về email");

        staffApi.MapPost("/staff/{staffId:guid}/lock", async (
            Guid staffId, SetOrganizerStaffLockRequest body, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new SetOrganizerStaffLockCommand(staffId, body), ct);
            return Results.NoContent();
        })
            .WithSummary("Khoá / mở khoá tạm thời tài khoản nhân sự");

        staffApi.MapDelete("/staff/{staffId:guid}", async (Guid staffId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RemoveOrganizerStaffCommand(staffId), ct)))
            .WithSummary("Xoá khỏi Organizer: khoá tài khoản, gỡ khỏi các giải chưa kết thúc, giải phóng email");

        staffApi.MapPost("/staff/{staffId:guid}/restore", async (Guid staffId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new RestoreOrganizerStaffCommand(staffId), ct)))
            .WithSummary("Khôi phục hồ sơ đã xoá (khi email chưa thuộc Organizer khác)")
            .Produces(StatusCodes.Status409Conflict);

        staffApi.MapGet("/{eventId:guid}/staff", async (
            Guid eventId, string? role, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new ListEventStaffQuery(eventId, role), ct)))
            .WithSummary("Nhân sự được phân công vào giải (race-staff|photographer)");

        staffApi.MapGet("/{eventId:guid}/staff/lock", async (Guid eventId, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new GetEventStaffLockQuery(eventId), ct)))
            .WithSummary("Giải đã bắt đầu chưa (khoá thêm / đổi vị trí / gỡ nhân sự)")
            .WithDescription("{ locked, startsAtUtc, reason }. Khoá từ giờ xuất phát sớm nhất (giờ Việt Nam) của ngày thi đấu "
                + "hoặc khi giải Completed. Khi khoá, các thao tác phân công trả 400 code=STAFF_EVENT_STARTED.");

        staffApi.MapPost("/{eventId:guid}/staff", async (
            Guid eventId, AssignEventStaffRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new AssignEventStaffCommand(eventId, body), ct)))
            .WithSummary("Phân công nhân sự có sẵn vào giải")
            .WithDescription("Body { organizerStaffId, stationId?, stationLabel? }. Chặn khi đã có trong giải (STAFF_ALREADY_IN_EVENT) "
                + "hoặc trùng ngày với giải khác (STAFF_SCHEDULE_CONFLICT). Gửi email phân công.")
            .Produces(StatusCodes.Status409Conflict);

        staffApi.MapPost("/{eventId:guid}/staff/{memberId:guid}/station", async (
            Guid eventId, Guid memberId, AssignEventStaffStationRequest body, IMediator mediator, CancellationToken ct) =>
            Results.Ok(await mediator.Send(new AssignEventStaffStationCommand(eventId, memberId, body), ct)))
            .WithSummary("Đổi vị trí (1 vị trí): checkpoint, duty:broom (Race-staff) hoặc duty:float (Photographer)");

        staffApi.MapDelete("/{eventId:guid}/staff/{memberId:guid}", async (
            Guid eventId, Guid memberId, IMediator mediator, CancellationToken ct) =>
        {
            await mediator.Send(new RevokeEventStaffCommand(eventId, memberId), ct);
            return Results.NoContent();
        })
            .WithSummary("Gỡ nhân sự khỏi giải (tài khoản vẫn còn)");
    }

    private sealed record StaffTimingReportRequest(
        Guid DistanceId, string? BibNumber, string Title, string Content, IReadOnlyList<string>? EvidenceLinks);
    private sealed record ReplaceEventPrizesRequest(IReadOnlyList<EventPrizeInput>? Prizes);
    private sealed record CancelRaceEventRequest(string? Reason);
    private sealed record SubmitPrizeBankAccountRequest(string BankName, string AccountNumber, string AccountHolder);
    private sealed record ReportPrizeNotReceivedRequest(string? Note, IReadOnlyList<string>? EvidenceLinks);
    private sealed record CreateReportRequest(string Category, string Title, string Content, IReadOnlyList<string>? EvidenceLinks);
    private sealed record HandleReportRequest(string Decision, string Note);
    private sealed record SubmitAppealRequest(string Message, IReadOnlyList<string>? EvidenceLinks);
    private sealed record ApproveEventRequest(bool OpenRegistration = false);
    private sealed record ApproveRegistrationRequest(string? BibNumber);
    private sealed record CreatePromoCodeRequest(string Code, decimal PercentOff, DateTime? ExpiresAtUtc, int? MaxRedemptions);
    private sealed record UpdatePromoCodeRequest(bool? Active, DateTime? ExpiresAtUtc, bool? ClearExpiry, int? MaxRedemptions, bool? ClearMaxRedemptions);
    private sealed record CreatePackageDurationRequest(
        string Name,
        int Months,
        decimal Price,
        int? SortOrder,
        DateTime? EffectiveFromUtc = null,
        DateTime? EffectiveToUtc = null);
    private sealed record UpdatePackageDurationRequest(
        string? Name,
        decimal? Price,
        int? SortOrder,
        bool? Active,
        DateTime? EffectiveFromUtc = null,
        bool? ClearEffectiveFrom = null,
        DateTime? EffectiveToUtc = null,
        bool? ClearEffectiveTo = null);
    private sealed record CreatePackageCapacityRequest(
        string Name,
        int MaxParticipants,
        decimal AddOnFee,
        int? SortOrder,
        DateTime? EffectiveFromUtc = null,
        DateTime? EffectiveToUtc = null);
    private sealed record UpdatePackageCapacityRequest(
        string? Name,
        decimal? AddOnFee,
        int? SortOrder,
        bool? Active,
        DateTime? EffectiveFromUtc = null,
        bool? ClearEffectiveFrom = null,
        DateTime? EffectiveToUtc = null,
        bool? ClearEffectiveTo = null);

    private sealed record UpdateDraftProfileRequest(
        string? Name,
        string? Tagline,
        string? Location,
        DateOnly? Date,
        TimeOnly? StartTime,
        string? Description,
        string? BannerImage,
        int? TotalRunners,
        OrganizerDto? Organizer,
        object? Rules,
        object? TicketPricing = null,
        bool SetRegistrationWindow = false,
        DateTime? RegistrationOpensAtUtc = null,
        IReadOnlyList<EventDocumentDto>? Documents = null,
        DateOnly? EndDate = null,
        bool ClearEndDate = false,
        bool SetBibConfig = false,
        string? BibPrefix = null,
        int? BibRangeStart = null,
        int? BibRangeEnd = null);

    private sealed record ReplaceDistancesRequest(
        IReadOnlyList<ReplaceDistanceInput> Distances,
        object? TicketPricing = null);

    private sealed record ReplaceDistanceBibConfigsRequest(
        IReadOnlyList<DistanceBibConfigInput> Distances);

    private sealed record ReplaceEventApparelRequest(
        EventShirtDesignDto? Shirt,
        EventBibDesignDto? Bib,
        IReadOnlyList<string>? ShirtSizes = null);

    private sealed record CreateRegistrationRequest(
        Guid DistanceId,
        string FullName,
        string Email,
        string Phone,
        DateOnly? DateOfBirth,
        string? Gender,
        string? IdNumber,
        int? HeightCm,
        int? WeightKg,
        string? BloodType,
        string? EmergencyName,
        string? EmergencyPhone,
        string? ShirtType,
        string? ShirtSize,
        string? ShirtColor,
        IReadOnlyList<string>? MedicalCodes,
        string? HealthCertFileName,
        string? HealthCertUrl,
        bool LiabilityAccepted,
        string? BibName = null,
        string? Medication = null)
    {
        public CreateRegistrationCommand ToCommand(Guid eventId) => new(
            eventId, DistanceId, FullName, Email, Phone, DateOfBirth, Gender, IdNumber,
            HeightCm, WeightKg, BloodType, EmergencyName, EmergencyPhone,
            ShirtType, ShirtSize, ShirtColor, MedicalCodes, HealthCertFileName, HealthCertUrl, LiabilityAccepted, BibName, Medication);
    }

    private sealed record CheckGroupMemberRequest(string? IdNumber, bool IsSelf);

    private sealed record LookupGroupMemberRequest(string? Email);

    private sealed record CreateRegistrationGroupRequest(
        IReadOnlyList<GroupMemberInput>? Members,
        bool LiabilityAccepted);

    private sealed record ResubmitRegistrationRequest(
        string FullName,
        string Email,
        string Phone,
        DateOnly? DateOfBirth,
        string? Gender,
        string? IdNumber,
        int? HeightCm,
        int? WeightKg,
        string? BloodType,
        string? EmergencyName,
        string? EmergencyPhone,
        string? ShirtType,
        string? ShirtSize,
        string? ShirtColor,
        IReadOnlyList<string>? MedicalCodes,
        string? HealthCertFileName,
        string? HealthCertUrl,
        bool LiabilityAccepted,
        string? BibName = null,
        string? Medication = null)
    {
        public ResubmitRejectedRegistrationCommand ToCommand(Guid registrationId) => new(
            registrationId, FullName, Email, Phone, DateOfBirth, Gender, IdNumber,
            HeightCm, WeightKg, BloodType, EmergencyName, EmergencyPhone,
            ShirtType, ShirtSize, ShirtColor, MedicalCodes, HealthCertFileName, HealthCertUrl, LiabilityAccepted, BibName, Medication);
    }

    // ĐÃ CHUYỂN VÀO TRONG CLASS EventModule
    private sealed record CreateComplaintRequest(Guid EventId, Guid DistanceId, string Title, string Content, IReadOnlyList<string>? EvidenceLinks, string? Category = null);
    private sealed record ReplyComplaintRequest(string ResponseContent, string Decision);
    private sealed record SetDistanceResultsPublishedRequest(bool Published);
}
