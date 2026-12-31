using System.Text.Json;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

// ─────────────────────────────────────────────────────────────────────────────
// Đăng ký nhóm: chủ tài khoản đăng ký nhiều VĐV một lần, thanh toán 1 lần.
// Người được đăng ký hộ không cần tài khoản — định danh bằng CCCD (IdNumber).
// Mỗi VĐV = 1 EventRegistration (UserId = chủ nhóm, IsProxy = true trừ chính chủ).
// ─────────────────────────────────────────────────────────────────────────────

public sealed record GroupMemberInput(
    Guid DistanceId,
    bool IsSelf,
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
    string? Medication = null,
    string? BibName = null); // tên in trên BIB (khác số BIB)

public sealed record RegistrationGroupDto(
    Guid Id,
    Guid EventId,
    string? EventName,
    string Status,
    int MemberCount,
    decimal TotalAmount,
    string Currency,
    DateTime? SlotHeldUntilUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<RegistrationDto> Members);

public sealed record GroupMemberCheckDto(bool Ok, string? Message);

public static class RegistrationGroupMapper
{
    public static string ToApiStatus(RegistrationGroup group, IReadOnlyList<EventRegistration> members)
    {
        if (group.Status == RegistrationGroupStatus.Paid)
        {
            return "paid";
        }

        if (group.Status == RegistrationGroupStatus.PartiallyRefunded)
        {
            return "partially_refunded";
        }

        if (group.Status == RegistrationGroupStatus.Cancelled
            || (members.Count > 0 && members.All(m => m.Status == RegistrationStatus.Cancelled)))
        {
            return "cancelled";
        }

        return "pending_payment";
    }

    public static RegistrationGroupDto ToDto(
        RegistrationGroup group,
        IReadOnlyList<EventRegistration> members,
        RaceEvent? race)
    {
        var memberDtos = members.Select(m =>
        {
            EventDistance? d = null;
            try { d = race?.GetDistance(m.DistanceId); } catch (DomainException) { /* cự ly đã xoá */ }
            return RegistrationDtoMapper.ToDto(m, race, d, groupSummary: m.RequiresTicketClaim);
        }).ToList();

        var holds = members
            .Where(m => m.Status == RegistrationStatus.PendingPayment && m.SlotHeldUntilUtc is not null)
            .Select(m => m.SlotHeldUntilUtc!.Value)
            .ToList();

        return new RegistrationGroupDto(
            group.Id,
            group.EventId,
            race?.Name,
            ToApiStatus(group, members),
            group.MemberCount,
            group.TotalAmount,
            group.Currency,
            holds.Count == 0 ? null : holds.Min(),
            group.CreatedAtUtc,
            memberDtos);
    }

    public static string MaskIdNumber(string normalized) => PrivacyMask.Text(normalized);
}

// ── Kiểm tra 1 người (FE gọi khi bấm «Tiếp theo») ───────────────────────────

public sealed record CheckGroupMemberQuery(Guid EventId, string? IdNumber, bool IsSelf) : IRequest<GroupMemberCheckDto>;

public sealed class CheckGroupMemberQueryHandler(
    IEventRegistrationRepository registrations,
    ICurrentUserAccessor currentUser,
    IUserContactQuery? userContacts = null) : IRequestHandler<CheckGroupMemberQuery, GroupMemberCheckDto>
{
    public async Task<GroupMemberCheckDto> Handle(CheckGroupMemberQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        // Chính chủ dùng số trong hồ sơ, đã kiểm theo loại giấy tờ. Người khác chưa biết loại nên áp dụng luật chung.
        if (string.IsNullOrWhiteSpace(request.IdNumber) || !(request.IsSelf
                ? InputRules.IsValidOptionalIdNumberFormat(request.IdNumber)
                : InputRules.IsValidOptionalIdNumber(request.IdNumber)))
        {
            return new GroupMemberCheckDto(false, InputValidationExtensions.IdNumberMessage);
        }

        if (request.IsSelf
            && await AccountIdNumberGuard.CheckAsync(userContacts, userId, request.IdNumber, cancellationToken) is { } selfError)
        {
            return new GroupMemberCheckDto(false, selfError);
        }

        if (RunnerIdNumber.Normalize(request.IdNumber) is not { } normalized)
        {
            return new GroupMemberCheckDto(false, "Số CCCD / hộ chiếu không hợp lệ.");
        }

        var now = DateTime.UtcNow;
        var existing = await registrations.ListActiveByEventAndIdNumbersAsync(
            request.EventId, [normalized], cancellationToken);
        var blocking = existing.Where(x => RunnerSiblings.IsHoldingIdNumber(x, now)
                                           // Đơn chờ TT của chính chủ sẽ được thay khi tạo nhóm.
                                           && !(request.IsSelf && !x.IsProxy && x.UserId == userId
                                                && x.Status == RegistrationStatus.PendingPayment));
        // Không trả tên/cự ly của đơn kia — tránh dò thông tin người khác qua CCCD.
        return blocking.Any()
            ? new GroupMemberCheckDto(false, "Số CCCD này đã có đăng ký trên giải. Mỗi người chỉ đăng ký 1 cự ly.")
            : new GroupMemberCheckDto(true, null);
    }
}

// ── Tạo nhóm ─────────────────────────────────────────────────────────────────

public sealed record CreateRegistrationGroupCommand(
    Guid EventId,
    IReadOnlyList<GroupMemberInput> Members,
    bool LiabilityAccepted) : IRequest<RegistrationGroupDto>;

/// <summary>
/// Người được đăng ký hộ có thể đã có tài khoản: web và app để trống các ô bị khóa, server lấy từ hồ sơ khi tạo đơn.
/// Vì vậy ở đây chỉ kiểm dạng của ô có nhập; ô còn thiếu được kiểm sau khi ghép hồ sơ (<see cref="GroupMemberDetails"/>).
/// </summary>
public sealed class GroupMemberInputValidator : AbstractValidator<GroupMemberInput>
{
    public GroupMemberInputValidator()
    {
        RuleFor(x => x.DistanceId).NotEmpty().WithMessage("Thiếu cự ly.");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(100);
        When(x => x.IsSelf, () =>
        {
            RuleFor(x => x.FullName).NotEmpty();
            RuleFor(x => x.Phone).NotEmpty().VietnamPhone();
            RuleFor(x => x.DateOfBirth).NotNull();
            RuleFor(x => x.Gender).NotEmpty();
            RuleFor(x => x.IdNumber).NotEmpty().WithMessage("Cần nhập số CCCD / hộ chiếu.").OptionalIdNumberFormat();
        }).Otherwise(() =>
        {
            RuleFor(x => (string?)x.Phone).OptionalVietnamPhone();
            RuleFor(x => x.IdNumber).OptionalIdNumber();
        });
        RuleFor(x => x.FullName).MaximumLength(100);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.DateOfBirth).DateOfBirth();
        RuleFor(x => x.Gender).MaximumLength(20).OptionalGenderLabel();
        RuleFor(x => x.IdNumber).MaximumLength(30);
        RuleFor(x => x.HeightCm).OptionalHeightCm();
        RuleFor(x => x.WeightKg).OptionalWeightKg();
        RuleFor(x => x.BloodType).NotEmpty().MaximumLength(10).OptionalBloodType();
        RuleFor(x => x.EmergencyName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.EmergencyPhone).NotEmpty().MaximumLength(20).OptionalVietnamPhone();
        RuleFor(x => x.ShirtType).MaximumLength(50);
        RuleFor(x => x.ShirtSize).MaximumLength(20);
        RuleFor(x => x.ShirtColor).MaximumLength(50);
        RuleFor(x => x.MedicalCodes).NotEmpty().WithMessage("Cần khai báo tình trạng sức khoẻ.");
        RuleFor(x => x.MedicalCodes).Must(MedicalEligibility.IsEligible)
            .WithMessage(x => MedicalEligibility.RefusedMemberMessage(x.FullName));
        RuleFor(x => x.Medication).MaximumLength(EventRegistration.MedicationMaxLength)
            .WithMessage($"Thuốc đặc trị tối đa {EventRegistration.MedicationMaxLength} ký tự.");
        RuleFor(x => x.BibName).MaximumLength(EventRegistration.BibNameMaxLength)
            .WithMessage($"Tên trên BIB tối đa {EventRegistration.BibNameMaxLength} ký tự.");
        RuleFor(x => x.HealthCertFileName).MaximumLength(200);
        RuleFor(x => x.HealthCertUrl).OptionalHttpUrl();
    }
}

/// <summary>Ghép hồ sơ của thành viên đã có tài khoản vào đơn nhóm rồi kiểm đủ năm ô của từng người.</summary>
public static class GroupMemberDetails
{
    /// <summary>
    /// Hồ sơ của thành viên luôn thắng giá trị máy khách gửi: trưởng nhóm không sửa được thông tin của người có tài khoản.
    /// Hồ sơ thiếu ô nào thì dùng giá trị trưởng nhóm nhập cho ô đó.
    /// </summary>
    public static async Task<IReadOnlyList<GroupMemberInput>> FillAsync(IReadOnlyList<GroupMemberInput> members, Guid eventId,
        GroupMemberAccounts accounts, CancellationToken cancellationToken)
    {
        var result = new List<GroupMemberInput>(members.Count);
        for (var i = 0; i < members.Count; i++)
        {
            var member = members[i];
            if (member.IsSelf)
            {
                result.Add(member);
                continue;
            }

            var account = await accounts.FindAsync(TicketClaimPolicy.Normalize(member.Email), cancellationToken);
            if (account.Kind == GroupMemberAccountKind.Unavailable)
                throw new DomainException($"Người {i + 1}: không dùng được email này để nhận vé. Hãy nhập email khác.");
            if (account.UserId is { } memberId && await accounts.HoldsTicketAsync(memberId, eventId, cancellationToken))
                throw new DomainException($"Người {i + 1} đã có suất đăng ký trên giải.");
            result.Add(account.Profile is { } profile
                ? member with
                {
                    FullName = profile.FullName ?? member.FullName,
                    Phone = profile.Phone ?? member.Phone,
                    DateOfBirth = profile.DateOfBirth ?? member.DateOfBirth,
                    Gender = profile.Gender ?? member.Gender,
                    IdNumber = profile.IdNumber ?? member.IdNumber
                }
                : member);
        }

        return result;
    }

    public static void EnsureComplete(IReadOnlyList<GroupMemberInput> members)
    {
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            var missing = GroupMemberProfile.MissingOf(m.FullName, m.Gender, m.DateOfBirth, m.Phone, m.IdNumber);
            if (missing.Count > 0)
                throw new DomainException($"Người {i + 1} còn thiếu: {ProfileFields.Labels(missing)}.");
        }
    }
}

public sealed class CreateRegistrationGroupCommandValidator : AbstractValidator<CreateRegistrationGroupCommand>
{
    public CreateRegistrationGroupCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Members).NotNull()
            .Must(m => m is not null && m.Count is >= RegistrationGroup.MinMembers and <= RegistrationGroup.MaxMembers)
            .WithMessage($"Nhóm đăng ký cần từ {RegistrationGroup.MinMembers} đến {RegistrationGroup.MaxMembers} người.");
        RuleForEach(x => x.Members).SetValidator(new GroupMemberInputValidator());
        RuleFor(x => x.LiabilityAccepted).Equal(true)
            .WithMessage("Cần chấp nhận điều khoản trách nhiệm.");
    }
}

public sealed class CreateRegistrationGroupCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IRegistrationGroupRepository groups,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus,
    IConfiguration configuration,
    IUserContactQuery? userContacts = null,
    RaceDay.Modules.Iam.Application.Abstractions.IUserRepository? accounts = null,
    GroupMemberAccounts? memberAccounts = null,
    IProfileCompletenessQuery? profiles = null) : IRequestHandler<CreateRegistrationGroupCommand, RegistrationGroupDto>
{
    public async Task<RegistrationGroupDto> Handle(CreateRegistrationGroupCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập để đăng ký giải.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        race.EnsureAcceptsRegistration();
        await ProfileCompletenessGuard.EnsureAsync(profiles, userId, "đăng ký giải", cancellationToken);

        TicketClaimPolicy.EnsureConfigured(configuration);
        IReadOnlyList<GroupMemberInput> members = request.Members
            .Select(m => m with { ShirtSize = EventShirtSizes.Resolve(race, m.ShirtSize) }).ToList();
        var account = accounts is null ? null : await accounts.GetByIdAsync(userId, cancellationToken);
        if (members.Any(m => m.IsSelf))
        {
            if (account is not { EmailVerified: true })
                throw new DomainException("Bạn cần xác thực email tài khoản trước khi đăng ký.");
            members = members.Select(m => m.IsSelf ? m with { Email = account.Email } : m).ToList();
        }
        var emails = members.Select(m => TicketClaimPolicy.Normalize(m.Email)).ToArray();
        if (emails.Distinct().Count() != emails.Length)
            throw new DomainException("Mỗi VĐV trong nhóm cần một email riêng.");
        if (members.Count(m => m.IsSelf) > 1)
        {
            throw new DomainException("Chỉ một người trong nhóm được đánh dấu là chính bạn.");
        }

        if (account is not null && members.Any(m => !m.IsSelf && TicketClaimPolicy.Normalize(m.Email) == TicketClaimPolicy.Normalize(account.Email)))
        {
            throw new DomainException("Email của bạn chỉ dùng được cho chính bạn. Hãy chọn «Tôi cũng tham gia» để đăng ký cho mình.");
        }

        if (memberAccounts is not null)
        {
            members = await GroupMemberDetails.FillAsync(members, request.EventId, memberAccounts, cancellationToken);
        }

        GroupMemberDetails.EnsureComplete(members);

        // CCCD: bắt buộc, không trùng trong nhóm.
        var ids = members.Select(m => RunnerIdNumber.Normalize(m.IdNumber)
                                      ?? throw new DomainException("Cần nhập số CCCD / hộ chiếu cho từng người."))
            .ToList();
        for (var i = 0; i < ids.Count; i++)
        {
            var dup = ids.FindIndex(i + 1, x => x == ids[i]);
            if (dup >= 0)
            {
                throw new DomainException($"Người {i + 1} và người {dup + 1} trùng số CCCD.");
            }
        }

        // Cự ly hợp lệ + đủ chỗ cho số người chọn.
        foreach (var byDistance in members.GroupBy(m => m.DistanceId))
        {
            var d = race.GetDistance(byDistance.Key);
            var count = byDistance.Count();
            if (d.Capacity > 0 && d.Capacity - d.RegisteredCount < count)
            {
                var left = Math.Max(0, d.Capacity - d.RegisteredCount);
                throw new DomainException($"Cự ly {d.Name} chỉ còn {left} chỗ, nhóm đang chọn {count} người.");
            }
        }

        var now = DateTime.UtcNow;
        var selfIndex = members.ToList().FindIndex(m => m.IsSelf);

        // Chính chủ tham gia: giữ đúng quy tắc của đơn lẻ.
        var ownUnpaid = new List<EventRegistration>();
        if (selfIndex >= 0)
        {
            await AccountIdNumberGuard.EnsureAsync(userContacts, userId, members[selfIndex].IdNumber, cancellationToken);

            var mine = await registrations.ListByUserAsync(userId, cancellationToken);
            if (mine.Any(x => x.EventId == request.EventId && !x.IsProxy && x.Status == RegistrationStatus.Rejected))
            {
                throw new DomainException(
                    "Đơn của bạn bị BTC từ chối đang được hủy/hoàn. Vui lòng đợi vài phút hoặc bỏ chọn «Tôi cũng tham gia».");
            }

            var own = await registrations.ListActiveByUserEventAsync(request.EventId, userId, cancellationToken);
            if (own.Any(x => x.Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed
                                 or RegistrationStatus.Finished))
            {
                throw new DomainException(
                    "Bạn đã có đăng ký trên giải này. Bỏ chọn «Tôi cũng tham gia» để chỉ đăng ký cho người khác.");
            }

            if (own.Any(x => x.GroupId is not null && x.Status == RegistrationStatus.PendingPayment))
            {
                throw new DomainException(PendingGroupGuard.Message);
            }

            ownUnpaid.AddRange(own.Where(x => x.Status == RegistrationStatus.PendingPayment));
        }

        // 1 người 1 cự ly / giải theo CCCD.
        var existing = await registrations.ListActiveByEventAndIdNumbersAsync(request.EventId, ids, cancellationToken);
        foreach (var x in existing)
        {
            if (ownUnpaid.Any(o => o.Id == x.Id) || !RunnerSiblings.IsHoldingIdNumber(x, now))
            {
                continue;
            }

            var who = ids.IndexOf(x.IdNumberNormalized!) + 1;
            throw new DomainException(
                $"Người {who} (CCCD {RegistrationGroupMapper.MaskIdNumber(x.IdNumberNormalized!)}) đã có đăng ký trên giải. Mỗi người chỉ đăng ký 1 cự ly.");
        }

        // Giữ đủ N chỗ hoặc không giữ chỗ nào.
        // Giữ chỗ TRƯỚC khi nhả đơn cũ: lỗi hết chỗ thì đơn cũ còn nguyên (không trừ RegisteredCount mà không lưu hủy).
        await TicketClaimPolicy.EnsureAvailableAsync(registrations, race.Id, emails,
            ownUnpaid.Select(r => r.Id).ToHashSet(), cancellationToken);

        var reserved = new List<Guid>();
        foreach (var m in members)
        {
            if (await events.TryReserveDistanceSlotAsync(m.DistanceId, cancellationToken))
            {
                reserved.Add(m.DistanceId);
                continue;
            }

            foreach (var distanceId in reserved)
            {
                await events.ReleaseDistanceSlotAsync(distanceId, cancellationToken);
            }

            var full = race.GetDistance(m.DistanceId);
            throw new DomainException($"Cự ly {full.Name} vừa hết chỗ. Vui lòng giảm số người hoặc chọn cự ly khác.");
        }

        // Đơn chờ TT cũ (đơn lẻ) của chính chủ → nhả hold + hủy (giống đổi cự ly ở đơn lẻ).
        // Nhả bằng SQL có điều kiện (không trừ trên entity đang track) để không ghi đè các lần giữ chỗ atomic ở trên.
        foreach (var unpaid in ownUnpaid)
        {
            if (unpaid.HasSlotHold && await registrations.TryClaimSlotHoldAsync(unpaid.Id, cancellationToken))
            {
                await events.ReleaseDistanceSlotAsync(unpaid.DistanceId, cancellationToken);
            }

            unpaid.ClearSlotHold();
            unpaid.CancelUnpaid();
            registrations.Update(unpaid);
        }

        race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        var group = RegistrationGroup.Create(request.EventId, userId, members.Count);
        var holdUntil = RegistrationSlotHold.HoldUntilUtc(configuration, now);
        var created = new List<EventRegistration>();
        decimal total = 0;
        string currency = "VND";
        for (var i = 0; i < members.Count; i++)
        {
            var m = members[i];
            var distance = race.GetDistance(m.DistanceId);
            var reg = EventRegistration.Create(
                request.EventId,
                m.DistanceId,
                userId,
                m.FullName,
                m.Email,
                m.Phone,
                m.DateOfBirth,
                m.Gender,
                m.IdNumber,
                m.HeightCm,
                m.WeightKg,
                m.BloodType,
                m.EmergencyName,
                m.EmergencyPhone,
                m.ShirtType,
                m.ShirtSize,
                m.ShirtColor,
                JsonSerializer.Serialize(m.MedicalCodes ?? Array.Empty<string>()),
                m.HealthCertFileName,
                m.HealthCertUrl,
                request.LiabilityAccepted,
                group.Id,
                isProxy: !m.IsSelf,
                bibName: m.BibName,
                medication: m.Medication);

            reg.RequireTicketClaim(emails[i]);

            var quoted = TicketPricingResolver.Resolve(race.TicketPricingJson, distance.Name, distance.Price);
            reg.LockQuotedPrice(quoted.Price, quoted.PhaseKey, quoted.PhaseName);
            reg.ReserveSlotHold(holdUntil);
            total += quoted.Price;
            if (!string.IsNullOrWhiteSpace(distance.Currency))
            {
                currency = distance.Currency;
            }

            created.Add(reg);
        }

        group.SetTotal(total, currency);
        await groups.AddAsync(group, cancellationToken);
        foreach (var reg in created)
        {
            await registrations.AddAsync(reg, cancellationToken);
            await eventBus.PublishAsync(
                new RegistrationCreatedIntegrationEvent(reg.Id, reg.EventId, reg.UserId),
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RegistrationGroupMapper.ToDto(group, created, race);
    }
}

// ── Xem / huỷ nhóm ───────────────────────────────────────────────────────────

public sealed record GetRegistrationGroupQuery(Guid GroupId) : IRequest<RegistrationGroupDto>;

public sealed class GetRegistrationGroupQueryHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IRegistrationGroupRepository groups,
    ICurrentUserAccessor currentUser) : IRequestHandler<GetRegistrationGroupQuery, RegistrationGroupDto>
{
    public async Task<RegistrationGroupDto> Handle(GetRegistrationGroupQuery request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var group = await groups.GetByIdAsync(request.GroupId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhóm đăng ký.");
        if (group.OwnerUserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không có quyền xem nhóm đăng ký này.");
        }

        var members = await registrations.ListByGroupAsync(group.Id, cancellationToken);
        var race = await events.GetByIdWithDetailsAsync(group.EventId, cancellationToken);
        return RegistrationGroupMapper.ToDto(group, members, race);
    }
}

public sealed record CancelRegistrationGroupCommand(Guid GroupId) : IRequest<RegistrationGroupDto>;

public sealed class CancelRegistrationGroupCommandHandler(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IRegistrationGroupRepository groups,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CancelRegistrationGroupCommand, RegistrationGroupDto>
{
    public async Task<RegistrationGroupDto> Handle(CancelRegistrationGroupCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var group = await groups.GetByIdAsync(request.GroupId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy nhóm đăng ký.");
        if (group.OwnerUserId != userId && !currentUser.IsAdmin)
        {
            throw new DomainException("Không có quyền hủy nhóm đăng ký này.");
        }

        var members = await registrations.ListByGroupAsync(group.Id, cancellationToken);
        if (group.IsPaidAny
            || members.Any(m => m.Status is not (RegistrationStatus.PendingPayment or RegistrationStatus.Cancelled)))
        {
            throw new DomainException("Nhóm đã thanh toán, không thể hủy.");
        }

        var race = await events.GetByIdWithDetailsAsync(group.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        foreach (var m in members.Where(x => x.Status == RegistrationStatus.PendingPayment))
        {
            // Nhả slot nguyên tử: chỉ luồng giành được hold mới trừ RegisteredCount
            // (hủy trùng lặp / job hết hạn chạy song song không trừ hai lần).
            if (m.HasSlotHold && await registrations.TryClaimSlotHoldAsync(m.Id, cancellationToken))
            {
                await events.ReleaseDistanceSlotAsync(m.DistanceId, cancellationToken);
            }

            m.ClearSlotHold();
            m.CancelUnpaid();
            registrations.Update(m);
        }

        group.Cancel();
        groups.Update(group);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RegistrationGroupMapper.ToDto(group, members, race);
    }
}
