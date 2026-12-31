using RaceDay.Modules.Event.Domain.Staff;
using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

public sealed record RegistrationDto(
    Guid Id,
    Guid EventId,
    Guid DistanceId,
    Guid UserId,
    string Status,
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
    JsonElement? MedicalCodes,
    string? HealthCertFileName,
    string? HealthCertUrl,
    string? BibNumber,
    string? RejectionReason,
    string? TicketCode,
    object? QrPayload,
    string? EventName,
    string? DistanceLabel,
    double? DistanceKm,
    decimal? Price,
    string? Currency,
    string? PricePhaseKey,
    string? PricePhaseName,
    DateTime CreatedAtUtc,
    DateTime? CheckedInAtUtc = null,
    Guid? CheckedInByUserId = null,
    DateTime? FinishedAtUtc = null,
    decimal? ResultSeconds = null,
    string RaceStatus = "not_started",
    DateTime? SlotHeldUntilUtc = null,
    /// <summary>Gun time marker (joined the race); display only.</summary>
    DateTime? StartedAtUtc = null,
    /// <summary>First start-mat read; chip time starts here.</summary>
    DateTime? StartChipAtUtc = null,
    DateTime? KitCollectedAtUtc = null,
    DateTime? KitNotReceivedReportedAtUtc = null,
    bool CanReportKitNotReceived = false,
    /// <summary>The organizer published results of this distance.</summary>
    bool ResultsPublished = false,
    IReadOnlyList<RegistrationTimelineItemDto>? Timeline = null,
    /// <summary>Giải thưởng / trạng thái trao thưởng — chỉ có ở API của chính VĐV (registrations/mine, registrations/{id}).</summary>
    RegistrationPrizeDto? Prize = null,
    Guid? GroupId = null, // nhóm đăng ký (đăng ký nhiều người); null với đơn lẻ
    bool IsProxy = false, // đơn đăng ký hộ — VĐV không phải chủ tài khoản
    string? BibName = null, // tên in trên BIB (khác số BIB)
    /// <summary>Giải của vé này đã bị BTC huỷ (hoàn tiền qua yêu cầu hoàn của Finance, Manager duyệt).</summary>
    bool EventCancelled = false,
    string? EventCancellationReason = null,
    bool RequiresTicketClaim = false,
    DateTime? ClaimedAtUtc = null,
    bool TicketSuspended = false,
    bool HasKitPhoto = false,
    /// <summary>Null = VĐV chưa bấm «Tôi muốn check-in», khi đó <see cref="QrPayload"/> cũng null.</summary>
    DateTime? TicketActivatedAtUtc = null,
    bool CanActivateTicket = false,
    /// <summary>Thuốc đặc trị VĐV đang sử dụng, chỉ để y tế / BTC biết; không dùng để xét duyệt.</summary>
    string? Medication = null,
    KitSupportDto? KitSupport = null,
    /// <summary>Ngày xuất phát của cự ly trên vé (giờ Việt Nam).</summary>
    DateOnly? RaceDate = null);

public static class RegistrationDtoMapper
{
    public static string ToApiRaceStatus(RaceStatus status) => status == RaceStatus.NotStarted
        ? "not_started" : status.ToString().ToLowerInvariant();

    public static string ToApiStatus(RegistrationStatus status) => status switch
    {
        RegistrationStatus.PendingPayment => "pending_payment",
        RegistrationStatus.PendingApproval => "pending_approval",
        RegistrationStatus.Confirmed => "confirmed",
        RegistrationStatus.Finished => "finished",
        RegistrationStatus.Rejected => "rejected",
        RegistrationStatus.Cancelled => "cancelled",
        _ => status.ToString().ToLowerInvariant()
    };

    public static RegistrationDto ToDto(
        EventRegistration r,
        RaceEvent? race = null,
        EventDistance? distance = null,
        IReadOnlyList<RegistrationTimelineItemDto>? timeline = null,
        RegistrationPrizeDto? prize = null,
        bool groupSummary = false,
        bool viewerIsParticipant = false)
    {
        JsonElement? medical = null;
        if (!string.IsNullOrWhiteSpace(r.MedicalCodesJson) && r.MedicalCodesJson is not "[]")
        {
            using var doc = JsonDocument.Parse(r.MedicalCodesJson);
            medical = doc.RootElement.Clone();
        }

        string? ticketCode = null;
        object? qr = null;
        var ticketReady = !string.IsNullOrWhiteSpace(r.BibNumber) && r.Status == RegistrationStatus.Confirmed
            && race?.Status != RaceEventStatus.Cancelled
            && (!r.RequiresTicketClaim || (viewerIsParticipant && r.CanUseClaimedTicket));
        if (ticketReady)
        {
            ticketCode = $"RD-{r.EventId:N}-{r.BibNumber}-{r.UserId:N}"[..Math.Min(80, $"RD-{r.EventId:N}-{r.BibNumber}-{r.UserId:N}".Length)];
            if (r.IsTicketActivated && r.IsHeldByRunner) qr = TicketQr.Payload(r, distance);
        }

        var dto = new RegistrationDto(
            r.Id, r.EventId, r.DistanceId, r.UserId, ToApiStatus(r.Status),
            r.FullName, r.RequiresTicketClaim ? r.RecipientEmailNormalized ?? r.Email : r.Email, r.Phone, r.DateOfBirth, r.Gender, r.IdNumber,
            r.HeightCm, r.WeightKg, r.BloodType, r.EmergencyName, r.EmergencyPhone,
            r.ShirtType, r.ShirtSize, r.ShirtColor, medical, r.HealthCertFileName, r.HealthCertUrl,
            r.BibNumber, r.RejectionReason, ticketCode, qr,
            race?.Name,
            distance is null ? null : $"{distance.Type} · {distance.Name}",
            distance?.DistanceKm,
            r.QuotedAmount ?? distance?.Price,
            distance?.Currency,
            r.QuotedPhaseKey,
            r.QuotedPhaseName,
            r.CreatedAtUtc,
            r.AttendanceAtUtc,
            r.AttendanceByUserId,
            r.FinishedAtUtc,
            r.ResultSeconds,
            ToApiRaceStatus(r.RaceStatus),
            r.SlotHeldUntilUtc,
            r.StartedAtUtc,
            r.StartChipAtUtc,
            r.KitCollectedAtUtc,
            r.KitNotReceivedReportedAtUtc,
            r.CanReportKitNotReceived,
            distance?.ResultsPublished ?? false,
            timeline,
            prize,
            r.GroupId,
            r.IsProxy && !viewerIsParticipant,
            r.BibName,
            race?.Status == RaceEventStatus.Cancelled,
            race?.Status == RaceEventStatus.Cancelled ? race.CancellationReason : null,
            r.RequiresTicketClaim, r.ClaimedAtUtc, r.TicketSuspended,
            HasKitPhoto: !groupSummary && r.HasKitPhoto(DateTime.UtcNow),
            TicketActivatedAtUtc: r.TicketActivatedAtUtc,
            CanActivateTicket: ticketReady && r.CanActivateTicket
                && (r.CheckedInAtUtc is not null || distance?.StartedAtUtc is null),
            Medication: r.Medication,
            KitSupport: groupSummary ? null : KitSupportDto.From(r),
            RaceDate: race is null ? null : distance?.StartsOn(race.EventDate) ?? race.EventDate);
        return groupSummary ? dto with
        {
            Email = r.RecipientEmailNormalized ?? r.Email,
            Phone = "", DateOfBirth = null, Gender = null, IdNumber = null, HeightCm = null,
            WeightKg = null, BloodType = null, EmergencyName = null, EmergencyPhone = null,
            MedicalCodes = null, Medication = null, HealthCertFileName = null, HealthCertUrl = null, Prize = null
        } : dto;
    }
}

public sealed record CreateRegistrationCommand(
    Guid EventId,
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
    string? Medication = null) : IRequest<RegistrationDto>;

public sealed class CreateRegistrationCommandValidator : AbstractValidator<CreateRegistrationCommand>
{
    public CreateRegistrationCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.DistanceId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(100);
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(20).VietnamPhone();
        RuleFor(x => x.DateOfBirth).DateOfBirth();
        RuleFor(x => x.Gender).MaximumLength(20).OptionalGenderLabel();
        RuleFor(x => x.IdNumber).MaximumLength(30).OptionalIdNumberFormat();
        RuleFor(x => x.HeightCm).OptionalHeightCm();
        RuleFor(x => x.WeightKg).OptionalWeightKg();
        RuleFor(x => x.BloodType).MaximumLength(10).OptionalBloodType();
        RuleFor(x => x.EmergencyName).MaximumLength(100);
        RuleFor(x => x.EmergencyPhone).MaximumLength(20).OptionalVietnamPhone();
        RuleFor(x => x.ShirtType).MaximumLength(50);
        RuleFor(x => x.ShirtSize).MaximumLength(20);
        RuleFor(x => x.ShirtColor).MaximumLength(50);
        RuleFor(x => x.BibName).MaximumLength(EventRegistration.BibNameMaxLength)
            .WithMessage($"Tên trên BIB tối đa {EventRegistration.BibNameMaxLength} ký tự.");
        RuleFor(x => x.MedicalCodes).Must(MedicalEligibility.IsEligible)
            .WithMessage(MedicalEligibility.RefusedMessage);
        RuleFor(x => x.Medication).MaximumLength(EventRegistration.MedicationMaxLength)
            .WithMessage($"Thuốc đặc trị tối đa {EventRegistration.MedicationMaxLength} ký tự.");
        RuleFor(x => x.HealthCertFileName).MaximumLength(200);
        RuleFor(x => x.HealthCertUrl).OptionalHttpUrl();
        RuleFor(x => x.LiabilityAccepted).Equal(true)
            .WithMessage("Cần chấp nhận điều khoản trách nhiệm.");
    }
}

public sealed class CreateRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IConfiguration configuration,
    IUserContactQuery? userContacts = null,
    RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts = null,
    IProfileCompletenessQuery? profiles = null) : IRequestHandler<CreateRegistrationCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(CreateRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập để đăng ký giải.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        race.EnsureAcceptsRegistration();
        await ProfileCompletenessGuard.EnsureAsync(profiles, userId, "đăng ký giải", cancellationToken);
        var shirtSize = EventShirtSizes.Resolve(race, request.ShirtSize);
        var distance = race.GetDistance(request.DistanceId);
        if (!distance.HasAvailableSlot)
        {
            throw new DomainException("Cự ly đã hết slot.");
        }

        var mine = await registrations.ListByUserAsync(userId, cancellationToken);
        // Rejected cũ (chưa kịp cancel) vẫn chặn tạo đơn mới — ưu tiên hết Rejected → Cancelled qua auto-refund.
        var rejectedPaid = mine.FirstOrDefault(x =>
            x.EventId == request.EventId && !x.IsProxy && x.Status == RegistrationStatus.Rejected);
        if (rejectedPaid is not null)
        {
            throw new DomainException(
                "Đơn bị BTC từ chối đang được hủy/hoàn. Vui lòng đợi vài phút rồi đăng ký lại, hoặc liên hệ hỗ trợ nếu trạng thái không đổi.");
        }

        var now = DateTime.UtcNow;
        var active = await registrations.ListActiveByUserEventAsync(request.EventId, userId, cancellationToken);
        if (active.Any(x => x.GroupId is not null && x.Status == RegistrationStatus.PendingPayment))
        {
            throw new DomainException(PendingGroupGuard.Message);
        }

        var sameDistance = active.FirstOrDefault(x => x.DistanceId == request.DistanceId);
        if (sameDistance is not null)
        {
            // Idempotent: submit lại cùng cự ly khi hold còn sống → trả đơn cũ (FE thanh toán tiếp).
            if (sameDistance.Status == RegistrationStatus.PendingPayment)
            {
                if (sameDistance.IsSlotHoldActive(now))
                {
                    // VĐV có thể vừa sửa hồ sơ theo CCCD: đơn cũ phải nhận thông tin mới, nếu không vé vẫn mang tên cũ.
                    await EnsureIdNumberUsableAsync(request, userId, now, cancellationToken);
                    if (sameDistance.RefreshUnpaidIdentity(
                            request.FullName, request.DateOfBirth, request.Gender, request.IdNumber))
                    {
                        registrations.Update(sameDistance);
                        await unitOfWork.SaveChangesAsync(cancellationToken);
                    }

                    return RegistrationDtoMapper.ToDto(sameDistance, race, distance);
                }

                RegistrationSlotHold.TryReleaseHeldSlot(sameDistance, distance);
                sameDistance.CancelUnpaid();
                registrations.Update(sameDistance);
                active = active.Where(x => x.Id != sameDistance.Id).ToList();
            }
            else
            {
                throw new DomainException("Bạn đã đăng ký cự ly này.");
            }
        }

        await EnsureIdNumberUsableAsync(request, userId, now, cancellationToken);

        var blocking = active.FirstOrDefault(x =>
            x.Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed);
        if (blocking is not null)
        {
            throw new DomainException(
                "Bạn đã có đăng ký đang chờ duyệt/đã xác nhận cho giải này. Không thể đăng ký thêm cự ly khác.");
        }

        // Một giải / một đơn chờ TT: đổi cự ly → nhả hold + hủy pending_payment cũ.
        foreach (var unpaid in active.Where(x => x.Status == RegistrationStatus.PendingPayment))
        {
            try
            {
                var unpaidDistance = race.GetDistance(unpaid.DistanceId);
                RegistrationSlotHold.TryReleaseHeldSlot(unpaid, unpaidDistance);
            }
            catch (DomainException)
            {
                if (unpaid.HasSlotHold)
                {
                    unpaid.ClearSlotHold();
                }
            }

            unpaid.CancelUnpaid();
            registrations.Update(unpaid);
        }

        var account = accounts is null ? null : await accounts.GetByIdAsync(userId, cancellationToken);
        if (account is not { EmailVerified: true })
            throw new DomainException("Bạn cần xác thực email tài khoản trước khi đăng ký.");
        var recipient = TicketClaimPolicy.Normalize(account.Email);
        await TicketClaimPolicy.EnsureAvailableAsync(registrations, request.EventId, [recipient],
            mine.Where(r => r.EventId == request.EventId && !r.IsProxy && r.Status == RegistrationStatus.PendingPayment)
                .Select(r => r.Id).ToHashSet(), cancellationToken);

        if (!await events.TryReserveDistanceSlotAsync(request.DistanceId, cancellationToken))
        {
            throw new DomainException("Cự ly đã hết slot.");
        }

        // Atomic reserve đã +1 — reload để RegisteredCount khớp DB trước khi save domain khác.
        race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        distance = race.GetDistance(request.DistanceId);

        var medicalJson = JsonSerializer.Serialize(request.MedicalCodes ?? Array.Empty<string>());
        var reg = EventRegistration.Create(
            request.EventId,
            request.DistanceId,
            userId,
            request.FullName,
            request.Email,
            request.Phone,
            request.DateOfBirth,
            request.Gender,
            request.IdNumber,
            request.HeightCm,
            request.WeightKg,
            request.BloodType,
            request.EmergencyName,
            request.EmergencyPhone,
            request.ShirtType,
            shirtSize,
            request.ShirtColor,
            medicalJson,
            request.HealthCertFileName,
            request.HealthCertUrl,
            request.LiabilityAccepted,
            bibName: request.BibName,
            medication: request.Medication);

        // Chốt giá theo phase tại thời điểm tạo ĐK — checkout/PayOS/refund bám snapshot này.
        var quoted = TicketPricingResolver.Resolve(
            race.TicketPricingJson,
            distance.Name,
            distance.Price);
        reg.LockQuotedPrice(quoted.Price, quoted.PhaseKey, quoted.PhaseName);
        reg.SetRecipientEmail(recipient);
        reg.ReserveSlotHold(RegistrationSlotHold.HoldUntilUtc(configuration, now));

        await registrations.AddAsync(reg, cancellationToken);
        await eventBus.PublishAsync(
            new RegistrationCreatedIntegrationEvent(reg.Id, reg.EventId, reg.UserId),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RegistrationDtoMapper.ToDto(reg, race, distance);
    }

    private async Task EnsureIdNumberUsableAsync(CreateRegistrationCommand request, Guid userId, DateTime now, CancellationToken cancellationToken)
    {
        // Đăng ký cho chính mình: CCCD phải là CCCD trong hồ sơ tài khoản (nếu đã lưu).
        await AccountIdNumberGuard.EnsureAsync(userContacts, userId, request.IdNumber, cancellationToken);

        // 1 người 1 cự ly / giải theo CCCD: chặn khi CCCD đã có đơn (đăng ký hộ trong nhóm hoặc tài khoản khác).
        if (RunnerIdNumber.Normalize(request.IdNumber) is not { } normalizedId) return;
        var sameId = await registrations.ListActiveByEventAndIdNumbersAsync(
            request.EventId, [normalizedId], cancellationToken);
        if (sameId.Any(x => (x.IsProxy || x.UserId != userId) && RunnerSiblings.IsHoldingIdNumber(x, now)))
        {
            throw new DomainException("Số CCCD này đã được đăng ký trên giải (có thể do người khác đăng ký hộ).");
        }
    }
}

public sealed record ListMyRegistrationsQuery : IRequest<IReadOnlyList<RegistrationDto>>;

public sealed class ListMyRegistrationsQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventPrizeAwardRepository prizeAwards,
    IRegistrationTimelineQuery? timelineQuery = null,
    IWaitingTicketClaimer? waitingTickets = null) : IRequestHandler<ListMyRegistrationsQuery, IReadOnlyList<RegistrationDto>>
{
    public async Task<IReadOnlyList<RegistrationDto>> Handle(ListMyRegistrationsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        if (waitingTickets is not null)
            await waitingTickets.ClaimMineAsync(userId, cancellationToken);
        var items = await registrations.ListByRunnerAsync(userId, cancellationToken);
        var timelines = timelineQuery is null || items.Count == 0
            ? null
            : await timelineQuery.ListAsync(items.Select(x => x.Id).ToArray(), cancellationToken);
        var awards = items.Count == 0
            ? new Dictionary<Guid, Domain.Prizes.EventPrizeAward>()
            : (await prizeAwards.ListByRegistrationIdsAsync(items.Select(x => x.Id).ToArray(), cancellationToken))
                .ToDictionary(a => a.RegistrationId);
        var result = new List<RegistrationDto>();
        foreach (var r in items)
        {
            var race = await events.GetByIdWithDetailsAsync(r.EventId, cancellationToken);
            EventDistance? distance = null;
            try
            {
                distance = race?.GetDistance(r.DistanceId);
            }
            catch
            {
                // ignore missing distance
            }

            result.Add(RegistrationDtoMapper.ToDto(r, race, distance,
                timelines is not null && timelines.TryGetValue(r.Id, out var steps) ? steps : [],
                r.TicketSuspended ? null : PrizeApi.ForRegistration(r, distance, awards.GetValueOrDefault(r.Id)),
                groupSummary: r.TicketSuspended, viewerIsParticipant: r.RequiresTicketClaim));
        }

        return result;
    }
}

public sealed record GetMyRegistrationByIdQuery(Guid RegistrationId) : IRequest<RegistrationDto>;

public sealed class GetMyRegistrationByIdQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventPrizeAwardRepository prizeAwards) : IRequestHandler<GetMyRegistrationByIdQuery, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(GetMyRegistrationByIdQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        if (reg.RunnerUserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không có quyền xem đăng ký này.");
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        EventDistance? distance = null;
        try
        {
            distance = race?.GetDistance(reg.DistanceId);
        }
        catch
        {
            // ignore
        }

        var award = await prizeAwards.GetByRegistrationIdAsync(reg.Id, cancellationToken);
        return RegistrationDtoMapper.ToDto(reg, race, distance,
            prize: reg.RunnerUserId == userId && !reg.TicketSuspended ? PrizeApi.ForRegistration(reg, distance, award) : null,
            groupSummary: reg.TicketSuspended && !currentUser.IsAdmin,
            viewerIsParticipant: reg.RequiresTicketClaim && reg.RunnerUserId == userId);
    }
}

public sealed record ListEventRegistrationsQuery(Guid EventId) : IRequest<IReadOnlyList<object>>;

public sealed class ListEventRegistrationsQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventStaffMemberRepository staff,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListEventRegistrationsQuery, IReadOnlyList<object>>
{
    public async Task<IReadOnlyList<object>> Handle(ListEventRegistrationsQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var staffView = !currentUser.IsAdmin && race.OrganizerUserId != userId;
        if (staffView)
        {
            var assignments = await staff.ListActiveByUserIdAsync(userId, cancellationToken);
            if (!assignments.Any(x => x.EventId == request.EventId && x.UserId == userId
                && x.Status == EventStaffStatus.Active && x.Role == EventStaffRole.RaceStaff))
                throw new DomainException("Bạn không có quyền xem danh sách đăng ký của giải này.");
        }

        var items = await registrations.ListByEventAsync(request.EventId, cancellationToken);
        return items.Select<EventRegistration, object>(r =>
        {
            EventDistance? d = null;
            try { d = race.GetDistance(r.DistanceId); } catch { /* ignore */ }
            if (!staffView) return RegistrationDtoMapper.ToDto(r, race, d);

            // Explicit allowlist. Identity documents, ticket credentials and private files stay with the organizer.
            return new
            {
                r.Id, r.DistanceId, r.FullName, r.BibNumber,
                DistanceLabel = d is null ? null : $"{d.Type} · {d.Name}",
                Status = RegistrationDtoMapper.ToApiStatus(r.Status),
                RaceStatus = RegistrationDtoMapper.ToApiRaceStatus(r.RaceStatus),
                CheckedInAtUtc = r.AttendanceAtUtc, r.KitCollectedAtUtc, r.StartedAtUtc, r.FinishedAtUtc,
                HasKitPhoto = r.HasKitPhoto(DateTime.UtcNow),
                r.Phone, r.DateOfBirth, r.Gender, r.HeightCm, r.WeightKg, r.BloodType,
                MedicalCodes = string.IsNullOrWhiteSpace(r.MedicalCodesJson)
                    ? null : JsonSerializer.Deserialize<string[]>(r.MedicalCodesJson),
                r.Medication,
                r.ShirtType, r.ShirtSize, r.ShirtColor
            };
        }).ToList();
    }
}

public sealed record ApproveRegistrationCommand(Guid RegistrationId, string? BibNumber) : IRequest<RegistrationDto>;

public sealed class ApproveRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEmailSender emailSender,
    ILogger<ApproveRegistrationCommandHandler> logger,
    IUserPushNotifier? pushNotifier = null,
    IUserNotificationRepository? inbox = null) : IRequestHandler<ApproveRegistrationCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(ApproveRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        EventDistance distance;
        try
        {
            distance = race.GetDistance(reg.DistanceId);
        }
        catch (DomainException)
        {
            throw new DomainException("Không tìm thấy cự ly của đăng ký — không thể cấp BIB.");
        }

        if (!distance.HasBibRange)
        {
            throw new DomainException(
                $"Cự ly «{distance.Name}» chưa cấu hình dải BIB. " +
                "Vào Cấu hình BIB theo cự ly — hệ thống không tự cấp 1001…");
        }

        string bib;
        if (string.IsNullOrWhiteSpace(request.BibNumber))
        {
            bib = await registrations.NextBibNumberAsync(
                reg.EventId, reg.DistanceId, cancellationToken);
        }
        else
        {
            bib = distance.NormalizeAssignedBib(request.BibNumber);
            var clash = await registrations.GetByEventAndBibAsync(
                reg.EventId, bib, cancellationToken);
            if (clash is not null && clash.Id != reg.Id)
            {
                throw new DomainException($"BIB {bib} đã được cấp cho VĐV khác trên giải này.");
            }
        }

        reg.Confirm(bib);
        registrations.Update(reg);

        var ticketCode = RegistrationEmailTemplates.BuildTicketCode(reg);

        await eventBus.PublishAsync(
            new RegistrationConfirmedIntegrationEvent(reg.Id, reg.EventId, reg.UserId, reg.BibNumber!, ticketCode),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.BibAssigned, userId, "Registration", reg.Id,
            new { reg.EventId, reg.DistanceId, reg.BibNumber, mode = string.IsNullOrWhiteSpace(request.BibNumber) ? "auto" : "manual" },
            cancellationToken);

        if (reg.RequiresTicketClaim)
            return RegistrationDtoMapper.ToDto(reg, race, distance, groupSummary: true);

        try
        {
            await emailSender.SendAsync(
                RegistrationEmailTemplates.TicketConfirmed(reg, race, distance, ticketCode),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send ticket email for registration {RegistrationId}", reg.Id);
        }

        var ticketPush = EventNotificationTemplates.TicketConfirmedPush(reg, race, distance);
        await RaceNotificationService.SaveInboxFromPushAsync(inbox, reg.UserId, race.Id, ticketPush, logger, cancellationToken);

        if (pushNotifier is not null)
        {
            try
            {
                await pushNotifier.SendToUserAsync(
                    reg.UserId,
                    ticketPush,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to send ticket push for registration {RegistrationId}", reg.Id);
            }
        }

        return RegistrationDtoMapper.ToDto(reg, race, distance);
    }
}

public sealed record RejectRegistrationCommand(Guid RegistrationId, string Reason) : IRequest<RegistrationDto>;

public sealed class RejectRegistrationCommandValidator : AbstractValidator<RejectRegistrationCommand>
{
    public RejectRegistrationCommandValidator()
        => RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
}

public sealed class RejectRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEmailSender emailSender,
    ILogger<RejectRegistrationCommandHandler> logger,
    IUserPushNotifier? pushNotifier = null,
    IUserNotificationRepository? inbox = null) : IRequestHandler<RejectRegistrationCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(RejectRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");
        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        reg.Reject(request.Reason);
        registrations.Update(reg);
        await eventBus.PublishAsync(
            new RegistrationRejectedIntegrationEvent(reg.Id, reg.EventId, reg.UserId, request.Reason),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(
                RegistrationEmailTemplates.RegistrationRejected(reg, race, request.Reason),
                cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send rejection email for registration {RegistrationId}", reg.Id);
        }

        var rejectPush = EventNotificationTemplates.RegistrationRejectedPush(race, request.Reason);
        await RaceNotificationService.SaveInboxFromPushAsync(inbox, reg.UserId, race.Id, rejectPush, logger, cancellationToken);

        if (pushNotifier is not null)
        {
            try
            {
                await pushNotifier.SendToUserAsync(
                    reg.UserId,
                    rejectPush,
                    cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to send rejection push for registration {RegistrationId}", reg.Id);
            }
        }

        EventDistance? distance = null;
        try { distance = race.GetDistance(reg.DistanceId); } catch { /* ignore */ }
        return RegistrationDtoMapper.ToDto(reg, race, distance);
    }
}

public sealed record ResubmitRejectedRegistrationCommand(
    Guid RegistrationId,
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
    string? Medication = null) : IRequest<RegistrationDto>;

public sealed class ResubmitRejectedRegistrationCommandValidator
    : AbstractValidator<ResubmitRejectedRegistrationCommand>
{
    public ResubmitRejectedRegistrationCommandValidator()
    {
        RuleFor(x => x.RegistrationId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(100);
        RuleFor(x => x.Phone).NotEmpty().MaximumLength(20).VietnamPhone();
        RuleFor(x => x.DateOfBirth).DateOfBirth();
        RuleFor(x => x.Gender).MaximumLength(20).OptionalGenderLabel();
        RuleFor(x => x.IdNumber).MaximumLength(30).OptionalIdNumberFormat();
        RuleFor(x => x.HeightCm).OptionalHeightCm();
        RuleFor(x => x.WeightKg).OptionalWeightKg();
        RuleFor(x => x.BloodType).MaximumLength(10).OptionalBloodType();
        RuleFor(x => x.EmergencyName).MaximumLength(100);
        RuleFor(x => x.EmergencyPhone).MaximumLength(20).OptionalVietnamPhone();
        RuleFor(x => x.ShirtType).MaximumLength(50);
        RuleFor(x => x.ShirtSize).MaximumLength(20);
        RuleFor(x => x.ShirtColor).MaximumLength(50);
        RuleFor(x => x.BibName).MaximumLength(EventRegistration.BibNameMaxLength)
            .WithMessage($"Tên trên BIB tối đa {EventRegistration.BibNameMaxLength} ký tự.");
        RuleFor(x => x.MedicalCodes).Must(MedicalEligibility.IsEligible)
            .WithMessage(MedicalEligibility.RefusedMessage);
        RuleFor(x => x.Medication).MaximumLength(EventRegistration.MedicationMaxLength)
            .WithMessage($"Thuốc đặc trị tối đa {EventRegistration.MedicationMaxLength} ký tự.");
        RuleFor(x => x.HealthCertFileName).MaximumLength(200);
        RuleFor(x => x.HealthCertUrl).OptionalHttpUrl();
        RuleFor(x => x.LiabilityAccepted).Equal(true)
            .WithMessage("Cần chấp nhận điều khoản trách nhiệm.");
    }
}

public sealed class ResubmitRejectedRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IEmailSender emailSender,
    ILogger<ResubmitRejectedRegistrationCommandHandler> logger,
    IUserPushNotifier? pushNotifier = null,
    IUserNotificationRepository? inbox = null,
    IUserContactQuery? userContacts = null)
    : IRequestHandler<ResubmitRejectedRegistrationCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(
        ResubmitRejectedRegistrationCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        if ((reg.RunnerUserId != userId || reg.TicketSuspended) && !currentUser.IsAdmin)
        {
            throw new DomainException("Không thể sửa đăng ký của người khác.");
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        race.EnsureAcceptsRegistration();

        if (reg.RunnerUserId == userId && (!reg.IsProxy || reg.RequiresTicketClaim))
        {
            await AccountIdNumberGuard.EnsureAsync(userContacts, userId, request.IdNumber, cancellationToken);
        }

        var shirtSize = EventShirtSizes.Resolve(race, request.ShirtSize, reg.ShirtSize);
        var medicalJson = JsonSerializer.Serialize(request.MedicalCodes ?? Array.Empty<string>());
        reg.UpdateProfileAndResubmit(
            request.FullName,
            request.Email,
            request.Phone,
            request.DateOfBirth,
            request.Gender,
            request.IdNumber,
            request.HeightCm,
            request.WeightKg,
            request.BloodType,
            request.EmergencyName,
            request.EmergencyPhone,
            request.ShirtType,
            shirtSize,
            request.ShirtColor,
            medicalJson,
            request.HealthCertFileName,
            request.HealthCertUrl,
            request.LiabilityAccepted,
            request.BibName,
            request.Medication);

        registrations.Update(reg);

        EventDistance? distance = null;
        try { distance = race.GetDistance(reg.DistanceId); } catch { /* ignore */ }

        if (distance is not null)
        {
            await RegistrationAutoApproval.TryConfirmAsync(
                reg, race, distance, registrations, eventBus, emailSender, logger, cancellationToken, pushNotifier, inbox);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RegistrationDtoMapper.ToDto(reg, race, distance);
    }
}

public sealed record CancelUnpaidRegistrationCommand(Guid RegistrationId) : IRequest<RegistrationDto>;

public sealed class CancelUnpaidRegistrationCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CancelUnpaidRegistrationCommand, RegistrationDto>
{
    public async Task<RegistrationDto> Handle(CancelUnpaidRegistrationCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var reg = await registrations.GetByIdAsync(request.RegistrationId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy đăng ký.");

        if (reg.UserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không thể hủy đăng ký của người khác.");
        }

        if (reg.GroupId is not null)
        {
            throw new DomainException("Đăng ký này thuộc đơn nhóm. Hãy hủy cả nhóm ở trang thanh toán nhóm.");
        }

        var race = await events.GetByIdWithDetailsAsync(reg.EventId, cancellationToken);
        EventDistance? distance = null;
        if (race is not null)
        {
            try
            {
                distance = race.GetDistance(reg.DistanceId);
                RegistrationSlotHold.TryReleaseHeldSlot(reg, distance);
            }
            catch (DomainException)
            {
                if (reg.HasSlotHold)
                {
                    await events.ReleaseDistanceSlotAsync(reg.DistanceId, cancellationToken);
                    reg.ClearSlotHold();
                }
            }
        }
        else if (reg.HasSlotHold)
        {
            await events.ReleaseDistanceSlotAsync(reg.DistanceId, cancellationToken);
            reg.ClearSlotHold();
        }

        reg.CancelUnpaid();
        registrations.Update(reg);
        if (race is not null)
        {
            events.Update(race);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RegistrationDtoMapper.ToDto(reg, race, distance);
    }
}
