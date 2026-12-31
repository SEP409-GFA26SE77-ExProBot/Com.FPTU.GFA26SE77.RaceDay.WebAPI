using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.Domain.Registrations;

public sealed class EventRegistration : AggregateRoot
{
    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid UserId { get; private set; }
    public RegistrationStatus Status { get; private set; } = RegistrationStatus.PendingPayment;
    public RaceStatus RaceStatus { get; private set; } = RaceStatus.NotStarted;
    public string FullName { get; private set; } = string.Empty;
    public string Email { get; private set; } = string.Empty;
    public string Phone { get; private set; } = string.Empty;
    public DateOnly? DateOfBirth { get; private set; }
    public string? Gender { get; private set; }
    public string? IdNumber { get; private set; }
    /// <summary>CCCD/giấy tờ đã chuẩn hoá (<see cref="RunnerIdNumber.Normalize"/>) — khoá «1 người 1 cự ly / giải».</summary>
    public string? IdNumberNormalized { get; private set; }
    /// <summary>Nhóm đăng ký (đăng ký nhiều người 1 lần); null với đơn lẻ.</summary>
    public Guid? GroupId { get; private set; }
    /// <summary>
    /// Đăng ký hộ: VĐV không phải chủ tài khoản <see cref="UserId"/> (người được đăng ký hộ không cần tài khoản,
    /// định danh bằng CCCD). UserId vẫn là tài khoản chủ nhóm — người quản lý vé.
    /// </summary>
    public bool IsProxy { get; private set; }
    public bool RequiresTicketClaim { get; private set; }
    public Guid? ParticipantUserId { get; private set; }
    public DateTime? ClaimedAtUtc { get; private set; }
    public string? RecipientEmailNormalized { get; private set; }
    public Guid? TicketRevision { get; private set; }
    public DateTime? ClaimExpiresAtUtc { get; private set; }
    public DateTime? ClaimQueuedAtUtc { get; private set; }
    public DateTime? ClaimSentAtUtc { get; private set; }
    public DateTime? ClaimRetryAtUtc { get; private set; }
    public bool TicketSuspended { get; private set; }
    /// <summary>VĐV bấm «Tôi muốn check-in» lúc nào; null = chưa bấm nên chưa có QR.</summary>
    public DateTime? TicketActivatedAtUtc { get; private set; }

    public Guid? RunnerUserId => RequiresTicketClaim ? ParticipantUserId : UserId;
    public DateTime? AttendanceAtUtc => CheckedInAtUtc;
    public Guid? AttendanceByUserId => CheckedInByUserId;
    public bool CanReceiveTicket => Status is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed;
    public bool IsTicketActivated => TicketActivatedAtUtc.HasValue;
    /// <summary>
    /// QR check-in chỉ dành cho tài khoản chính chủ. Vé đăng ký hộ kiểu cũ nằm trong tài khoản trưởng nhóm nên không có QR:
    /// trưởng nhóm xem được BIB, còn VĐV check-in bằng CCCD/BIB tại quầy.
    /// </summary>
    public bool IsHeldByRunner => RequiresTicketClaim ? ParticipantUserId.HasValue : !IsProxy;
    /// <summary>Vé đã duyệt, có BIB, thuộc tài khoản chính chủ và VĐV chưa bấm «Tôi muốn check-in».</summary>
    public bool CanActivateTicket => !IsTicketActivated && IsHeldByRunner && Status == RegistrationStatus.Confirmed
        && !IsRaceStopped
        && !string.IsNullOrWhiteSpace(BibNumber) && (!RequiresTicketClaim || CanUseClaimedTicket);
    public bool CanUseClaimedTicket => !TicketSuspended && ParticipantUserId.HasValue;

    public void SetRecipientEmail(string email)
    {
        RecipientEmailNormalized = email.Trim().ToLowerInvariant();
        if (RequiresTicketClaim) Email = RecipientEmailNormalized;
    }

    public void RequireTicketClaim(string email)
    {
        RequiresTicketClaim = true;
        SetRecipientEmail(email);
        TicketRevision = Guid.NewGuid();
    }

    public void QueueTicketClaim(DateTime now, DateTime expiresAt)
    {
        if (!RequiresTicketClaim || !CanReceiveTicket || ClaimedAtUtc.HasValue || TicketSuspended || expiresAt <= now)
            throw new DomainException("Không thể gửi lời mời cho vé này.");
        TicketRevision = Guid.NewGuid();
        ClaimQueuedAtUtc = now;
        ClaimExpiresAtUtc = expiresAt;
        ClaimSentAtUtc = null;
        ClaimRetryAtUtc = null;
    }

    public void ClaimTicket(Guid userId, DateTime now)
    {
        if (!RequiresTicketClaim || !CanReceiveTicket || TicketSuspended || ParticipantUserId.HasValue)
            throw new DomainException("Vé không còn khả dụng.");
        ParticipantUserId = userId;
        ClaimedAtUtc = now;
        // Preserve the revision for idempotent acceptance and bind the QR to its owner.
    }

    /// <summary>
    /// VĐV bấm «Tôi muốn check-in» để sinh QR. Ghi một lần, không hoàn tác; gọi lại trả false và giữ mốc đầu tiên.
    /// </summary>
    public bool ActivateTicket(Guid runnerUserId, DateTime now)
    {
        if (runnerUserId == Guid.Empty || runnerUserId != RunnerUserId)
            throw new DomainException("Chỉ chủ vé mới lấy được mã QR check-in.");
        if (!IsHeldByRunner)
            throw new DomainException("Không thể check-in giùm vé đăng ký hộ. VĐV đưa CCCD tại quầy để nhân viên tra cứu.");
        if (TicketSuspended)
            throw new DomainException("Vé đang bị tạm khóa. Vui lòng liên hệ BTC.");
        if (Status != RegistrationStatus.Confirmed || string.IsNullOrWhiteSpace(BibNumber))
            throw new DomainException("Chỉ vé đã duyệt và có số BIB mới lấy được mã QR check-in.");
        if (IsTicketActivated) return false;
        EnsureCanCheckIn();
        TicketActivatedAtUtc = now;
        Touch();
        Record(RegistrationTimelineSteps.TicketActivated, now, runnerUserId);
        return true;
    }

    public void SuspendTicket(Guid actorId, string reason, DateTime now)
    {
        if (!RequiresTicketClaim || !ClaimedAtUtc.HasValue || TicketSuspended)
            throw new DomainException("Chỉ vé đã nhận mới có thể tạm khóa.");
        TicketSuspended = true;
        TicketRevision = Guid.NewGuid();
        Record("ticket_suspended", now, actorId, reason);
    }

    public void ReissueTicket(Guid actorId, string email, string reason, DateTime now, DateTime expiresAt)
    {
        if (!TicketSuspended)
            throw new DomainException("Cần tạm khóa vé và đối chiếu hồ sơ trước khi cấp lại.");
        if (CheckedInAtUtc is DateTime previousPresence)
        {
            Record("ticket_presence_revoked", now, actorId, previousPresence.ToString("O"));
            CheckedInAtUtc = null;
            CheckedInByUserId = null;
        }
        ParticipantUserId = null;
        ClaimedAtUtc = null;
        TicketActivatedAtUtc = null; // người nhận mới phải tự kích hoạt lại
        TicketSuspended = false;
        SetRecipientEmail(email);
        QueueTicketClaim(now, expiresAt);
        Record("ticket_reissued", now, actorId, reason);
    }

    public bool ConfirmPresence(Guid staffId, DateTime now) => CheckIn(staffId, now);

    public void RecordTicketEmailCorrection(Guid actorId, string reason, DateTime now)
        => Record("ticket_email_corrected", now, actorId, reason);
    public int? HeightCm { get; private set; }
    public int? WeightKg { get; private set; }
    public string? BloodType { get; private set; }
    public string? EmergencyName { get; private set; }
    public string? EmergencyPhone { get; private set; }
    public string? ShirtType { get; private set; }
    public string? ShirtSize { get; private set; }
    public string? ShirtColor { get; private set; }
    /// <summary>Tên VĐV muốn in trên BIB (khác số BIB); null = dùng họ tên.</summary>
    public string? BibName { get; private set; }
    public string MedicalCodesJson { get; private set; } = "[]";
    /// <summary>Thuốc đặc trị đang sử dụng do VĐV tự khai; null = đơn cũ hoặc app chưa gửi.</summary>
    public string? Medication { get; private set; }
    public string? HealthCertFileName { get; private set; }
    public string? HealthCertUrl { get; private set; }
    public bool LiabilityAccepted { get; private set; }
    public DateTime? LiabilityAcceptedAtUtc { get; private set; }
    public string? RejectionReason { get; private set; }
    public string? BibNumber { get; private set; }
    /// <summary>Giá chốt lúc tạo ĐK (theo phase lúc đó) — checkout/refund bám snapshot này.</summary>
    public decimal? QuotedAmount { get; private set; }
    public string? QuotedPhaseKey { get; private set; }
    public string? QuotedPhaseName { get; private set; }
    /// <summary>UTC khi staff/organizer quét QR check-in cổng.</summary>
    public DateTime? CheckedInAtUtc { get; private set; }
    public Guid? CheckedInByUserId { get; private set; }
    /// <summary>Người nhận kit hộ (nếu có).</summary>
    public string? KitProxyName { get; private set; }
    /// <summary>CCCD / giấy tờ của người nhận hộ (đã bỏ khoảng trắng, dấu chấm, gạch nối).</summary>
    public string? KitProxyIdNumber { get; private set; }
    /// <summary>Lý do staff phát kit ngoài khung giờ nhận kit; null khi phát trong giờ.</summary>
    public string? KitOutsideWindowReason { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }
    public decimal? ResultSeconds { get; private set; }
    /// <summary>
    /// Giữ chỗ capacity đến thời điểm này (PendingPayment). Null = không còn hold
    /// (đã paid / đã nhả / chưa reserve).
    /// </summary>
    public DateTime? SlotHeldUntilUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }


    /// <summary>
    /// Gun time (or the first start read when that came earlier): marks that the runner joined the race.
    /// Display only — chip time uses <see cref="StartChipAtUtc"/>.
    /// </summary>
    public DateTime? StartedAtUtc { get; private set; }

    /// <summary>First read at a Start-type checkpoint (RFID mat or staff start scan). Chip time = finish − this.</summary>
    public DateTime? StartChipAtUtc { get; private set; }

    /// <summary>Staff confirmed the kit was handed over (separate from the check-in scan).</summary>
    public DateTime? KitCollectedAtUtc { get; private set; }
    public Guid? KitCollectedByUserId { get; private set; }
    public Guid? KitPhotoKey { get; private set; }
    public DateTime? KitPhotoExpiresAtUtc { get; private set; }

    public bool HasKitPhoto(DateTime nowUtc) =>
        KitPhotoKey.HasValue && KitPhotoExpiresAtUtc > nowUtc;

    public void AttachKitPhoto(Guid key, DateTime expiresAtUtc)
    {
        if (!KitCollectedAtUtc.HasValue || KitPhotoKey.HasValue)
            throw new DomainException("Không thể thay đổi ảnh xác nhận nhận kit.");
        KitPhotoKey = key;
        KitPhotoExpiresAtUtc = expiresAtUtc;
    }
    /// <summary>Runner pressed «Chưa nhận kit» after staff confirmed the kit.</summary>
    public DateTime? KitNotReceivedReportedAtUtc { get; private set; }
    public string? KitNotReceivedNote { get; private set; }
    public DateTime? KitSupportResolvedAtUtc { get; private set; }
    public Guid? KitSupportResolvedByUserId { get; private set; }
    public string? KitSupportResolvedByName { get; private set; }
    public string? KitSupportOutcome { get; private set; }
    public string? KitSupportResolutionNote { get; private set; }
    public Guid? KitSupportPhotoKey { get; private set; }
    public DateTime? KitSupportPhotoExpiresAtUtc { get; private set; }

    public void ResolveKitSupport(Guid staffId, string outcome, string? note, DateTime atUtc,
        Guid? photoKey = null, DateTime? photoExpiresAtUtc = null, string? resolvedByName = null)
    {
        if (KitNotReceivedReportedAtUtc is null)
            throw new DomainException("VĐV chưa gửi yêu cầu hỗ trợ kit.");
        if (KitSupportResolvedAtUtc is not null)
            throw new DomainException("Yêu cầu đã được xử lý. Vui lòng làm mới danh sách.", "KIT_SUPPORT_RESOLVED");
        if (outcome is not ("supplemented" or "verified" or "other"))
            throw new DomainException("Kết quả xử lý không hợp lệ.");
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (outcome == "other" && text is null)
            throw new DomainException("Vui lòng ghi rõ kết quả xử lý.");
        if (text?.Length > KitReasonMaxLength)
            throw new DomainException($"Ghi chú tối đa {KitReasonMaxLength} ký tự.");
        if (outcome == "supplemented" && (photoKey is null || photoExpiresAtUtc <= atUtc || photoExpiresAtUtc is null))
            throw new DomainException("Cần chụp ảnh xác nhận trao bổ sung kit.", "KIT_PHOTO_REQUIRED");
        KitSupportOutcome = outcome;
        KitSupportResolutionNote = text;
        KitSupportResolvedAtUtc = atUtc;
        KitSupportResolvedByUserId = staffId;
        KitSupportResolvedByName = resolvedByName;
        KitSupportPhotoKey = photoKey;
        KitSupportPhotoExpiresAtUtc = photoExpiresAtUtc;
        Touch();
        Record(RegistrationTimelineSteps.KitSupportResolved, atUtc, staffId, $"{outcome}: {text}");
    }

    private readonly List<RegistrationTimelineEntry> _pendingTimeline = [];

   
    private EventRegistration()
    {
    }

    public static EventRegistration Create(
        Guid eventId,
        Guid distanceId,
        Guid userId,
        string fullName,
        string email,
        string phone,
        DateOnly? dateOfBirth,
        string? gender,
        string? idNumber,
        int? heightCm,
        int? weightKg,
        string? bloodType,
        string? emergencyName,
        string? emergencyPhone,
        string? shirtType,
        string? shirtSize,
        string? shirtColor,
        string medicalCodesJson,
        string? healthCertFileName,
        string? healthCertUrl,
        bool liabilityAccepted,
        Guid? groupId = null,
        bool isProxy = false,
        string? bibName = null,
        string? medication = null)
    {
        if (eventId == Guid.Empty || distanceId == Guid.Empty || userId == Guid.Empty)
        {
            throw new DomainException("Tham chiếu đăng ký không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("Họ tên không được để trống.");
        }

        if (!liabilityAccepted)
        {
            throw new DomainException("Cần chấp nhận điều khoản trách nhiệm.");
        }

        var now = DateTime.UtcNow;
        var reg = new EventRegistration
        {
            EventId = eventId,
            DistanceId = distanceId,
            UserId = userId,
            Status = RegistrationStatus.PendingPayment,
            FullName = fullName.Trim(),
            Email = email.Trim().ToLowerInvariant(),
            Phone = phone.Trim(),
            DateOfBirth = dateOfBirth,
            Gender = gender?.Trim(),
            IdNumber = idNumber?.Trim(),
            IdNumberNormalized = RunnerIdNumber.Normalize(idNumber),
            GroupId = groupId == Guid.Empty ? null : groupId,
            IsProxy = isProxy,
            HeightCm = heightCm,
            WeightKg = weightKg,
            BloodType = bloodType?.Trim(),
            EmergencyName = emergencyName?.Trim(),
            EmergencyPhone = emergencyPhone?.Trim(),
            ShirtType = shirtType?.Trim(),
            ShirtSize = shirtSize?.Trim(),
            ShirtColor = shirtColor?.Trim(),
            BibName = NormalizeBibName(bibName),
            MedicalCodesJson = string.IsNullOrWhiteSpace(medicalCodesJson) ? "[]" : medicalCodesJson,
            Medication = NormalizeMedication(medication),
            HealthCertFileName = healthCertFileName?.Trim(),
            HealthCertUrl = healthCertUrl?.Trim(),
            LiabilityAccepted = true,
            LiabilityAcceptedAtUtc = now,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        reg.Raise(new RegistrationCreatedDomainEvent(reg.Id, reg.EventId, reg.UserId));
        reg.Record(RegistrationTimelineSteps.Registered, now, userId);
        return reg;
    }

    public const int BibNameMaxLength = 40;
    public const int MedicationMaxLength = 200;

    private static string? NormalizeMedication(string? medication)
    {
        if (string.IsNullOrWhiteSpace(medication)) return null;
        var trimmed = medication.Trim();
        if (trimmed.Length > MedicationMaxLength)
        {
            throw new DomainException($"Thuốc đặc trị tối đa {MedicationMaxLength} ký tự.");
        }
        return trimmed;
    }

    private static string? NormalizeBibName(string? bibName)
    {
        if (string.IsNullOrWhiteSpace(bibName)) return null;
        var trimmed = string.Join(' ', bibName.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (trimmed.Length > BibNameMaxLength)
        {
            throw new DomainException($"Tên trên BIB tối đa {BibNameMaxLength} ký tự.");
        }
        return trimmed;
    }

    public void LockQuotedPrice(decimal amount, string? phaseKey, string? phaseName)
    {
        if (amount < 0)
        {
            throw new DomainException("Giá vé không hợp lệ.");
        }

        QuotedAmount = amount;
        QuotedPhaseKey = string.IsNullOrWhiteSpace(phaseKey) ? null : phaseKey.Trim();
        QuotedPhaseName = string.IsNullOrWhiteSpace(phaseName) ? null : phaseName.Trim();
        Touch();
    }

    public void MarkPaidPendingApproval()
    {
        if (Status != RegistrationStatus.PendingPayment)
        {
            throw new DomainException("Đăng ký không ở trạng thái chờ thanh toán.");
        }

        Status = RegistrationStatus.PendingApproval;
        ClearSlotHold();
        Touch();
        Record(RegistrationTimelineSteps.Paid, DateTime.UtcNow);
    }

    /// <summary>Khôi phục đơn đã hủy hết hạn giữ chỗ khi PayOS báo PAID muộn và còn slot.</summary>
    public void RestoreFromLatePayment()
    {
        if (Status != RegistrationStatus.Cancelled)
        {
            throw new DomainException("Chỉ khôi phục đơn đã hủy do hết giữ chỗ.");
        }

        Status = RegistrationStatus.PendingApproval;
        ClearSlotHold();
        Touch();
        Record(
            RegistrationTimelineSteps.Paid,
            DateTime.UtcNow,
            note: "Thanh toán muộn sau khi hết giữ chỗ — đã khôi phục đơn");
    }

    /// <summary>Ghi nhận mốc thanh toán muộn nhưng không thể khôi phục (hết slot / đã đóng), chuyển chờ hoàn.</summary>
    public void RecordLatePaymentRefundPending(string reason)
    {
        if (Status != RegistrationStatus.Cancelled)
        {
            return;
        }

        Touch();
        Record(RegistrationTimelineSteps.Paid, DateTime.UtcNow, note: reason);
    }

    /// <summary>Đánh dấu đã giữ slot (RegisteredCount đã +1) đến <paramref name="untilUtc"/>.</summary>
    public void ReserveSlotHold(DateTime untilUtc)
    {
        if (Status != RegistrationStatus.PendingPayment)
        {
            throw new DomainException("Chỉ giữ chỗ khi đơn đang chờ thanh toán.");
        }

        if (untilUtc <= DateTime.UtcNow)
        {
            throw new DomainException("Thời hạn giữ chỗ không hợp lệ.");
        }

        SlotHeldUntilUtc = untilUtc;
        Touch();
    }

    public void ClearSlotHold()
    {
        if (SlotHeldUntilUtc is null)
        {
            return;
        }

        SlotHeldUntilUtc = null;
        Touch();
    }

    public bool HasSlotHold => SlotHeldUntilUtc is not null;

    public bool IsSlotHoldActive(DateTime utcNow)
        => SlotHeldUntilUtc is DateTime until && until > utcNow;

    /// <summary>
    /// Có bệnh lý đặc biệt cần BTC duyệt tay.
    /// <c>[]</c>, rỗng, hoặc chỉ <c>none</c> → không bệnh lý → đủ điều kiện auto-approve.
    /// </summary>
    public bool HasSpecialMedicalConditions()
    {
        var raw = (MedicalCodesJson ?? string.Empty).Trim();
        if (raw.Length == 0 || raw == "[]" || raw == "null")
        {
            return false;
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != System.Text.Json.JsonValueKind.Array)
            {
                return !string.Equals(raw, "none", StringComparison.OrdinalIgnoreCase);
            }

            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var code = el.ValueKind == System.Text.Json.JsonValueKind.String
                    ? el.GetString()?.Trim()
                    : el.ToString().Trim();
                if (string.IsNullOrEmpty(code))
                {
                    continue;
                }

                if (!code.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
        catch (System.Text.Json.JsonException)
        {
            return !raw.Equals("none", StringComparison.OrdinalIgnoreCase);
        }
    }

    public void Confirm(string? bibNumber = null)
    {
        if (Status is not (RegistrationStatus.PendingApproval or RegistrationStatus.PendingPayment))
        {
            throw new DomainException("Không thể xác nhận đăng ký ở trạng thái hiện tại.");
        }

        Status = RegistrationStatus.Confirmed;
        BibNumber = bibNumber?.Trim();
        RejectionReason = null;
        Touch();
        Raise(new RegistrationConfirmedDomainEvent(Id, EventId, UserId));
        Record(RegistrationTimelineSteps.Confirmed, DateTime.UtcNow, note: BibNumber is null ? null : $"BIB {BibNumber}");
    }

    public void Reject(string reason)
    {
        if (Status != RegistrationStatus.PendingApproval)
        {
            throw new DomainException("Chỉ đăng ký chờ duyệt mới bị từ chối.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("Lý do từ chối không được để trống.");
        }

        Status = RegistrationStatus.Rejected;
        RejectionReason = reason.Trim();
        Touch();
        Record(RegistrationTimelineSteps.Rejected, DateTime.UtcNow, note: RejectionReason);
    }

    /// <summary>
    /// Legacy: chỉ còn cho đơn Rejected cũ chưa bị auto-cancel sau refund.
    /// Policy hiện tại: reject → hủy slot + hoàn theo ngày → Cancelled (không nộp lại trên đơn cũ).
    /// </summary>
    public void UpdateProfileAndResubmit(
        string fullName,
        string email,
        string phone,
        DateOnly? dateOfBirth,
        string? gender,
        string? idNumber,
        int? heightCm,
        int? weightKg,
        string? bloodType,
        string? emergencyName,
        string? emergencyPhone,
        string? shirtType,
        string? shirtSize,
        string? shirtColor,
        string medicalCodesJson,
        string? healthCertFileName,
        string? healthCertUrl,
        bool liabilityAccepted,
        string? bibName = null,
        string? medication = null)
    {
        if (Status != RegistrationStatus.Rejected)
        {
            throw new DomainException("Chỉ đơn bị từ chối mới được sửa và nộp lại.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("Họ tên không được để trống.");
        }

        if (!liabilityAccepted)
        {
            throw new DomainException("Cần chấp nhận điều khoản trách nhiệm.");
        }

        FullName = fullName.Trim();
        Email = email.Trim().ToLowerInvariant();
        Phone = phone.Trim();
        DateOfBirth = dateOfBirth;
        Gender = gender?.Trim();
        IdNumber = idNumber?.Trim();
        IdNumberNormalized = RunnerIdNumber.Normalize(idNumber);
        HeightCm = heightCm;
        WeightKg = weightKg;
        BloodType = bloodType?.Trim();
        EmergencyName = emergencyName?.Trim();
        EmergencyPhone = emergencyPhone?.Trim();
        ShirtType = shirtType?.Trim();
        ShirtSize = shirtSize?.Trim();
        ShirtColor = shirtColor?.Trim();
        BibName = NormalizeBibName(bibName);
        MedicalCodesJson = string.IsNullOrWhiteSpace(medicalCodesJson) ? "[]" : medicalCodesJson;
        // Form nộp lại chưa có ô này: không gửi thì giữ nội dung đã khai.
        Medication = NormalizeMedication(medication) ?? Medication;
        HealthCertFileName = healthCertFileName?.Trim();
        HealthCertUrl = healthCertUrl?.Trim();
        LiabilityAccepted = true;
        LiabilityAcceptedAtUtc = DateTime.UtcNow;
        RejectionReason = null;
        Status = RegistrationStatus.PendingApproval;
        Touch();
    }

    /// <summary>VĐV gửi lại form cùng cự ly khi đơn cũ còn chờ thanh toán: vé phải mang thông tin vừa nhập, không giữ thông tin cũ.</summary>
    public bool RefreshUnpaidIdentity(string fullName, DateOnly? dateOfBirth, string? gender, string? idNumber)
    {
        if (Status != RegistrationStatus.PendingPayment)
        {
            throw new DomainException("Chỉ cập nhật được đơn đang chờ thanh toán.");
        }

        if (string.IsNullOrWhiteSpace(fullName))
        {
            throw new DomainException("Họ tên không được để trống.");
        }

        var name = fullName.Trim();
        var newGender = gender?.Trim();
        var newIdNumber = idNumber?.Trim();
        if (FullName == name && DateOfBirth == dateOfBirth && Gender == newGender && IdNumber == newIdNumber)
        {
            return false;
        }

        FullName = name;
        DateOfBirth = dateOfBirth;
        Gender = newGender;
        IdNumber = newIdNumber;
        IdNumberNormalized = RunnerIdNumber.Normalize(idNumber);
        Touch();
        return true;
    }

    public void CancelUnpaid()
    {
        if (Status != RegistrationStatus.PendingPayment)
        {
            throw new DomainException("Chỉ hủy được đơn đang chờ thanh toán.");
        }

        Status = RegistrationStatus.Cancelled;
        ClearSlotHold();
        Touch();
        Record(RegistrationTimelineSteps.Cancelled, DateTime.UtcNow, note: "Chưa thanh toán");
    }

    /// <summary>
    /// After paid refund — hủy ĐK, xóa BIB (nhả số cho VĐV khác), slot được cập nhật bởi luồng gọi.
    /// </summary>
    public void MarkCancelledAfterRefund(string note = "Đã hoàn tiền")
    {
        if (Status is RegistrationStatus.Cancelled)
        {
            BibNumber = null;
            Touch();
            return;
        }

        if (Status is not (RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed or RegistrationStatus.Rejected))
        {
            throw new DomainException("Không thể hủy đăng ký đã hoàn ở trạng thái hiện tại.");
        }

        Status = RegistrationStatus.Cancelled;
        BibNumber = null;
        Touch();
        Record(RegistrationTimelineSteps.Cancelled, DateTime.UtcNow, note: note);
    }

    /// <summary>
    /// Check-in cổng/kit. Chỉ Confirmed. Quét lại = idempotent (không đổi timestamp lần đầu).
    /// </summary>
    /// <returns>true nếu vừa check-in lần đầu; false nếu đã check-in trước đó.</returns>
    public const int KitProxyNameMaxLength = 150;
    public const int KitReasonMaxLength = 500;

    public bool CheckIn(Guid staffUserId) => CheckIn(staffUserId, DateTime.UtcNow);

    /// <summary>
    /// Ghi nhận phát BIB/kit một lần. Lần quét sau trả false và giữ nguyên thông tin lần đầu.
    /// </summary>
    /// <param name="proxyName">Người nhận hộ; cần đi kèm <paramref name="proxyIdNumber"/>.</param>
    /// <param name="outsideWindowReason">Lý do khi phát ngoài khung giờ nhận kit.</param>
    public bool CheckIn(Guid staffUserId, DateTime atUtc, string? proxyName = null, string? proxyIdNumber = null,
        string? outsideWindowReason = null)
    {
        var name = string.IsNullOrWhiteSpace(proxyName) ? null : proxyName.Trim();
        var id = string.IsNullOrWhiteSpace(proxyIdNumber) ? null : proxyIdNumber.Trim();
        if ((name is null) != (id is null))
        {
            throw new DomainException("Nhận hộ cần đủ họ tên và số CCCD của người nhận.");
        }

        if (name?.Length > KitProxyNameMaxLength)
        {
            throw new DomainException($"Họ tên người nhận hộ tối đa {KitProxyNameMaxLength} ký tự.");
        }

        var reason = string.IsNullOrWhiteSpace(outsideWindowReason) ? null : outsideWindowReason.Trim();
        if (reason?.Length > KitReasonMaxLength)
        {
            throw new DomainException($"Lý do tối đa {KitReasonMaxLength} ký tự.");
        }

        var firstTime = CheckInCore(staffUserId, atUtc);
        if (firstTime)
        {
            KitProxyName = name;
            KitProxyIdNumber = id;
            KitOutsideWindowReason = reason;
        }

        return firstTime;
    }

    private bool CheckInCore(Guid staffUserId, DateTime atUtc)
    {
        if (RequiresTicketClaim && !CanUseClaimedTicket)
            throw new DomainException("VĐV cần nhận vé hợp lệ trước khi check-in.");

        if (Status != RegistrationStatus.Confirmed)
        {
            throw new DomainException("Chỉ VĐV đã được duyệt (confirmed) mới check-in được.");
        }

        if (string.IsNullOrWhiteSpace(BibNumber))
        {
            throw new DomainException("Đăng ký chưa có số BIB.");
        }

        if (CheckedInAtUtc is not null)
        {
            return false;
        }

        EnsureCanCheckIn();

        if (staffUserId == Guid.Empty)
        {
            throw new DomainException("Thiếu người check-in.");
        }

        CheckedInAtUtc = atUtc.Kind == DateTimeKind.Utc ? atUtc : DateTime.SpecifyKind(atUtc, DateTimeKind.Utc);
        CheckedInByUserId = staffUserId;
        Touch();
        Record(RegistrationTimelineSteps.CheckedIn, CheckedInAtUtc.Value, staffUserId);
        return true;
    }

    /// <summary>
    /// Staff confirm the kit was handed over (after the check-in scan). Recorded once; a second call returns false.
    /// </summary>
    public bool ConfirmKitCollected(Guid staffUserId, DateTime atUtc, string? proxyName = null,
        string? proxyIdNumber = null, string? outsideWindowReason = null)
    {
        if (Status != RegistrationStatus.Confirmed)
        {
            throw new DomainException("Chỉ VĐV đã được duyệt (confirmed) mới nhận kit được.");
        }

        if (CheckedInAtUtc is null)
        {
            throw new DomainException("VĐV chưa check-in. Quét QR hoặc tra CCCD trước khi xác nhận nhận kit.");
        }

        if (staffUserId == Guid.Empty)
        {
            throw new DomainException("Thiếu người xác nhận.");
        }

        if (KitCollectedAtUtc is not null)
        {
            return false;
        }

        if (IsRaceStopped)
        {
            throw new DomainException($"VĐV đã có trạng thái {RaceStatus}, không nhận kit được nữa.", RaceStoppedCode);
        }

        if (RequiresTicketClaim)
        {
            if (!CanUseClaimedTicket) throw new DomainException("VĐV cần nhận vé hợp lệ trước khi nhận kit.");
            proxyName = string.IsNullOrWhiteSpace(proxyName) ? null : proxyName.Trim();
            if ((proxyName is null) != (proxyIdNumber is null) || proxyName?.Length > KitProxyNameMaxLength)
                throw new DomainException("Nhận hộ cần đủ họ tên và số CCCD của người nhận.");
            KitProxyName = proxyName;
            KitProxyIdNumber = proxyIdNumber;
            KitOutsideWindowReason = outsideWindowReason;
        }

        KitCollectedAtUtc = atUtc.Kind == DateTimeKind.Utc ? atUtc : DateTime.SpecifyKind(atUtc, DateTimeKind.Utc);
        KitCollectedByUserId = staffUserId;
        Touch();
        Record(RegistrationTimelineSteps.KitCollected, KitCollectedAtUtc.Value, staffUserId,
            KitProxyName is null ? null : $"Nhận hộ: {KitProxyName}");
        return true;
    }

    /// <summary>Runner may say the kit was not received: once, after staff confirmed the kit and before the race starts.</summary>
    public bool CanReportKitNotReceived =>
        Status == RegistrationStatus.Confirmed
        && KitCollectedAtUtc is not null
        && KitNotReceivedReportedAtUtc is null
        && RaceStatus == RaceStatus.NotStarted;

    public void ReportKitNotReceived(Guid runnerUserId, string? note, DateTime atUtc)
    {
        if (runnerUserId != RunnerUserId)
        {
            throw new DomainException("Chỉ VĐV của đăng ký này mới được báo chưa nhận kit.");
        }

        if (KitNotReceivedReportedAtUtc is not null)
        {
            throw new DomainException("Bạn đã báo chưa nhận kit; BTC đang xử lý.");
        }

        if (!CanReportKitNotReceived)
        {
            throw new DomainException("Chỉ báo được sau khi BTC xác nhận phát kit và trước giờ xuất phát.");
        }

        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text?.Length > KitReasonMaxLength)
        {
            throw new DomainException($"Nội dung tối đa {KitReasonMaxLength} ký tự.");
        }

        KitNotReceivedReportedAtUtc = atUtc.Kind == DateTimeKind.Utc ? atUtc : DateTime.SpecifyKind(atUtc, DateTimeKind.Utc);
        KitNotReceivedNote = text;
        Touch();
        Record(RegistrationTimelineSteps.KitNotReceivedReported, KitNotReceivedReportedAtUtc.Value, runnerUserId, text);
    }

    /// <summary>
    /// Gun time reached: a confirmed runner who collected the kit becomes Running. Marker only
    /// (<see cref="StartedAtUtc"/> = gun time); chip time still waits for the start read.
    /// </summary>
    public bool MarkGunStart(DateTime gunAtUtc)
    {
        if (Status != RegistrationStatus.Confirmed
            || RaceStatus != RaceStatus.NotStarted
            || KitCollectedAtUtc is null
            || RequiresTicketClaim
            || StartedAtUtc is not null)
        {
            return false;
        }

        StartedAtUtc = gunAtUtc.Kind == DateTimeKind.Utc ? gunAtUtc : DateTime.SpecifyKind(gunAtUtc, DateTimeKind.Utc);
        RaceStatus = RaceStatus.Running;
        Touch();
        Record(RegistrationTimelineSteps.Running, StartedAtUtc.Value, note: "Đến giờ xuất phát");
        return true;
    }

    /// <summary>
    /// Ghi nhận finish cho VĐV. Idempotent: quét lại không ghi đè lần đầu.
    /// </summary>
    public bool Finish(DateTime finishedAtUtc, decimal resultSeconds)
    {
        EnsureRaceNotStopped();
        if (Status == RegistrationStatus.Finished)
        {
            return false;
        }

        if (Status != RegistrationStatus.Confirmed)
        {
            throw new DomainException("Chỉ VĐV đã được duyệt (confirmed) mới finish được.");
        }

        if (finishedAtUtc.Kind != DateTimeKind.Utc)
        {
            finishedAtUtc = DateTime.SpecifyKind(finishedAtUtc, DateTimeKind.Utc);
        }

        if (resultSeconds < 0)
        {
            throw new DomainException("Kết quả finish không hợp lệ.");
        }

        FinishedAtUtc = finishedAtUtc;
        ResultSeconds = resultSeconds;
        Status = RegistrationStatus.Finished;
        RaceStatus = RaceStatus.Finished;
        Touch();
        Record(RegistrationTimelineSteps.Finished, finishedAtUtc);
        return true;
    }

    public void SetLeaderboardResult(DateTime startedAtUtc, DateTime finishedAtUtc, decimal resultSeconds)
    {
        if (Status is not (RegistrationStatus.Confirmed or RegistrationStatus.Finished))
        {
            throw new DomainException("Chỉ VĐV đã được duyệt mới có thể có kết quả.");
        }

        if (resultSeconds < 0)
        {
            throw new DomainException("Kết quả finish không hợp lệ.");
        }

        if (finishedAtUtc.Kind != DateTimeKind.Utc)
        {
            finishedAtUtc = DateTime.SpecifyKind(finishedAtUtc, DateTimeKind.Utc);
        }

        StartChipAtUtc = DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc);
        StartedAtUtc ??= StartChipAtUtc;
        FinishedAtUtc = finishedAtUtc;
        ResultSeconds = resultSeconds;
        Status = RegistrationStatus.Finished;
        RaceStatus = RaceStatus.Finished;
        Touch();
        Record(RegistrationTimelineSteps.Finished, finishedAtUtc, note: "Kết quả nhập tay");
    }

    public void RemoveLeaderboardResult()
    {
        if (Status != RegistrationStatus.Finished || !ResultSeconds.HasValue)
        {
            throw new DomainException("VĐV chưa có kết quả trên bảng xếp hạng.");
        }

        FinishedAtUtc = null;
        ResultSeconds = null;
        Status = RegistrationStatus.Confirmed;
        RaceStatus = StartChipAtUtc.HasValue || StartedAtUtc.HasValue ? RaceStatus.Running : RaceStatus.NotStarted;
        Touch();
        Record(RegistrationTimelineSteps.ResultRemoved, DateTime.UtcNow);
    }

    public bool Start(DateTime startedAtUtc)
    {
        EnsureRaceNotStopped();
        if (Status is not (RegistrationStatus.Confirmed or RegistrationStatus.Finished))
        {
            throw new DomainException("Chỉ VĐV confirmed mới có thể ghi nhận xuất phát.");
        }

        // Đã quét start trước đó rồi thì bỏ qua
        if (StartChipAtUtc.HasValue)
        {
            return false;
        }

        if (RaceStatus == RaceStatus.Finished)
        {
            throw new DomainException("Không thể ghi nhận xuất phát sau khi VĐV đã hoàn thành.");
        }

        if (startedAtUtc.Kind != DateTimeKind.Utc)
        {
            startedAtUtc = DateTime.SpecifyKind(startedAtUtc, DateTimeKind.Utc);
        }

        SetStartChip(startedAtUtc);
        return true;
    }

    /// <summary>
    /// Chip start from a Start-type checkpoint (RFID mat or staff scan). Keeps the earliest crossing, so chip time
    /// does not depend on the order reads are uploaded. Ignored after a result exists or for DNS/DNF/DQ.
    /// </summary>
    public bool RecordChipStart(DateTime crossedAtUtc)
    {
        if (Status != RegistrationStatus.Confirmed
            || RaceStatus is not (RaceStatus.NotStarted or RaceStatus.Running)
            || ResultSeconds.HasValue)
        {
            return false;
        }

        if (crossedAtUtc.Kind != DateTimeKind.Utc)
        {
            crossedAtUtc = DateTime.SpecifyKind(crossedAtUtc, DateTimeKind.Utc);
        }

        if (StartChipAtUtc.HasValue && StartChipAtUtc.Value <= crossedAtUtc)
        {
            return false;
        }

        SetStartChip(crossedAtUtc);
        return true;
    }

    /// <summary>
    /// Finish checkpoint: requires a real chip start and preserves finalized results and DNS/DNF/DQ decisions.
    /// Repeated reads do not replace the first recorded result.
    /// </summary>
    public bool RecordChipFinish(DateTime crossedAtUtc)
    {
        if (Status != RegistrationStatus.Confirmed
            || RaceStatus != RaceStatus.Running
            || ResultSeconds.HasValue
            || StartChipAtUtc is not { } start)
        {
            return false;
        }

        crossedAtUtc = DateTime.SpecifyKind(crossedAtUtc, DateTimeKind.Utc);
        if (crossedAtUtc < start) return false;

        return Finish(crossedAtUtc, ResultTime.RoundBetween(start, crossedAtUtc));
    }

    /// <summary>Start read (RFID or staff): chip start, Running, and the joined marker when the gun job has not run.</summary>
    private void SetStartChip(DateTime atUtc)
    {
        var first = StartChipAtUtc is null;
        StartChipAtUtc = atUtc;
        if (StartedAtUtc is null || StartedAtUtc > atUtc)
        {
            StartedAtUtc = atUtc;
        }
        RaceStatus = RaceStatus.Running;
        Touch();
        Record(RegistrationTimelineSteps.StartChip, atUtc, note: first ? null : "Cập nhật lần đọc sớm hơn");
    }
    public RaceStatusChange ChangeRaceStatus(RaceStatus target, string reason, Guid actorId,
        DateTime nowUtc, DateTime? scheduledStartUtc)
    {
        if (Status is not (RegistrationStatus.Confirmed or RegistrationStatus.Finished))
            throw new DomainException("Chỉ đăng ký đã được duyệt mới được cập nhật trạng thái thi đấu.");
        if (target is not (RaceStatus.DNS or RaceStatus.DNF or RaceStatus.DQ))
            throw new DomainException("Trạng thái phải là dns, dnf hoặc dq.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000)
            throw new DomainException("Lý do bắt buộc và không được vượt quá 1000 ký tự.");
        if (actorId == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc)
            throw new DomainException("Người cập nhật hoặc thời gian cập nhật không hợp lệ.");

        EnsureRaceNotStopped();
        // Running from the gun marker alone (no start read) can still be DNS.
        if (target == RaceStatus.DNS && (RaceStatus is not (RaceStatus.NotStarted or RaceStatus.Running)
            || StartChipAtUtc.HasValue || FinishedAtUtc.HasValue || ResultSeconds.HasValue
            || Status != RegistrationStatus.Confirmed))
            throw new DomainException("Chỉ VĐV chưa qua thảm xuất phát và chưa có kết quả mới được đánh DNS.");
        if (target == RaceStatus.DNS && (scheduledStartUtc is null || nowUtc < scheduledStartUtc))
            throw new DomainException("Chỉ được đánh DNS khi đã đến giờ xuất phát của cự ly/giải.");
        if (target == RaceStatus.DNF && (RaceStatus != RaceStatus.Running
            || FinishedAtUtc.HasValue || Status != RegistrationStatus.Confirmed))
            throw new DomainException("Chỉ VĐV đang chạy, chưa hoàn thành mới được đánh DNF.");

        var change = RaceStatusChange.Create(Id, RaceStatus, target, reason.Trim(), actorId, nowUtc);
        RaceStatus = target;
        UpdatedAtUtc = nowUtc;
        Record(TimelineStepOf(target), nowUtc, actorId, reason.Trim());
        return change;
    }

    /// <summary>Reason written on automatic DNS (no start read within the window after the gun).</summary>
    public const string AutoDnsReason = "Không qua thảm xuất phát sau 5 phút kể từ giờ xuất phát (tự động).";

    /// <summary>
    /// System DNS after the gun: no start read, no finish, still Not started or Running from the gun marker.
    /// The caller checks checkpoint passages. Actor is <see cref="Guid.Empty"/> (system).
    /// </summary>
    public RaceStatusChange? MarkAutoDns(DateTime nowUtc)
    {
        if (Status != RegistrationStatus.Confirmed
            || RaceStatus is not (RaceStatus.NotStarted or RaceStatus.Running)
            || StartChipAtUtc.HasValue || FinishedAtUtc.HasValue || ResultSeconds.HasValue)
        {
            return null;
        }

        var change = RaceStatusChange.Create(Id, RaceStatus, RaceStatus.DNS, AutoDnsReason, Guid.Empty, nowUtc);
        RaceStatus = RaceStatus.DNS;
        UpdatedAtUtc = nowUtc;
        Record(RegistrationTimelineSteps.Dns, nowUtc, note: AutoDnsReason);
        return change;
    }

    /// <summary>Đã duyệt, chưa có kết quả và chưa có quyết định DNS/DNF/DQ: còn treo nếu cự ly kết thúc lúc này.</summary>
    public bool IsAwaitingResult => Status == RegistrationStatus.Confirmed
        && RaceStatus is RaceStatus.NotStarted or RaceStatus.Running
        && !FinishedAtUtc.HasValue && !ResultSeconds.HasValue;

    /// <summary>
    /// System DNF (started) or DNS (never started) when the distance ends without a result for this runner.
    /// The caller checks checkpoint passages. Actor is <see cref="Guid.Empty"/> (system).
    /// </summary>
    public RaceStatusChange? CloseWithoutResult(bool started, string reason, DateTime nowUtc)
    {
        if (!IsAwaitingResult)
        {
            return null;
        }

        var target = started ? RaceStatus.DNF : RaceStatus.DNS;
        var change = RaceStatusChange.Create(Id, RaceStatus, target, reason, Guid.Empty, nowUtc);
        RaceStatus = target;
        UpdatedAtUtc = nowUtc;
        Record(TimelineStepOf(target), nowUtc, note: reason);
        return change;
    }

    private static string TimelineStepOf(RaceStatus status) => status switch
    {
        RaceStatus.DNS => RegistrationTimelineSteps.Dns,
        RaceStatus.DNF => RegistrationTimelineSteps.Dnf,
        _ => RegistrationTimelineSteps.Dq
    };

    public const string RaceStoppedCode = "RACE_STATUS_STOPPED";

    /// <summary>Đã có quyết định DNS/DNF/DQ.</summary>
    public bool IsRaceStopped => RaceStatus is RaceStatus.DNS or RaceStatus.DNF or RaceStatus.DQ;

    /// <summary>VĐV đã DNS/DNF/DQ thì không check-in được nữa, kể cả khi khung giờ check-in còn mở.</summary>
    public void EnsureCanCheckIn()
    {
        if (IsRaceStopped)
            throw new DomainException($"VĐV đã có trạng thái {RaceStatus}, không check-in được nữa.", RaceStoppedCode);
    }

    private void EnsureRaceNotStopped()
    {
        if (IsRaceStopped)
            throw new DomainException("VĐV đã có trạng thái DNS/DNF/DQ; không thể tiếp tục hoặc đổi quyết định.");
    }

    public const string SimulationDecisionBlockedMessage =
        "Đăng ký không còn đủ điều kiện ghi kết quả giả lập.";

    /// <summary>Simulation starts are held in memory, so the persisted registration is still NotStarted.</summary>
    public RaceStatusChange ApplySimulationDecision(RaceStatus target, string reason, Guid actorId,
        DateTime changedAtUtc, Guid runId, string checkpointId)
    {
        if (Status != RegistrationStatus.Confirmed || RaceStatus != RaceStatus.NotStarted
            || StartedAtUtc.HasValue || FinishedAtUtc.HasValue || ResultSeconds.HasValue)
            throw new DomainException(SimulationDecisionBlockedMessage);
        if (target is not (RaceStatus.DNS or RaceStatus.DNF or RaceStatus.DQ)
            || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 1000
            || actorId == Guid.Empty || runId == Guid.Empty || changedAtUtc.Kind != DateTimeKind.Utc
            || string.IsNullOrWhiteSpace(checkpointId) || checkpointId.Length > 120)
            throw new DomainException("Quyết định giả lập không hợp lệ.");
        var change = RaceStatusChange.Create(Id, RaceStatus, target, reason.Trim(), actorId, changedAtUtc);
        change.SetSimulationSource(runId, checkpointId);
        RaceStatus = target;
        UpdatedAtUtc = DateTime.UtcNow;
        return change;
    }

    private void Touch() => UpdatedAtUtc = DateTime.UtcNow;

    private void Record(string step, DateTime atUtc, Guid? actorUserId = null, string? note = null) =>
        _pendingTimeline.Add(RegistrationTimelineEntry.Create(Id, EventId, step, atUtc, actorUserId, note));

    /// <summary>Timeline steps recorded since the last save; the Event DbContext stores and clears them.</summary>
    public IReadOnlyList<RegistrationTimelineEntry> TakePendingTimeline()
    {
        if (_pendingTimeline.Count == 0) return [];
        var items = _pendingTimeline.ToList();
        _pendingTimeline.Clear();
        return items;
    }
}

public sealed record RegistrationCreatedDomainEvent(Guid RegistrationId, Guid RaceEventId, Guid UserId) : DomainEvent;

public sealed record RegistrationConfirmedDomainEvent(Guid RegistrationId, Guid RaceEventId, Guid UserId) : DomainEvent;
