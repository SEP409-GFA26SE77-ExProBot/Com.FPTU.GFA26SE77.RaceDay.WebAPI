using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Event.Contracts.Registrations;
using RaceDay.Modules.Payment.Contracts.Events;
using RaceDay.Modules.Payment.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Payment.Application;

public interface IPaymentRepository
{
    Task<PaymentOrder?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PaymentOrder?> GetByOrderCodeAsync(long orderCode, CancellationToken cancellationToken = default);
    /// <summary>Load payment với row lock (cần transaction đang mở).</summary>
    Task<PaymentOrder?> GetByIdForUpdateAsync(Guid id, CancellationToken cancellationToken = default);
    Task<PaymentOrder?> GetByOrderCodeForUpdateAsync(long orderCode, CancellationToken cancellationToken = default);
    Task<PaymentOrder?> GetPendingByRegistrationAsync(Guid registrationId, CancellationToken cancellationToken = default);
    Task<PaymentOrder?> GetPendingByReferenceAsync(PaymentPurpose purpose, Guid referenceId, CancellationToken cancellationToken = default);
    /// <summary>Đơn gốc (không phải đơn con) đã Paid gần nhất theo tham chiếu.</summary>
    Task<PaymentOrder?> GetPaidByReferenceAsync(PaymentPurpose purpose, Guid referenceId, CancellationToken cancellationToken = default);
    /// <summary>Khoá advisory theo tham chiếu tới hết transaction hiện tại (cần transaction đang mở).</summary>
    Task AcquireReferenceLockAsync(Guid referenceId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaymentOrder>> ListByUserAsync(Guid userId, CancellationToken cancellationToken = default);
    /// <summary>Đơn con (1 / VĐV) của thanh toán nhóm.</summary>
    Task<IReadOnlyList<PaymentOrder>> ListChildrenAsync(Guid parentPaymentId, CancellationToken cancellationToken = default);
    Task AddAsync(PaymentOrder payment, CancellationToken cancellationToken = default);
    void AddTransaction(PaymentTransaction transaction);
    void Update(PaymentOrder payment);
}

public interface IPaymentUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default);
}

public interface IPayOsGateway
{
    bool IsMock { get; }
    Task<PayOsCreateResult> CreatePaymentLinkAsync(PayOsCreateRequest request, CancellationToken cancellationToken = default);
    Task<PayOsPaymentLinkInfo?> GetPaymentLinkAsync(long orderCode, CancellationToken cancellationToken = default);
    /// <summary>
    /// Hoàn tiền đã paid: mock → ghi nhận ngay; live → lệnh chi PayOS về STK đối ứng (webhook).
    /// </summary>
    Task<PayOsRefundResult> RefundAsync(PayOsRefundRequest request, CancellationToken cancellationToken = default);
    bool VerifyWebhookSignature(string rawBody, string? signatureHeader);
}

public sealed record PayOsCreateRequest(
    long OrderCode,
    int AmountVnd,
    string Description,
    string ReturnUrl,
    string CancelUrl,
    Guid PaymentId);

public sealed record PayOsCreateResult(
    string CheckoutUrl,
    string? PaymentLinkId,
    string? RawResponseJson,
    string? QrCode = null,
    string? AccountNumber = null,
    string? AccountName = null,
    string? Bin = null,
    string? TransferDescription = null);

public sealed record PayOsPaymentLinkInfo(
    long OrderCode,
    string? Status,
    string? PaymentLinkId,
    string? RawJson);

public sealed record PayOsRefundRequest(
    Guid PaymentId,
    long OrderCode,
    int AmountVnd,
    string Description,
    string? CounterAccountBankId,
    string? CounterAccountNumber,
    string? ChargeRawJson);

public sealed record PayOsRefundResult(
    bool IsMock,
    string? PayoutId,
    string? RawResponseJson);

public sealed record PaymentDto(
    Guid Id,
    string Purpose,
    Guid? RegistrationId,
    Guid? ReferenceId,
    Guid UserId,
    decimal Amount,
    decimal? ListAmount,
    decimal? DiscountAmount,
    string? PromoCode,
    string Currency,
    string Status,
    string? PaymentMethod,
    string? PaymentGateway,
    string? TransactionReference,
    long OrderCode,
    string? CheckoutUrl,
    DateTime? PaidAtUtc,
    DateTime CreatedAtUtc,
    string? QrCode = null,
    string? AccountNumber = null,
    string? AccountName = null,
    string? Bin = null,
    string? TransferDescription = null,
    string? CounterAccountBankId = null,
    string? CounterAccountNumber = null,
    string? CounterAccountName = null);

public static class PaymentDtoMapper
{
    public static string ToApi(PaymentStatus s) => s switch
    {
        PaymentStatus.Pending => "pending",
        PaymentStatus.Paid => "paid",
        PaymentStatus.Failed => "failed",
        PaymentStatus.Cancelled => "cancelled",
        PaymentStatus.Expired => "expired",
        PaymentStatus.Refunded => "refunded",
        _ => s.ToString().ToLowerInvariant()
    };

    public static string ToApiPurpose(PaymentPurpose p) => p switch
    {
        PaymentPurpose.Registration => "registration",
        PaymentPurpose.EventPackage => "event_package",
        PaymentPurpose.RegistrationGroup => "registration_group",
        _ => p.ToString().ToLowerInvariant()
    };

    public static PaymentDto ToDto(PaymentOrder p, PayOsCreateResult? payOs = null)
    {
        var (counterBankId, counterNumber, counterName) = TryExtractPayerCounterAccount(p);
        return new(
            p.Id, ToApiPurpose(p.Purpose), p.RegistrationId, p.ReferenceId,
            p.UserId, p.Amount, p.ListAmount, p.DiscountAmount, p.PromoCode,
            p.Currency, ToApi(p.Status),
            p.PaymentMethod, p.PaymentGateway, p.TransactionReference, p.OrderCode,
            p.CheckoutUrl, p.PaidAtUtc, p.CreatedAtUtc,
            payOs?.QrCode, payOs?.AccountNumber, payOs?.AccountName, payOs?.Bin,
            payOs?.TransferDescription,
            counterBankId, counterNumber, counterName);
    }

    private static (string? BankId, string? Number, string? Name) TryExtractPayerCounterAccount(PaymentOrder p)
    {
        var raw = p.Transactions
            .Where(t => string.Equals(t.TransactionType, "charge", StringComparison.OrdinalIgnoreCase)
                        && t.Status == PaymentTransactionStatus.Succeeded
                        && !string.IsNullOrWhiteSpace(t.RawResponseJson))
            .OrderByDescending(t => t.CreatedAtUtc)
            .Select(t => t.RawResponseJson)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(raw)) return (null, null, null);
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var data = root.TryGetProperty("data", out var d) && d.ValueKind == System.Text.Json.JsonValueKind.Object
                ? d
                : root;
            static string? Pick(System.Text.Json.JsonElement a, System.Text.Json.JsonElement b, string key)
            {
                if (a.TryGetProperty(key, out var p1) && p1.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var s = p1.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
                }
                if (b.TryGetProperty(key, out var p2) && p2.ValueKind == System.Text.Json.JsonValueKind.String)
                {
                    var s = p2.GetString();
                    if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
                }
                return null;
            }
            return (
                Pick(data, root, "counterAccountBankId"),
                Pick(data, root, "counterAccountNumber"),
                Pick(data, root, "counterAccountName"));
        }
        catch
        {
            return (null, null, null);
        }
    }

    /// <summary>Lấy VietQR fields từ raw PayOS create (khi reuse checkoutUrl cũ).</summary>
    public static PayOsCreateResult? TryParseVietQrFromRaw(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            var root = doc.RootElement;
            var data = root.TryGetProperty("data", out var d) ? d : root;
            var qr = data.TryGetProperty("qrCode", out var q) ? q.GetString() : null;
            if (string.IsNullOrWhiteSpace(qr)) return null;
            return new PayOsCreateResult(
                CheckoutUrl: data.TryGetProperty("checkoutUrl", out var cu) ? cu.GetString() ?? "" : "",
                PaymentLinkId: data.TryGetProperty("paymentLinkId", out var pl) ? pl.GetString() : null,
                RawResponseJson: raw,
                QrCode: qr,
                AccountNumber: data.TryGetProperty("accountNumber", out var an) ? an.GetString() : null,
                AccountName: data.TryGetProperty("accountName", out var am) ? am.GetString() : null,
                Bin: data.TryGetProperty("bin", out var b) ? b.GetString() : null,
                TransferDescription: data.TryGetProperty("description", out var td) ? td.GetString() : null);
        }
        catch
        {
            return null;
        }
    }
}

public sealed record CreateCheckoutCommand(
    Guid RegistrationId,
    string ReturnUrl,
    string CancelUrl) : IRequest<PaymentDto>;

public sealed class CreateCheckoutCommandValidator : AbstractValidator<CreateCheckoutCommand>
{
    public CreateCheckoutCommandValidator()
    {
        RuleFor(x => x.RegistrationId).NotEmpty();
        RuleFor(x => x.ReturnUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
        RuleFor(x => x.CancelUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
    }
}

public sealed class CreateCheckoutCommandHandler(
    IRegistrationCheckoutInfoQuery checkoutInfo,
    IPaymentRepository payments,
    IPayOsGateway payOs,
    ICurrentUserAccessor currentUser,
    IPaymentUnitOfWork unitOfWork,
    IConfiguration configuration,
    IMediator mediator) : IRequestHandler<CreateCheckoutCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(CreateCheckoutCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var info = await checkoutInfo.GetAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        if (info.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không thể thanh toán đăng ký của người khác.");
        }

        if (info.GroupId is not null)
        {
            throw new DomainException("Đơn này thuộc đăng ký nhóm — vui lòng thanh toán chung cho cả nhóm.");
        }

        if (!string.Equals(info.RegistrationStatus, "pending_payment", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException($"Đăng ký không ở trạng thái chờ thanh toán (hiện: {info.RegistrationStatus}).");
        }

        var ttl = CheckoutPendingGuard.ResolveTtlMinutes(configuration);
        var existing = await payments.GetPendingByRegistrationAsync(request.RegistrationId, cancellationToken);
        if (existing is not null)
        {
            var outcome = await CheckoutPendingGuard.EvaluateAsync(existing, payOs, ttl, cancellationToken);
            if (outcome == CheckoutPendingGuard.PendingOutcome.AlreadyPaid)
            {
                await mediator.Send(
                    new ConfirmPaymentPaidCommand(existing.Id, existing.OrderCode, existing.TransactionReference, null),
                    cancellationToken);
                throw new DomainException("Đăng ký đã được thanh toán. Vui lòng tải lại trang.");
            }

            if (outcome == CheckoutPendingGuard.PendingOutcome.Reuse)
            {
                var createRaw = existing.Transactions
                    .OrderByDescending(t => t.CreatedAtUtc)
                    .FirstOrDefault(t => t.TransactionType == "create_link")
                    ?.RawResponseJson;
                var vietQr = PaymentDtoMapper.TryParseVietQrFromRaw(createRaw);
                return PaymentDtoMapper.ToDto(existing, vietQr);
            }

            if (outcome == CheckoutPendingGuard.PendingOutcome.Recreate)
            {
                if (existing.Status == PaymentStatus.Pending)
                {
                    existing.MarkExpired();
                }

                payments.Update(existing);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                existing = null; // tạo PaymentOrder mới + orderCode mới (idempotent theo registration khi link còn sống)
            }
            // ContinueCreate → giữ existing, gắn checkout bên dưới
        }

        var orderCode = existing?.OrderCode ?? GenerateOrderCode();
        var payment = existing ?? PaymentOrder.Create(
            request.RegistrationId,
            info.UserId,
            info.Amount,
            info.Currency,
            orderCode);

        if (existing is null)
        {
            await payments.AddAsync(payment, cancellationToken);
        }

        var amountVnd = (int)Math.Round(info.Amount, MidpointRounding.AwayFromZero);
        if (amountVnd < 1000)
        {
            throw new DomainException("Số tiền PayOS tối thiểu 1000 VND.");
        }

        // Live PayOS: description max 9 chars for non-linked bank accounts.
        var desc = string.IsNullOrWhiteSpace(info.DistanceType) ? "RaceDay" : info.DistanceType.Trim();

        var created = await payOs.CreatePaymentLinkAsync(
            new PayOsCreateRequest(
                payment.OrderCode,
                amountVnd,
                desc,
                request.ReturnUrl,
                request.CancelUrl,
                payment.Id),
            cancellationToken);

        payment.AttachCheckout(created.CheckoutUrl, created.PaymentLinkId);
        var createTx = PaymentTransaction.Create(
            payment.Id,
            $"create-{payment.OrderCode}",
            created.PaymentLinkId,
            "create_link",
            PaymentTransactionStatus.Created,
            payment.Amount,
            created.RawResponseJson);
        payment.AddTransaction(createTx);
        // Explicit Add: client-generated Guid children are otherwise UPDATEd (0 rows → 500).
        payments.AddTransaction(createTx);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        // Trả VietQR + CK để FE vẽ 1 khung (không dùng tab PayOS hosted)
        return PaymentDtoMapper.ToDto(payment, created);
    }

    private static long GenerateOrderCode()
    {
        // PayOS orderCode: unique positive int64-ish; use time + random.
        var ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 1_000_000_000_000L;
        var rnd = Random.Shared.Next(100, 999);
        return ms * 1000 + rnd;
    }
}

// ── Thanh toán nhóm: 1 link PayOS cho cả nhóm ─────────────────────────────────

public sealed record CreateGroupCheckoutCommand(
    Guid GroupId,
    string ReturnUrl,
    string CancelUrl) : IRequest<PaymentDto>;

public sealed class CreateGroupCheckoutCommandValidator : AbstractValidator<CreateGroupCheckoutCommand>
{
    public CreateGroupCheckoutCommandValidator()
    {
        RuleFor(x => x.GroupId).NotEmpty();
        RuleFor(x => x.ReturnUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
        RuleFor(x => x.CancelUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
    }
}

public sealed class CreateGroupCheckoutCommandHandler(
    IRegistrationGroupCheckoutInfoQuery groupInfo,
    IPaymentRepository payments,
    IPayOsGateway payOs,
    ICurrentUserAccessor currentUser,
    IPaymentUnitOfWork unitOfWork,
    IConfiguration configuration,
    IMediator mediator) : IRequestHandler<CreateGroupCheckoutCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(CreateGroupCheckoutCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var info = await groupInfo.GetAsync(request.GroupId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhóm đăng ký.");

        if (info.OwnerUserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không thể thanh toán nhóm đăng ký của người khác.");
        }

        if (info.GroupStatus == "paid")
        {
            throw new DomainException("Nhóm đã được thanh toán.");
        }

        if (info.Items.Count == 0
            || info.GroupStatus == "cancelled"
            || info.Items.Any(i => !string.Equals(i.RegistrationStatus, "pending_payment", StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException("Nhóm đã hết thời gian giữ chỗ hoặc đã bị hủy. Vui lòng đăng ký lại.");
        }

        var ttl = CheckoutPendingGuard.ResolveTtlMinutes(configuration);

        // Tuần tự hoá theo GroupId: khoá advisory trong transaction để 2 request checkout
        // đồng thời (bấm 2 lần, 2 tab) không cùng tạo đơn cha + link PayOS.
        var outcome = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await payments.AcquireReferenceLockAsync(request.GroupId, ct);

            // Đơn cha đã Paid nhưng module Event có thể chưa nhận PaymentCompleted
            // (publish chạy sau commit) → tuyệt đối không tạo link mới.
            var paid = await payments.GetPaidByReferenceAsync(
                PaymentPurpose.RegistrationGroup, request.GroupId, ct);
            if (paid is not null)
            {
                return GroupCheckoutOutcome.Paid(paid, confirmFirst: false);
            }

            var existing = await payments.GetPendingByReferenceAsync(
                PaymentPurpose.RegistrationGroup, request.GroupId, ct);
            if (existing is not null)
            {
                var pending = await EvaluateGroupPendingAsync(existing, ttl, ct);
                if (pending == CheckoutPendingGuard.PendingOutcome.AlreadyPaid)
                {
                    return GroupCheckoutOutcome.Paid(existing, confirmFirst: true);
                }

                if (pending == CheckoutPendingGuard.PendingOutcome.Reuse)
                {
                    var createRaw = existing.Transactions
                        .OrderByDescending(t => t.CreatedAtUtc)
                        .FirstOrDefault(t => t.TransactionType == "create_link")
                        ?.RawResponseJson;
                    return GroupCheckoutOutcome.Done(
                        PaymentDtoMapper.ToDto(existing, PaymentDtoMapper.TryParseVietQrFromRaw(createRaw)));
                }

                // Recreate / ContinueCreate: bỏ đơn cũ + đơn con, tạo bộ mới.
                if (existing.Status == PaymentStatus.Pending)
                {
                    existing.MarkExpired();
                }

                payments.Update(existing);
                foreach (var oldChild in await payments.ListChildrenAsync(existing.Id, ct))
                {
                    oldChild.MarkExpiredOrCancelledWithParent(PaymentStatus.Expired);
                    payments.Update(oldChild);
                }

                await unitOfWork.SaveChangesAsync(ct);
            }

            var total = info.Items.Sum(i => i.Amount);
            var amountVnd = (int)Math.Round(total, MidpointRounding.AwayFromZero);
            if (amountVnd < 1000)
            {
                throw new DomainException("Số tiền PayOS tối thiểu 1000 VND.");
            }

            var orderCode = GenerateOrderCode();
            var parent = PaymentOrder.CreateForGroup(request.GroupId, info.OwnerUserId, total, info.Currency, orderCode);
            await payments.AddAsync(parent, ct);
            for (var i = 0; i < info.Items.Count; i++)
            {
                var item = info.Items[i];
                // Mã đơn con suy ra từ đơn cha (không gửi PayOS) — duy nhất nhờ hậu tố thứ tự.
                var child = PaymentOrder.CreateGroupItem(parent, item.RegistrationId, item.Amount, orderCode * 100 + i + 1);
                await payments.AddAsync(child, ct);
            }

            // Live PayOS: description tối đa 9 ký tự với TK không liên kết.
            var desc = $"NHOM{info.Items.Count}";
            var created = await payOs.CreatePaymentLinkAsync(
                new PayOsCreateRequest(parent.OrderCode, amountVnd, desc, request.ReturnUrl, request.CancelUrl, parent.Id),
                ct);

            parent.AttachCheckout(created.CheckoutUrl, created.PaymentLinkId);
            var createTx = PaymentTransaction.Create(
                parent.Id,
                $"create-{parent.OrderCode}",
                created.PaymentLinkId,
                "create_link",
                PaymentTransactionStatus.Created,
                parent.Amount,
                created.RawResponseJson);
            parent.AddTransaction(createTx);
            payments.AddTransaction(createTx);
            return GroupCheckoutOutcome.Done(PaymentDtoMapper.ToDto(parent, created));
        }, cancellationToken);

        if (outcome.PaidPayment is { } paidPayment)
        {
            if (outcome.ConfirmFirst)
            {
                // PayOS báo PAID cho đơn còn Pending → ghi nhận (ngoài khoá, transaction riêng).
                await mediator.Send(
                    new ConfirmPaymentPaidCommand(paidPayment.Id, paidPayment.OrderCode, paidPayment.TransactionReference, null),
                    cancellationToken);
            }

            throw new DomainException("Nhóm đã được thanh toán, hệ thống đang xác nhận vé. Vui lòng tải lại trang sau ít giây.");
        }

        return outcome.Dto!;
    }

    /// <summary>
    /// Như <see cref="CheckoutPendingGuard.EvaluateAsync"/> nhưng KHÔNG tạo link mới khi PayOS vẫn báo
    /// link cũ chưa kết thúc (PENDING / PROCESSING / không gọi được): QR cũ vẫn trả được tiền, tạo link
    /// thứ hai sẽ mở đường cho thanh toán trùng. Chỉ tạo lại khi PayOS báo EXPIRED / CANCELLED.
    /// </summary>
    private async Task<CheckoutPendingGuard.PendingOutcome> EvaluateGroupPendingAsync(
        PaymentOrder existing,
        int ttl,
        CancellationToken ct)
    {
        if (payOs.IsMock || string.IsNullOrWhiteSpace(existing.CheckoutUrl))
        {
            return await CheckoutPendingGuard.EvaluateAsync(existing, payOs, ttl, ct);
        }

        PayOsPaymentLinkInfo? link;
        try
        {
            link = await payOs.GetPaymentLinkAsync(existing.OrderCode, ct);
        }
        catch (DomainException)
        {
            throw;
        }
        catch
        {
            return CheckoutPendingGuard.PendingOutcome.Reuse;
        }

        if (link is not null && CheckoutPendingGuard.IsPaidPayOsStatus(link.Status))
        {
            return CheckoutPendingGuard.PendingOutcome.AlreadyPaid;
        }

        if (link is not null && CheckoutPendingGuard.IsTerminalPayOsStatus(link.Status))
        {
            existing.MarkExpired();
            return CheckoutPendingGuard.PendingOutcome.Recreate;
        }

        return CheckoutPendingGuard.PendingOutcome.Reuse;
    }

    private sealed record GroupCheckoutOutcome(PaymentDto? Dto, PaymentOrder? PaidPayment, bool ConfirmFirst)
    {
        public static GroupCheckoutOutcome Done(PaymentDto dto) => new(dto, null, false);
        public static GroupCheckoutOutcome Paid(PaymentOrder payment, bool confirmFirst) => new(null, payment, confirmFirst);
    }

    private static long GenerateOrderCode()
    {
        var ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 1_000_000_000_000L;
        var rnd = Random.Shared.Next(100, 999);
        return ms * 1000 + rnd;
    }
}


public sealed record ConfirmPaymentPaidCommand(
    Guid? PaymentId,
    long? OrderCode,
    string? GatewayTransactionId,
    string? RawJson) : IRequest<PaymentDto>;

public sealed class ConfirmPaymentPaidCommandHandler(
    IPaymentRepository payments,
    IPaymentUnitOfWork unitOfWork,
    IPublisher publisher) : IRequestHandler<ConfirmPaymentPaidCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(ConfirmPaymentPaidCommand request, CancellationToken cancellationToken)
    {
        var (payment, alreadyPaid) = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            PaymentOrder? locked = null;
            if (request.PaymentId is Guid id)
            {
                locked = await payments.GetByIdForUpdateAsync(id, ct);
            }
            else if (request.OrderCode is long code)
            {
                locked = await payments.GetByOrderCodeForUpdateAsync(code, ct);
            }

            if (locked is null)
            {
                throw new DomainException("Không tìm thấy payment.");
            }

            var wasPaid = locked.Status == PaymentStatus.Paid;
            var tx = locked.MarkPaid(request.GatewayTransactionId, request.RawJson);
            if (!wasPaid)
            {
                payments.AddTransaction(tx);
            }

            // Thanh toán nhóm: tiền của cả nhóm vào 1 lần → đơn con từng VĐV paid cùng transaction.
            if (!wasPaid && locked.Purpose == PaymentPurpose.RegistrationGroup)
            {
                foreach (var child in await payments.ListChildrenAsync(locked.Id, ct))
                {
                    if (child.Status == PaymentStatus.Paid)
                    {
                        continue;
                    }

                    var childTx = child.MarkPaid(
                        request.GatewayTransactionId ?? $"group-{locked.OrderCode}",
                        System.Text.Json.JsonSerializer.Serialize(new
                        {
                            source = "group_payment",
                            parentPaymentId = locked.Id,
                            parentOrderCode = locked.OrderCode
                        }));
                    payments.AddTransaction(childTx);
                }
            }

            return (locked, wasPaid);
        }, cancellationToken);

        if (!alreadyPaid)
        {
            if (payment.Purpose == PaymentPurpose.EventPackage && payment.ReferenceId.HasValue)
            {
                await publisher.Publish(
                    new IntegrationEventOccurred(
                        new PackagePaymentCompletedIntegrationEvent(
                            payment.Id,
                            payment.ReferenceId.Value,
                            payment.UserId,
                            payment.Amount,
                            payment.Currency,
                            payment.PaymentGateway ?? "PayOS",
                            payment.TransactionReference)),
                    cancellationToken);
            }
            else if (payment.Purpose == PaymentPurpose.RegistrationGroup)
            {
                // Mỗi VĐV xử lý như 1 thanh toán đơn lẻ (BIB, duyệt y tế, thanh toán muộn, hoàn tiền theo người).
                foreach (var child in await payments.ListChildrenAsync(payment.Id, cancellationToken))
                {
                    if (child.RegistrationId is not Guid childRegId)
                    {
                        continue;
                    }

                    await publisher.Publish(
                        new IntegrationEventOccurred(
                            new PaymentCompletedIntegrationEvent(
                                child.Id,
                                childRegId,
                                child.UserId,
                                child.Amount,
                                child.Currency,
                                child.PaymentGateway ?? "PayOS",
                                payment.TransactionReference)),
                        cancellationToken);
                }
            }
            else if (payment.Purpose == PaymentPurpose.Registration && payment.RegistrationId.HasValue)
            {
                await publisher.Publish(
                    new IntegrationEventOccurred(
                        new PaymentCompletedIntegrationEvent(
                            payment.Id,
                            payment.RegistrationId.Value,
                            payment.UserId,
                            payment.Amount,
                            payment.Currency,
                            payment.PaymentGateway ?? "PayOS",
                            payment.TransactionReference)),
                    cancellationToken);
            }
        }

        return PaymentDtoMapper.ToDto(payment);
    }
}

public sealed record ListMyPaymentsQuery : IRequest<IReadOnlyList<PaymentDto>>;

public sealed class ListMyPaymentsQueryHandler(
    IPaymentRepository payments,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListMyPaymentsQuery, IReadOnlyList<PaymentDto>>
{
    public async Task<IReadOnlyList<PaymentDto>> Handle(ListMyPaymentsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cáº§n Ä‘Äƒng nháº­p.");
        var items = await payments.ListByUserAsync(userId, cancellationToken);
        return items.Select(p => PaymentDtoMapper.ToDto(p)).ToList();
    }
}

public sealed record GetPaymentByIdQuery(Guid PaymentId) : IRequest<PaymentDto>;

public sealed class GetPaymentByIdQueryHandler(
    IPaymentRepository payments,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetPaymentByIdQuery, PaymentDto>
{
    public async Task<PaymentDto> Handle(GetPaymentByIdQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cáº§n Ä‘Äƒng nháº­p.");
        var payment = await payments.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new DomainException("KhĂ´ng tĂ¬m tháº¥y payment.");
        if (payment.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("KhĂ´ng cĂ³ quyá»n xem payment nĂ y.");
        }

        return PaymentDtoMapper.ToDto(payment);
    }
}

/// <summary>Hủy payment pending (live + mock) — owner only.</summary>
public sealed record CancelPendingPaymentCommand(Guid PaymentId) : IRequest<PaymentDto>;

public sealed class CancelPendingPaymentCommandHandler(
    IPaymentRepository payments,
    ICurrentUserAccessor currentUser,
    IPaymentUnitOfWork unitOfWork) : IRequestHandler<CancelPendingPaymentCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(CancelPendingPaymentCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var payment = await payments.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy payment.");

        if (payment.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không có quyền hủy payment này.");
        }

        if (payment.Status == PaymentStatus.Cancelled)
        {
            return PaymentDtoMapper.ToDto(payment);
        }

        payment.MarkCancelled();
        payments.Update(payment);
        if (payment.Purpose == PaymentPurpose.RegistrationGroup)
        {
            foreach (var child in await payments.ListChildrenAsync(payment.Id, cancellationToken))
            {
                child.MarkExpiredOrCancelledWithParent(PaymentStatus.Cancelled);
                payments.Update(child);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PaymentDtoMapper.ToDto(payment);
    }
}

/// <summary>
/// Poll PayOS for PAID — dùng khi test local chưa có webhook public (ngrok).
/// FE gọi sau khi user quay về returnUrl.
/// </summary>
public sealed record SyncPaymentFromPayOsCommand(Guid PaymentId) : IRequest<PaymentDto>;

public sealed class SyncPaymentFromPayOsCommandHandler(
    IPaymentRepository payments,
    IPayOsGateway payOs,
    IMediator mediator,
    ICurrentUserAccessor currentUser,
    IPaymentUnitOfWork unitOfWork,
    IConfiguration configuration) : IRequestHandler<SyncPaymentFromPayOsCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(SyncPaymentFromPayOsCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var payment = await payments.GetByIdAsync(request.PaymentId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy payment.");

        if (payment.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không có quyền sync payment này.");
        }

        if (payment.Status is PaymentStatus.Paid or PaymentStatus.Refunded)
        {
            return PaymentDtoMapper.ToDto(payment);
        }

        var ttl = CheckoutPendingGuard.ResolveTtlMinutes(configuration);

        // Mock ≈ live: FE luôn gọi sync sau returnUrl. Mock đã PAID qua /mock-checkout/.../pay
        // (cùng ConfirmPaymentPaid + webhook-equivalent). Sync chỉ đọc local + TTL.
        if (payOs.IsMock)
        {
            if (payment.Status is PaymentStatus.Expired or PaymentStatus.Cancelled)
            {
                return PaymentDtoMapper.ToDto(payment);
            }

            if (payment.Status == PaymentStatus.Pending && CheckoutPendingGuard.IsLocallyExpired(payment, ttl))
            {
                payment.MarkExpired();
                payments.Update(payment);
                await GroupPaymentCascade.SyncChildrenAsync(payments, payment, cancellationToken);
                await unitOfWork.SaveChangesAsync(cancellationToken);
            }

            return PaymentDtoMapper.ToDto(payment);
        }

        var info = await payOs.GetPaymentLinkAsync(payment.OrderCode, cancellationToken);
        if (info is null)
        {
            if (payment.Status is PaymentStatus.Expired or PaymentStatus.Cancelled)
            {
                return PaymentDtoMapper.ToDto(payment);
            }

            throw new DomainException("Không lấy được trạng thái từ PayOS.");
        }

        if (CheckoutPendingGuard.IsPaidPayOsStatus(info.Status))
        {
            return await mediator.Send(
                new ConfirmPaymentPaidCommand(payment.Id, payment.OrderCode, info.PaymentLinkId, info.RawJson),
                cancellationToken);
        }

        if (payment.Status is PaymentStatus.Expired or PaymentStatus.Cancelled)
        {
            return PaymentDtoMapper.ToDto(payment);
        }

        if (CheckoutPendingGuard.IsTerminalPayOsStatus(info.Status)
            || (payment.Status == PaymentStatus.Pending && CheckoutPendingGuard.IsLocallyExpired(payment, ttl)))
        {
            payment.MarkExpired();
            payments.Update(payment);
            await GroupPaymentCascade.SyncChildrenAsync(payments, payment, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return PaymentDtoMapper.ToDto(payment);
    }
}

// ── Package checkout ──────────────────────────────────────────────

public sealed record CreatePackageCheckoutCommand(
    Guid PackagePurchaseId,
    string ReturnUrl,
    string CancelUrl) : IRequest<PaymentDto>;

public sealed class CreatePackageCheckoutCommandValidator : AbstractValidator<CreatePackageCheckoutCommand>
{
    public CreatePackageCheckoutCommandValidator()
    {
        RuleFor(x => x.PackagePurchaseId).NotEmpty();
        RuleFor(x => x.ReturnUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
        RuleFor(x => x.CancelUrl).NotEmpty().MaximumLength(500).OptionalHttpUrl();
    }
}

public sealed class CreatePackageCheckoutCommandHandler(
    RaceDay.Modules.Event.Contracts.Packages.IPackageCheckoutInfoQuery checkoutInfo,
    IPaymentRepository payments,
    IPayOsGateway payOs,
    ICurrentUserAccessor currentUser,
    IPaymentUnitOfWork unitOfWork,
    IConfiguration configuration,
    IMediator mediator) : IRequestHandler<CreatePackageCheckoutCommand, PaymentDto>
{
    public async Task<PaymentDto> Handle(CreatePackageCheckoutCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var info = await checkoutInfo.GetAsync(request.PackagePurchaseId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy gói mua.");

        if (info.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không thể thanh toán gói của người khác.");
        }

        if (!string.Equals(info.Status, "pending_payment", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException($"Gói không ở trạng thái chờ thanh toán (hiện: {info.Status}).");
        }

        var ttl = CheckoutPendingGuard.ResolveTtlMinutes(configuration);
        var existing = await payments.GetPendingByReferenceAsync(
            PaymentPurpose.EventPackage, request.PackagePurchaseId, cancellationToken);
        if (existing is not null)
        {
            var outcome = await CheckoutPendingGuard.EvaluateAsync(existing, payOs, ttl, cancellationToken);
            if (outcome == CheckoutPendingGuard.PendingOutcome.AlreadyPaid)
            {
                await mediator.Send(
                    new ConfirmPaymentPaidCommand(existing.Id, existing.OrderCode, existing.TransactionReference, null),
                    cancellationToken);
                throw new DomainException("Gói đã được thanh toán. Vui lòng tải lại trang.");
            }

            if (outcome == CheckoutPendingGuard.PendingOutcome.Reuse)
            {
                var createRaw = existing.Transactions
                    .OrderByDescending(t => t.CreatedAtUtc)
                    .FirstOrDefault(t => t.TransactionType == "create_link")
                    ?.RawResponseJson;
                var vietQr = PaymentDtoMapper.TryParseVietQrFromRaw(createRaw);
                return PaymentDtoMapper.ToDto(existing, vietQr);
            }

            if (outcome == CheckoutPendingGuard.PendingOutcome.Recreate)
            {
                if (existing.Status == PaymentStatus.Pending)
                {
                    existing.MarkExpired();
                }

                payments.Update(existing);
                await unitOfWork.SaveChangesAsync(cancellationToken);
                existing = null;
            }
        }

        var orderCode = existing?.OrderCode ?? GenerateOrderCode();
        var payment = existing ?? PaymentOrder.CreateForPackage(
            request.PackagePurchaseId,
            info.UserId,
            info.ListAmount,
            info.DiscountAmount,
            info.PromoCode,
            info.Currency,
            orderCode);

        if (existing is null)
        {
            await payments.AddAsync(payment, cancellationToken);
        }

        var amountVnd = (int)Math.Round(info.TotalAmount, MidpointRounding.AwayFromZero);
        if (amountVnd < 1000)
        {
            throw new DomainException("Số tiền PayOS tối thiểu 1000 VND.");
        }

        var desc = "RaceDay";

        var created = await payOs.CreatePaymentLinkAsync(
            new PayOsCreateRequest(
                payment.OrderCode,
                amountVnd,
                desc,
                request.ReturnUrl,
                request.CancelUrl,
                payment.Id),
            cancellationToken);

        payment.AttachCheckout(created.CheckoutUrl, created.PaymentLinkId);
        var createTx = PaymentTransaction.Create(
            payment.Id,
            $"create-{payment.OrderCode}",
            created.PaymentLinkId,
            "create_link",
            PaymentTransactionStatus.Created,
            payment.Amount,
            created.RawResponseJson);
        payment.AddTransaction(createTx);
        payments.AddTransaction(createTx);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PaymentDtoMapper.ToDto(payment, created);
    }

    private static long GenerateOrderCode()
    {
        var ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() % 1_000_000_000_000L;
        var rnd = Random.Shared.Next(100, 999);
        return ms * 1000 + rnd;
    }
}
