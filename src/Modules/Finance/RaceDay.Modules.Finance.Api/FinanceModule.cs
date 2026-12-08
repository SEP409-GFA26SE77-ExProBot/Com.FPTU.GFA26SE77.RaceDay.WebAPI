using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RaceDay.Modules.Finance.Application.Admin;
using RaceDay.Modules.Finance.Application.Payouts;
using RaceDay.Modules.Finance.Application.Reconciliation;
using RaceDay.Modules.Finance.Application.Refunds;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Infrastructure;
using RaceDay.Shared.Web.Auth;
using RaceDay.Shared.Web.OpenApi;

namespace RaceDay.Modules.Finance.Api;

public static class FinanceModule
{
    public static IServiceCollection AddFinanceModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatorsFromAssembly(typeof(CreatePayoutCommandValidator).Assembly);
        services.AddFinanceInfrastructure(configuration);
        return services;
    }

    public static IEndpointRouteBuilder MapFinanceEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/finance")
            .WithTags(ApiTags.Finance)
            .RequireRateLimiting("public");

        var organizer = api.MapGroup("/organizer").RequireAuthorization(AuthPolicies.PublicUser);

        organizer.MapGet("/transactions", async (Guid? eventId, DateOnly? from, DateOnly? to,
            int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new RaceDay.Modules.Finance.Application.Dashboard.GetOrganizerTransactionsQuery(
                eventId, from, to, page ?? 1, pageSize ?? 10), ct)))
            .Produces<RaceDay.Modules.Finance.Application.Dashboard.OrganizerTransactionsDto>()
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Lịch sử thu/hoàn tiền vé thành công của các giải thuộc Organizer");

        organizer.MapGet("/revenue-trend", async (Guid? eventId, DateOnly? from, DateOnly? to, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new RaceDay.Modules.Finance.Application.Dashboard.GetRevenueTrendQuery(eventId, from, to), ct)))
            .Produces<RaceDay.Modules.Finance.Application.Dashboard.RevenueTrendDto>()
            .RequireAuthorization(AuthPolicies.HumanUser)
            .WithSummary("Tiền vé đã thu và đã hoàn theo ngày Việt Nam, chỉ các giải của Organizer");

        organizer.MapGet("/wallet", async (IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new GetOrganizerWalletQuery(), ct)))
            .WithSummary("Kho ví organizer — ledger từng giải + phase giải ngân (too_early/advance/final)");

        organizer.MapGet("/events/ledgers", async (IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListEventLedgersQuery(), ct)));

        organizer.MapGet("/banks", async (IBankVerification verification, CancellationToken ct) =>
            Results.Ok(await verification.BanksAsync(ct))).RequireAuthorization(AuthPolicies.HumanUser);
        organizer.MapPost("/bank-account/verify", async (VerifyBankRequest body, IBankVerification verification,
            RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor user, CancellationToken ct) =>
            Results.Ok(await verification.VerifyAsync(user.UserId ?? throw new RaceDay.Shared.Domain.Exceptions.DomainException("Cần đăng nhập."), body, ct)))
            .RequireAuthorization(AuthPolicies.HumanUser);

        organizer.MapPut("/bank-account", async (BankAccountDto body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new SaveOrganizerBankAccountCommand(body), ct)))
            .WithSummary("Lưu TKNH giải ngân (user-level; fallback event beneficiary)");

        organizer.MapGet("/payouts", async (Guid? eventId, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListPayoutRequestsQuery(eventId), ct)));

        organizer.MapPost("/payouts", async (CreatePayoutRequestDto body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new CreatePayoutCommand(body), ct)))
            .WithSummary("Xin giải ngân từ túi 1 giải (đợt 1 T-4 tuần 30%; đợt 2 sau giải). Manager duyệt.");

        organizer.MapGet("/events/{eventId:guid}/summary", async (Guid eventId, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new GetEventFinanceSummaryQuery(eventId), ct)));

        organizer.MapGet("/events/{eventId:guid}/reconciliation", async (
            Guid eventId, int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new GetOrganizerEventReconciliationQuery(eventId, page ?? 1, pageSize ?? 20), ct)))
            .WithSummary("Đối soát thanh toán PayOS vs sổ cái của 1 giải (Organizer)");

        organizer.MapPost("/events/{eventId:guid}/reconcile", async (Guid eventId, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ReconcileOrganizerEventCommand(eventId), ct)))
            .WithSummary("Chạy đồng bộ PayOS và đối soát sổ cái của 1 giải (Organizer)");

        organizer.MapGet("/events/{eventId:guid}/settlement", async (Guid eventId, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new GetOrganizerEventSettlementQuery(eventId), ct)))
            .WithSummary("Bảng quyết toán chi tiết của 1 giải (Organizer)");

        organizer.MapGet("/settlements", async (int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListOrganizerSettlementsQuery(page ?? 1, pageSize ?? 20), ct)))
            .WithSummary("Danh sách quyết toán các giải của Organizer");

        var runner = api.MapGroup("/runner").RequireAuthorization(AuthPolicies.PublicUser);

        runner.MapGet("/banks", async (IBankVerification verification, CancellationToken ct) =>
            Results.Ok(await verification.BanksAsync(ct)));
        runner.MapPost("/bank-account/verify", async (VerifyBankRequest body, IBankVerification verification,
            RaceDay.Shared.Application.Abstractions.ICurrentUserAccessor user, CancellationToken ct) =>
            Results.Ok(await verification.VerifyAsync(user.UserId ?? throw new RaceDay.Shared.Domain.Exceptions.DomainException("Cần đăng nhập."), body, ct)));

        runner.MapGet("/refunds", async (IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListMyRefundsQuery(), ct)));

        runner.MapGet("/refunds/quote", async (
            Guid paymentId,
            bool? systemErrorClaim,
            IMediator m,
            CancellationToken ct) =>
            Results.Ok(await m.Send(
                new GetRefundQuoteQuery(paymentId, systemErrorClaim == true),
                ct)))
            .WithSummary("Quote VĐV: lý do cá nhân = 0%; systemErrorClaim=true → đề xuất 100% chờ duyệt");

        runner.MapPost("/refunds", async (CreateRefundRequestDto body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new CreateRefundCommand(body), ct)))
            .WithSummary("Chỉ SystemErrorClaim — tạo khiếu nại chờ Manager/Admin duyệt (100%); lý do khác từ chối");

        runner.MapPut("/refunds/{id:guid}/bank-account", async (Guid id, BankAccountDto body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new SaveRefundBankAccountCommand(id, body), ct)))
            .WithSummary("Runner bổ sung/sửa tài khoản nhận hoàn khi yêu cầu còn chờ duyệt");

        // Manager (hoặc Admin) duyệt giải ngân — không để PublicUser.
        var manager = app.MapGroup("/api/v1/finance/manager")
            .WithTags(ApiTags.Finance)
            .RequireAuthorization(AuthPolicies.ManagerOrAdmin)
            .RequireRateLimiting("public");

        manager.MapGet("/payouts", async (IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListAdminPayoutsQuery(), ct)))
            .WithSummary("Danh sách yêu cầu giải ngân (pending / approved / transferred / rejected)");

        manager.MapPost("/payouts/{id:guid}/approve", async (Guid id, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ApproveAdminPayoutCommand(id), ct)))
            .WithSummary("Bước 1: duyệt lệnh rút (chưa chuyển khoản)");

        manager.MapPost("/payouts/{id:guid}/confirm-transfer", async (Guid id, ConfirmTransferBody body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ConfirmTransferAdminPayoutCommand(id, body.ReceiptUrl), ct)))
            .WithSummary("Bước 2: xác nhận đã CK ngoài hệ thống + URL biên nhận bắt buộc → transferred");

        manager.MapPost("/payouts/{id:guid}/reject", async (Guid id, RejectBody body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new RejectAdminPayoutCommand(id, body.Reason), ct)))
            .WithSummary("Từ chối (pending/approved chưa CK) → nhả reserve trên ledger");

        manager.MapGet("/system-error-refunds", async (bool? pendingOnly, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ListSystemErrorRefundsQuery(pendingOnly != false), ct)))
            .WithSummary("Danh sách hoàn tiền (lỗi hệ thống, thanh toán muộn, BTC từ chối); chờ xử lý mặc định");

        manager.MapPost("/system-error-refunds/{id:guid}/approve", async (Guid id, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ApproveSystemErrorRefundCommand(id), ct)))
            .WithSummary("Duyệt hoàn → giữ tiền, hủy vé/BIB; chưa ghi nhận đã chuyển tiền");

        manager.MapPost("/system-error-refunds/{id:guid}/confirm-transfer", async (Guid id, ConfirmTransferBody body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new ConfirmRefundTransferCommand(id, body.ReceiptUrl), ct)))
            .WithSummary("Xác nhận đã chuyển khoản hoàn tiền thủ công, bắt buộc URL biên nhận");

        manager.MapPost("/system-error-refunds/{id:guid}/reject", async (Guid id, RejectBody body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new RejectSystemErrorRefundCommand(id, body.Reason), ct)))
            .WithSummary("Từ chối khiếu nại lỗi hệ thống");

        // Admin-only reconciliation & settlement under /admin/v1/finance (blocked on public Gateway).
        var admin = app.MapGroup("/admin/v1/finance")
            .WithTags(ApiTags.Finance)
            .RequireAuthorization(AuthPolicies.AdminOnly)
            .RequireRateLimiting("admin");

        MapOpsReconciliationAndSettlement(admin, requireAdmin: true);

        return app;
    }

    private static void MapOpsReconciliationAndSettlement(RouteGroupBuilder group, bool requireAdmin)
    {
        group.MapGet("/reconciliation", async (
            Guid? eventId, bool? onlyMismatches, int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new GetPlatformReconciliationQuery(eventId, onlyMismatches == true, page ?? 1, pageSize ?? 20, requireAdmin),
                ct)))
            .WithSummary("Báo cáo đối soát thanh toán toàn sàn / theo giải");

        group.MapGet("/reconciliation/events/{eventId:guid}", async (
            Guid eventId, int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new GetPlatformEventReconciliationQuery(eventId, page ?? 1, pageSize ?? 20, requireAdmin),
                ct)))
            .WithSummary("Chi tiết đối soát giao dịch của 1 giải");

        group.MapPost("/reconciliation/run", async (
            RunReconciliationBody? body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new RunPaymentReconciliationCommand(body?.EventId, body?.LookbackDays ?? 30, requireAdmin),
                ct)))
            .WithSummary("Quét PayOS (nếu live) + đồng bộ lại sổ cái các giải");

        group.MapPost("/reconciliation/late-payments/{paymentId:guid}/resolve", async (
            Guid paymentId, ResolveLatePaymentBody? body, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new ResolveLatePaymentCommand(paymentId, body?.Mode ?? "auto", requireAdmin),
                ct)))
            .WithSummary("Xử lý giao dịch thanh toán muộn còn lệch (khôi phục nếu còn slot hoặc tạo refund chờ duyệt)");

        group.MapGet("/settlements", async (
            string? status, string? search, int? page, int? pageSize, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(
                new ListPlatformSettlementsQuery(status, search, page ?? 1, pageSize ?? 20, requireAdmin),
                ct)))
            .WithSummary("Bảng quyết toán các giải trên sàn");

        group.MapGet("/settlements/{eventId:guid}", async (Guid eventId, IMediator m, CancellationToken ct) =>
            Results.Ok(await m.Send(new GetPlatformEventSettlementQuery(eventId, requireAdmin), ct)))
            .WithSummary("Chi tiết quyết toán 1 giải");

        group.MapGet("/settlements/export", async (string? status, string? search, IMediator m, CancellationToken ct) =>
        {
            var bytes = await m.Send(new ExportSettlementsCsvQuery(status, search, requireAdmin), ct);
            return Results.File(bytes, "text/csv; charset=utf-8", $"raceday-settlements-{DateTime.UtcNow:yyyyMMdd}.csv");
        })
        .WithSummary("Xuất CSV bảng quyết toán các giải");
    }

    private sealed record RunReconciliationBody(Guid? EventId = null, int LookbackDays = 30);
    private sealed record ConfirmTransferBody(string ReceiptUrl);
    private sealed record RejectBody(string Reason);
}
