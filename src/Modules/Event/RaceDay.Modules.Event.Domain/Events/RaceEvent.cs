using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Events;

public sealed class RaceEvent : AggregateRoot
{
    private readonly List<EventDistance> _distances = [];
    private readonly List<EventDocument> _documents = [];

    public Guid OrganizerUserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Tagline { get; private set; }
    public string? BannerImage { get; private set; }
    public string Location { get; private set; } = string.Empty;
    public GeoPoint Coordinates { get; private set; } = new(0, 0);
    public DateOnly EventDate { get; private set; }
    /// <summary>Ngày kết thúc giải (nullable).</summary>
    public DateOnly? EndDate { get; private set; }
    public TimeOnly? StartTime { get; private set; }
    public RaceEventStatus Status { get; private set; } = RaceEventStatus.Draft;
    public OrganizerInfo Organizer { get; private set; } = null!;
    public int TotalRunnersCap { get; private set; }
    public WeatherInfo? Weather { get; private set; }
    public PermitDocument? Permit { get; private set; }
    /// <summary>EventDoc ticketPricing JSON.</summary>
    public string TicketPricingJson { get; private set; } = "{}";
    /// <summary>EventDoc merchandise JSON.</summary>
    public string MerchandiseJson { get; private set; } = "{}";
    /// <summary>Organizer apparel designs and shirt sizes JSON.</summary>
    public string ApparelJson { get; private set; } = "{}";
    /// <summary>EventDoc rules JSON.</summary>
    public string RulesJson { get; private set; } = "{}";
    public string? Description { get; private set; }
    public string? RejectionReason { get; private set; }
    public Guid? PackagePurchaseId { get; private set; }
    public DateTime? PackageExpiresAtUtc { get; private set; }
    /// <summary>Lịch mở ĐK (UTC). Job auto-open khi Approved và now &gt;= OpensAt.</summary>
    public DateTime? RegistrationOpensAtUtc { get; private set; }
    /// <summary>Hạn đăng ký (UTC), tự tính từ ngày thi đấu: xem ResolveRegistrationClosesAtUtc. BTC không nhập.</summary>
    public DateTime? RegistrationClosesAtUtc { get; private set; }
    /// <summary>
    /// Giờ mở nhận race kit — giờ Việt Nam không offset, như EventDate/StartTime. Null (cả hai) = mặc định
    /// 3 giờ trước giờ xuất phát sớm nhất → giờ xuất phát (xem KitPickupPolicy).
    /// </summary>
    public DateTime? KitPickupOpensAt { get; private set; }
    /// <summary>Giờ đóng nhận race kit (giờ Việt Nam).</summary>
    public DateTime? KitPickupClosesAt { get; private set; }
    public string? KitPickupLocation { get; private set; }
    /// <summary>Legacy — không còn dùng để cấp BIB. SoT = dải trên từng EventDistance.</summary>
    public string? BibPrefix { get; private set; }
    /// <summary>Legacy — không còn dùng để cấp BIB.</summary>
    public int? BibRangeStart { get; private set; }
    /// <summary>Legacy — không còn dùng để cấp BIB.</summary>
    public int? BibRangeEnd { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? SubmittedAtUtc { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    /// <summary>Thời điểm BTC huỷ giải (Status = Cancelled).</summary>
    public DateTime? CancelledAtUtc { get; private set; }
    /// <summary>Lý do BTC huỷ giải, gửi kèm email cho VĐV.</summary>
    public string? CancellationReason { get; private set; }

    public IReadOnlyCollection<EventDistance> Distances => _distances.AsReadOnly();
    public IReadOnlyCollection<EventDocument> Documents => _documents.AsReadOnly();
    public int ActiveRunners => _distances.Sum(d => d.RegisteredCount);

    private RaceEvent()
    {
    }

    public static RaceEvent CreateDraft(
        Guid organizerUserId,
        string name,
        string location,
        DateOnly eventDate,
        GeoPoint coordinates,
        OrganizerInfo organizer,
        int totalRunnersCap,
        string? tagline = null,
        TimeOnly? startTime = null,
        string? description = null,
        WeatherInfo? weather = null,
        PermitDocument? permit = null,
        string? ticketPricingJson = null,
        string? merchandiseJson = null,
        string? rulesJson = null,
        string? bannerImage = null)
    {
        if (organizerUserId == Guid.Empty)
        {
            throw new DomainException("OrganizerUserId không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Tên giải không được để trống.");
        }

        if (string.IsNullOrWhiteSpace(location))
        {
            throw new DomainException("Địa điểm không được để trống.");
        }

        if (totalRunnersCap < 0)
        {
            throw new DomainException("Tổng suất VĐV không hợp lệ.");
        }

        var now = DateTime.UtcNow;
        var race = new RaceEvent
        {
            OrganizerUserId = organizerUserId,
            Name = name.Trim(),
            Tagline = tagline?.Trim(),
            BannerImage = string.IsNullOrWhiteSpace(bannerImage) ? null : bannerImage.Trim(),
            Location = location.Trim(),
            Coordinates = coordinates,
            EventDate = eventDate,
            StartTime = startTime,
            Status = RaceEventStatus.Draft,
            Organizer = organizer,
            TotalRunnersCap = totalRunnersCap,
            Weather = weather,
            Permit = permit,
            TicketPricingJson = string.IsNullOrWhiteSpace(ticketPricingJson) ? "{}" : ticketPricingJson,
            MerchandiseJson = string.IsNullOrWhiteSpace(merchandiseJson) ? "{}" : merchandiseJson,
            RulesJson = string.IsNullOrWhiteSpace(rulesJson) ? "{}" : rulesJson,
            Description = description?.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        race.Raise(new RaceEventCreatedDomainEvent(race.Id, race.Name, race.OrganizerUserId));
        return race;
    }

    public void SetBannerImage(string? bannerImage)
    {
        BannerImage = string.IsNullOrWhiteSpace(bannerImage) ? null : bannerImage.Trim();
        Touch();
    }

    public void SetPackageInfo(Guid purchaseId, DateTime expiresAtUtc)
    {
        PackagePurchaseId = purchaseId;
        PackageExpiresAtUtc = expiresAtUtc;
        Touch();
    }

    /// <summary>Validate quyền + sức chứa gói — không đụng collection (dùng khi persist ngoài EF navigation).</summary>
    public void AssertCanReplaceDistances(IReadOnlyList<EventDistance> distances)
    {
        EnsureEditable();
        if (distances.Count == 0)
        {
            throw new DomainException("Cần ít nhất một cự ly.");
        }

        if (PackagePurchaseId.HasValue && TotalRunnersCap > 0)
        {
            var sum = distances.Sum(d => d.Capacity);
            if (sum > TotalRunnersCap)
            {
                throw new DomainException(
                    $"Tổng slot cự ly ({sum}) vượt quy mô gói ({TotalRunnersCap} VĐV).");
            }
        }

        foreach (var distance in distances)
        {
            EnsureDistanceDates(distance);
        }
    }

    /// <summary>
    /// Ngày riêng của cự ly phải nằm trong các ngày của giải, cut-off sau giờ xuất phát ít nhất 30 phút.
    /// Cự ly không đặt ngày riêng thì theo ngày giải nên không cần kiểm tra.
    /// </summary>
    private void EnsureDistanceDates(EventDistance distance)
    {
        if (distance.StartDate is null && distance.EndDate is null)
        {
            return;
        }

        var start = distance.StartsOn(EventDate);
        var end = distance.EndsOn(EventDate);
        var lastDay = StaffSchedule.LastDay(EventDate, EndDate);
        if (start < EventDate || start > lastDay || end > lastDay)
        {
            var days = lastDay == EventDate ? $"{EventDate:dd/MM/yyyy}" : $"{EventDate:dd/MM/yyyy} đến {lastDay:dd/MM/yyyy}";
            throw new DomainException(
                $"Ngày xuất phát và ngày cut-off của cự ly «{distance.Name}» phải nằm trong ngày của giải ({days}). " +
                "Chọn lại ngày của cự ly hoặc sửa ngày giải ở Thông tin cơ bản.");
        }

        if (!EventDistance.IsCutoffValid(distance.StartAt, distance.EndAt, end.DayNumber - start.DayNumber))
        {
            throw new DomainException($"Cự ly «{distance.Name}»: {EventDistance.CutoffTooEarlyMessage}");
        }
    }

    public void ReplaceDistances(IEnumerable<EventDistance> distances)
    {
        var list = distances.ToList();
        AssertCanReplaceDistances(list);

        _distances.Clear();
        foreach (var d in list)
        {
            _distances.Add(d);
        }

        Touch();
    }

    public void SetTicketPricingJson(string? ticketPricingJson)
    {
        EnsureEditable();
        var normalized = string.IsNullOrWhiteSpace(ticketPricingJson) ? "{}" : ticketPricingJson;
        TicketPricingValidator.Validate(
            normalized,
            RegistrationOpensAtUtc,
            RegistrationClosesAtUtc,
            requireRegistrationWindow: normalized != "{}");
        TicketPricingJson = normalized;
        Touch();
    }

    public void SetApparelJson(string apparelJson)
    {
        EnsureEditable();
        ApparelJson = string.IsNullOrWhiteSpace(apparelJson) ? "{}" : apparelJson;
        Touch();
    }

    public void ReplaceDocuments(IEnumerable<EventDocument> documents)
    {
        EnsureEditable();
        _documents.Clear();
        foreach (var doc in documents)
        {
            _documents.Add(doc);
        }

        Touch();
    }

    public void SubmitForApproval()
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status is not (RaceEventStatus.Draft or RaceEventStatus.Rejected))
        {
            throw new DomainException("Chỉ hồ sơ nháp hoặc bị từ chối mới được gửi duyệt.");
        }

        if (_distances.Count == 0)
        {
            throw new DomainException("Cần ít nhất một cự ly trước khi gửi duyệt.");
        }

        EnsureDistanceBibConfigsReady();

        // Gửi duyệt xong là khoá cự ly và BIB, nên phải khớp nhau từ bước này.
        var misfits = _distances.Where(d => d.Capacity > 0 && d.BibRangeSize != d.Capacity).Select(d => d.Name).ToList();
        if (misfits.Count > 0)
        {
            throw new DomainException(
                $"Dải BIB chưa khớp số slot của cự ly: {string.Join(", ", misfits)}. Vào Cấu hình BIB lưu lại trước khi gửi duyệt.");
        }

        foreach (var distance in _distances)
        {
            EnsureDistanceDates(distance);
        }

        // Bắt buộc kể cả khi danh sách documents còn trống (chưa Save docs).
        string[] requiredDocKeys = ["official-letter", "security"];
        var missingKeys = requiredDocKeys
            .Where(key =>
            {
                var doc = _documents.FirstOrDefault(d =>
                    string.Equals(d.DocumentKey, key, StringComparison.OrdinalIgnoreCase));
                return doc is null
                       || (string.IsNullOrWhiteSpace(doc.FileName) && string.IsNullOrWhiteSpace(doc.FileUrl));
            })
            .ToList();
        if (missingKeys.Count > 0)
        {
            throw new DomainException($"Thiếu hồ sơ bắt buộc: {string.Join(", ", missingKeys)}.");
        }

        var missingRequired = _documents
            .Where(d => d.Required && string.IsNullOrWhiteSpace(d.FileName) && string.IsNullOrWhiteSpace(d.FileUrl))
            .ToList();
        if (missingRequired.Count > 0)
        {
            throw new DomainException($"Thiếu hồ sơ bắt buộc: {string.Join(", ", missingRequired.Select(x => x.DocumentKey))}.");
        }

        if (string.IsNullOrWhiteSpace(Location)
            || Location.Contains("Chưa cập nhật", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Cần cập nhật địa điểm thật trước khi gửi duyệt.");
        }

        Status = RaceEventStatus.PendingApproval;
        RejectionReason = null;
        SubmittedAtUtc = DateTime.UtcNow;
        Touch();
        Raise(new RaceEventSubmittedDomainEvent(Id, Name, OrganizerUserId));
    }

    public void Approve()
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status != RaceEventStatus.PendingApproval)
        {
            throw new DomainException("Chỉ giải đang chờ duyệt mới được phê duyệt.");
        }

        Status = RaceEventStatus.Approved;
        RejectionReason = null;
        ReviewedAtUtc = DateTime.UtcNow;
        Organizer.MarkVerified();
        Touch();
        Raise(new RaceEventApprovedDomainEvent(Id, Name, OrganizerUserId));
    }

    public void Reject(string reason)
    {
        if (Status != RaceEventStatus.PendingApproval)
        {
            throw new DomainException("Chỉ giải đang chờ duyệt mới bị từ chối.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("Lý do từ chối không được để trống.");
        }

        Status = RaceEventStatus.Rejected;
        RejectionReason = reason.Trim();
        ReviewedAtUtc = DateTime.UtcNow;
        Touch();
        Raise(new RaceEventRejectedDomainEvent(Id, Name, OrganizerUserId, RejectionReason));
    }

    /// <summary>
    /// Manager đình chỉ giải (vi phạm / sự cố). Sau đó các guard Suspended hiện có chặn mở/nhận đăng ký.
    /// Không xoá đăng ký, thanh toán hay kết quả. Trả về trạng thái trước khi đình chỉ (khôi phục khi gỡ).
    /// </summary>
    public RaceEventStatus SuspendByManager(string reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new DomainException("Lý do đình chỉ không được để trống.");
        }

        if (Status == RaceEventStatus.Suspended)
        {
            throw new DomainException("Giải đã bị đình chỉ.");
        }

        if (Status is not (RaceEventStatus.Approved or RaceEventStatus.RegistrationOpen or RaceEventStatus.Closed
            or RaceEventStatus.InProgress))
        {
            throw new DomainException("Chỉ đình chỉ được giải đã duyệt, đang mở, đã đóng đăng ký hoặc đang chạy.");
        }

        var previous = Status;
        Status = RaceEventStatus.Suspended;
        Touch();
        return previous;
    }

    /// <summary>Gỡ đình chỉ (Manager chấp nhận kháng cáo): khôi phục trạng thái trước khi đình chỉ.</summary>
    public void LiftSuspension(RaceEventStatus restoreTo, DateTime utcNow)
    {
        if (Status != RaceEventStatus.Suspended)
        {
            throw new DomainException("Giải không ở trạng thái bị đình chỉ.");
        }

        if (restoreTo is not (RaceEventStatus.Approved or RaceEventStatus.RegistrationOpen or RaceEventStatus.Closed
            or RaceEventStatus.InProgress))
        {
            throw new DomainException("Trạng thái khôi phục không hợp lệ.");
        }

        if (IsPackageExpired(utcNow))
        {
            throw new DomainException("Gói tổ chức của giải đã hết hạn nên không thể gỡ đình chỉ.");
        }

        Status = restoreTo;
        Touch();
    }

    public const int CancellationReasonMinLength = 10;
    public const int CancellationReasonMaxLength = 1000;

    /// <summary>
    /// BTC huỷ giải, có hiệu lực ngay (không cần admin duyệt). Chỉ khi giải đã duyệt / đang mở / đã đóng đăng ký
    /// và chưa tới giờ mở check-in (<paramref name="checkInOpensAtUtc"/>). Đăng ký + hoàn tiền do luồng gọi xử lý.
    /// </summary>
    public void CancelByOrganizer(string reason, DateTime utcNow, DateTime? checkInOpensAtUtc)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        if (trimmed.Length < CancellationReasonMinLength)
        {
            throw new DomainException($"Lý do huỷ giải cần ít nhất {CancellationReasonMinLength} ký tự.");
        }

        if (trimmed.Length > CancellationReasonMaxLength)
        {
            throw new DomainException($"Lý do huỷ giải tối đa {CancellationReasonMaxLength} ký tự.");
        }

        if (Status == RaceEventStatus.Cancelled)
        {
            throw new DomainException("Giải đã bị huỷ.");
        }

        if (Status is not (RaceEventStatus.Approved or RaceEventStatus.RegistrationOpen or RaceEventStatus.Closed))
        {
            throw new DomainException("Chỉ huỷ được giải đã duyệt, đang mở hoặc đã đóng đăng ký.");
        }

        if (checkInOpensAtUtc.HasValue && utcNow >= checkInOpensAtUtc.Value)
        {
            throw new DomainException("Đã mở check-in nên không thể huỷ giải.");
        }

        Status = RaceEventStatus.Cancelled;
        CancelledAtUtc = utcNow;
        CancellationReason = trimmed;
        Touch();
    }

    public const int KitPickupLocationMaxLength = 300;

    /// <summary>
    /// BTC đặt khung giờ / địa điểm nhận kit chung của giải. Bỏ trống cả hai mốc giờ = dùng mặc định.
    /// Cự ly có khung riêng thì không theo khung này (xem <see cref="SetDistanceCheckInWindow"/>).
    /// </summary>
    public void SetKitPickup(DateTime? opensAt, DateTime? closesAt, string? location)
    {
        EnsureCheckInWindowEditable();
        if (opensAt.HasValue != closesAt.HasValue)
        {
            throw new DomainException("Cần nhập cả giờ mở và giờ đóng nhận kit, hoặc bỏ trống cả hai để dùng mặc định.");
        }

        if (opensAt >= closesAt)
        {
            throw new DomainException("Giờ đóng nhận kit phải sau giờ mở.");
        }

        var trimmed = string.IsNullOrWhiteSpace(location) ? null : location.Trim();
        if (trimmed?.Length > KitPickupLocationMaxLength)
        {
            throw new DomainException($"Địa điểm nhận kit tối đa {KitPickupLocationMaxLength} ký tự.");
        }

        KitPickupOpensAt = opensAt is { } open ? DateTime.SpecifyKind(open, DateTimeKind.Unspecified) : null;
        KitPickupClosesAt = closesAt is { } close ? DateTime.SpecifyKind(close, DateTimeKind.Unspecified) : null;
        KitPickupLocation = trimmed;
        Touch();
    }

    /// <summary>Khung check-in và nhận kit riêng của một cự ly. Bỏ trống cả hai mốc giờ = theo khung chung của giải.</summary>
    public void SetDistanceCheckInWindow(Guid distanceId, DateTime? opensAt, DateTime? closesAt)
    {
        EnsureCheckInWindowEditable();
        GetDistance(distanceId).SetCheckInWindow(opensAt, closesAt);
        Touch();
    }

    /// <summary>«Mở check-in» của giả lập: chỉ cự ly này nhận check-in trong khung vừa đặt, kể cả khi lượt trước đã xuất phát.</summary>
    public void OpenDistanceCheckIn(Guid distanceId, DateTime opensAt, DateTime closesAt)
    {
        EnsureCheckInWindowEditable();
        GetDistance(distanceId).OpenCheckIn(opensAt, closesAt);
        Touch();
    }

    private void EnsureCheckInWindowEditable()
    {
        if (Status is RaceEventStatus.Completed or RaceEventStatus.Cancelled or RaceEventStatus.Suspended)
        {
            throw new DomainException("Giải đã kết thúc, bị huỷ hoặc bị đình chỉ: không sửa được giờ nhận kit.");
        }
    }

    /// <summary>
    /// Ngày giờ xuất phát sớm nhất (giờ Việt Nam): tính theo các cự ly, không cự ly nào có giờ thì ngày giải + StartTime.
    /// Cự ly đã qua ngày mà không chạy (giả lập dời giải sang ngày sau) thì không tính.
    /// </summary>
    public DateTime? EarliestStart
        => EarliestStartOf(EventDate, StartTime, _distances.Select(d => (d.StartDate, d.StartAt)));

    /// <summary>Luật của <see cref="EarliestStart"/> cho truy vấn chỉ đọc vài cột, không nạp cả giải.</summary>
    public static DateTime? EarliestStartOf(
        DateOnly eventDate, TimeOnly? startTime, IEnumerable<(DateOnly? StartDate, TimeOnly? StartAt)> distances)
        => distances
               .Where(d => d.StartAt.HasValue && (d.StartDate ?? eventDate) >= eventDate)
               .Select(d => (DateTime?)(d.StartDate ?? eventDate).ToDateTime(d.StartAt!.Value))
               .Min()
           ?? (startTime is { } time ? eventDate.ToDateTime(time) : null);

    public void OpenRegistration()
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status == RaceEventStatus.RegistrationOpen)
        {
            throw new DomainException("Giải đã mở đăng ký rồi.");
        }

        if (Status is not (RaceEventStatus.Approved or RaceEventStatus.Closed))
        {
            throw new DomainException("Chỉ giải đã duyệt (Approved) hoặc đã đóng ĐK (Closed) mới mở đăng ký. Duyệt admin ≠ tự mở ĐK.");
        }

        if (RegistrationClosesAtUtc.HasValue && DateTime.UtcNow >= RegistrationClosesAtUtc.Value)
        {
            throw new DomainException("Đã qua thời điểm đóng đăng ký.");
        }

        if (_distances.Count == 0)
        {
            throw new DomainException("Cần ít nhất một cự ly trước khi mở đăng ký.");
        }

        EnsureDistanceBibConfigsReady();

        if (string.IsNullOrWhiteSpace(Location)
            || Location.Contains("Chưa cập nhật", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException("Cần cập nhật địa điểm thật trước khi mở đăng ký.");
        }

        if (!_documents.Any(d =>
                string.Equals(d.DocumentKey, "official-letter", StringComparison.OrdinalIgnoreCase)
                && (!string.IsNullOrWhiteSpace(d.FileUrl) || !string.IsNullOrWhiteSpace(d.FileName)))
            || !_documents.Any(d =>
                string.Equals(d.DocumentKey, "security", StringComparison.OrdinalIgnoreCase)
                && (!string.IsNullOrWhiteSpace(d.FileUrl) || !string.IsNullOrWhiteSpace(d.FileName))))
        {
            throw new DomainException("Thiếu hồ sơ bắt buộc (công văn / phương án an ninh) trước khi mở đăng ký.");
        }

        Status = RaceEventStatus.RegistrationOpen;
        Touch();
    }

    public void CloseRegistration()
    {
        if (Status != RaceEventStatus.RegistrationOpen)
        {
            throw new DomainException("Giải hiện không ở trạng thái mở đăng ký.");
        }

        Status = RaceEventStatus.Closed;
        Touch();
    }

    /// <summary>Job: Approved + đã tới OpensAt → mở ĐK (idempotent).</summary>
    public bool TryAutoOpenRegistration(DateTime utcNow)
    {
        if (Status != RaceEventStatus.Approved)
            return false;
        if (!RegistrationOpensAtUtc.HasValue || utcNow < RegistrationOpensAtUtc.Value)
            return false;
        if (IsPackageExpired(utcNow))
            return false;
        if (RegistrationClosesAtUtc.HasValue && utcNow >= RegistrationClosesAtUtc.Value)
            return false;
        if (_distances.Count == 0 || _distances.Any(d => !d.HasBibRange))
            return false;

        Status = RaceEventStatus.RegistrationOpen;
        Touch();
        return true;
    }

    /// <summary>
    /// Job: RegistrationOpen + đã tới ClosesAt → hết đăng ký (idempotent). Hạn mặc định trùng lúc vào ngày thi đấu nên
    /// giải chuyển thẳng sang đang chạy; hạn sớm hơn (giải cũ tự đặt ngày đóng) chỉ chuyển sang đã đóng đăng ký.
    /// </summary>
    public bool TryAutoCloseRegistration(DateTime utcNow)
    {
        if (Status != RaceEventStatus.RegistrationOpen)
            return false;
        if (!RegistrationClosesAtUtc.HasValue || utcNow < RegistrationClosesAtUtc.Value)
            return false;

        Status = IsWithinRaceDays(utcNow) ? RaceEventStatus.InProgress : RaceEventStatus.Closed;
        Touch();
        return true;
    }

    /// <summary>Hạn đăng ký mặc định: 23:59:59 (giờ Việt Nam) của ngày liền trước ngày thi đấu.</summary>
    public static DateTime DefaultRegistrationClosesAtUtc(DateOnly eventDate)
        => VietnamMidnightUtc(eventDate).AddSeconds(-1);

    /// <summary>
    /// Hạn đăng ký của giải nếu ngày thi đấu là <paramref name="eventDate"/>: mặc định 23:59:59 ngày liền trước,
    /// hoặc lúc hết hạn gói nếu gói hết hạn sớm hơn.
    /// </summary>
    public DateTime ResolveRegistrationClosesAtUtc(DateOnly eventDate)
    {
        var closes = DefaultRegistrationClosesAtUtc(eventDate);
        return PackageExpiresAtUtc is { } expires && expires < closes ? expires : closes;
    }

    /// <summary>
    /// BTC chỉ chọn thời điểm mở đăng ký. Thời điểm đóng luôn tính từ ngày thi đấu
    /// (<see cref="ResolveRegistrationClosesAtUtc"/>), nên gọi lại hàm này mỗi khi đổi ngày thi đấu.
    /// </summary>
    public void SetRegistrationOpensAt(DateTime? opensAtUtc)
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status is not (RaceEventStatus.Draft or RaceEventStatus.Rejected))
        {
            throw new DomainException(
                "Chỉ có thể chỉnh sửa thời gian mở đăng ký khi giải ở trạng thái nháp hoặc bị từ chối. " +
                "Sau khi gửi duyệt hoặc đã mở bán, hãy dùng nút Mở/Đóng đăng ký thủ công nếu cần.");
        }

        DateTime? normOpen = opensAtUtc is { } o
            ? (o.Kind == DateTimeKind.Utc ? o : o.Kind == DateTimeKind.Local ? o.ToUniversalTime() : DateTime.SpecifyKind(o, DateTimeKind.Utc))
            : null;
        DateTime? normClose = normOpen.HasValue ? ResolveRegistrationClosesAtUtc(EventDate) : null;

        if (normOpen.HasValue)
        {
            var openDateVn = DateOnly.FromDateTime(TicketPricingValidator.ToVietnamLocal(normOpen.Value));
            if (openDateVn >= EventDate)
            {
                throw new DomainException("Thời điểm mở đăng ký phải trước ngày tổ chức giải.");
            }

            if (normClose!.Value <= normOpen.Value)
            {
                throw new DomainException("Thời điểm mở đăng ký phải trước hạn gói tổ chức.");
            }
        }

        // BTC chọn lại ngày mở đăng ký → xóa ngày áp dụng của các loại vé để nhập lại theo lịch mới
        // (tránh kẹt: ngày vé cũ nằm ngoài lịch mới khiến không lưu được lịch, cũng không chọn được ngày vé).
        var openDateChanged = RegistrationOpensAtUtc.HasValue
            && normOpen.HasValue
            && DateOnly.FromDateTime(TicketPricingValidator.ToVietnamLocal(RegistrationOpensAtUtc.Value))
               != DateOnly.FromDateTime(TicketPricingValidator.ToVietnamLocal(normOpen.Value));
        var clearedPricing = openDateChanged
            ? TicketPricingValidator.ClearPricingDates(TicketPricingJson)
            : null;

        if (clearedPricing is not null)
        {
            TicketPricingJson = clearedPricing;
        }
        else
        {
            TicketPricingValidator.Validate(
                TicketPricingJson,
                normOpen,
                normClose,
                requireRegistrationWindow: false);
        }

        RegistrationOpensAtUtc = normOpen;
        RegistrationClosesAtUtc = normClose;
        Touch();
    }

    /// <summary>
    /// Dời ngày giờ xuất phát của một cự ly (giờ Việt Nam, không offset). Dùng cho mô phỏng nên không qua EnsureEditable.
    /// Chỉ cự ly này đổi lịch, cut-off tính lại theo giờ xuất phát mới. Ngày giải là ngày sớm nhất trong cự ly này và các
    /// cự ly đã chạy; ngày kết thúc giải là ngày cut-off muộn nhất của cự ly này và các cự ly có VĐV chưa kết thúc.
    /// </summary>
    public void RescheduleDistanceStart(Guid distanceId, DateOnly startDate, TimeOnly startAt)
    {
        var distance = GetDistance(distanceId);
        // Giải chưa duyệt thì chưa có VĐV: cả giải dời theo, để sửa lại hồ sơ chỉ cần sửa ngày giải.
        var others = IsAwaitingApproval ? [] : _distances.Where(d => d != distance).ToList();
        foreach (var other in others)
        {
            // Đang theo ngày giải thì giữ ngày cũ, nếu không cự ly này xuất phát hoặc hết cut-off theo ngày mới.
            other.KeepStartDate(EventDate);
        }

        EventDate = others
            .Where(d => (d.StartedAtUtc ?? d.FinishedAtUtc) is not null)
            .Select(d => d.StartsOn(EventDate))
            .Append(startDate)
            .Min();
        distance.RescheduleStart(startDate == EventDate ? null : startDate, startAt);
        EndDate = others.Where(d => d.FinishedAtUtc is null && d.RegisteredCount > 0).Append(distance).Max(d => d.EndsOn(EventDate));
        // Giờ xuất phát của giải = giờ xuất phát sớm nhất của các cự ly, để race_events.StartTime không còn null / lệch.
        StartTime = EarliestStart is { } earliest ? TimeOnly.FromDateTime(earliest) : null;
        Touch();
    }

    /// <summary>
    /// BTC bấm «Xuất phát = bây giờ»: cự ly không nhận check-in từ <paramref name="utcNow"/>. Giải chưa duyệt thì đây chỉ là
    /// chạy thử, không ghi mốc để ngày đua thật vẫn check-in được.
    /// </summary>
    public void MarkDistanceStarted(Guid distanceId, DateTime utcNow)
    {
        if (IsAwaitingApproval)
        {
            return;
        }

        GetDistance(distanceId).MarkStarted(utcNow);
        Touch();
    }

    private bool IsAwaitingApproval
        => Status is RaceEventStatus.Draft or RaceEventStatus.Rejected or RaceEventStatus.PendingApproval;

    /// <summary>
    /// Mở check-in hoặc bắt đầu chạy giả lập: đóng đăng ký (RegistrationOpen → Closed). Khi đã tới ngày thi đấu thì
    /// kéo mốc đóng ĐK còn ở tương lai về <paramref name="utcNow"/>; giải chưa tới ngày giữ hạn cũ để còn mở lại được.
    /// Trạng thái khác giữ nguyên. Trả về true khi đã đóng.
    /// </summary>
    public bool CloseRegistrationForRaceDay(DateTime utcNow)
    {
        if (Status != RaceEventStatus.RegistrationOpen)
        {
            return false;
        }

        Status = RaceEventStatus.Closed;
        if (utcNow >= VietnamMidnightUtc(EventDate)
            && (!RegistrationClosesAtUtc.HasValue || RegistrationClosesAtUtc.Value > utcNow))
        {
            RegistrationClosesAtUtc = utcNow;
        }

        Touch();
        return true;
    }

    /// <summary>
    /// Đã đóng đăng ký + tới giờ xuất phát sớm nhất → đang chạy (idempotent). Giải đã qua ngày kết thúc thì bỏ qua,
    /// để giải cũ không bị chuyển ngược thành đang chạy.
    /// </summary>
    public bool TryStartRace(DateTime utcNow)
    {
        if (Status != RaceEventStatus.Closed || !IsWithinRaceDays(utcNow))
            return false;
        if (utcNow < VietnamToUtc(EarliestStart ?? EventDate.ToDateTime(TimeOnly.MinValue)))
            return false;

        Status = RaceEventStatus.InProgress;
        Touch();
        return true;
    }

    /// <summary>
    /// Cự ly đã có kết quả chính thức (ghi kết quả giả lập hoặc công bố) → kết thúc cự ly đó. Khi mọi cự ly có VĐV
    /// (<paramref name="distanceIdsWithRunners"/>) đều đã kết thúc thì giải chuyển sang Completed.
    /// Trả về true khi giải vừa kết thúc.
    /// </summary>
    public bool FinishDistance(Guid distanceId, IReadOnlySet<Guid> distanceIdsWithRunners, DateTime utcNow)
    {
        GetDistance(distanceId).MarkFinished(utcNow);
        Touch();

        if (Status is not (RaceEventStatus.Approved or RaceEventStatus.RegistrationOpen
            or RaceEventStatus.Closed or RaceEventStatus.InProgress))
        {
            return false;
        }

        if (_distances.Any(d => d.FinishedAtUtc is null && distanceIdsWithRunners.Contains(d.Id)))
        {
            return false;
        }

        Status = RaceEventStatus.Completed;
        return true;
    }

    /// <summary>Từ hạn đăng ký mặc định (hết ngày liền trước) tới hết ngày kết thúc giải, giờ Việt Nam.</summary>
    private bool IsWithinRaceDays(DateTime utcNow)
        => utcNow >= DefaultRegistrationClosesAtUtc(EventDate)
           && utcNow < VietnamMidnightUtc((EndDate ?? EventDate).AddDays(1));

    /// <summary>00:00 giờ Việt Nam của <paramref name="date"/>, tính theo UTC.</summary>
    private static DateTime VietnamMidnightUtc(DateOnly date) => VietnamToUtc(date.ToDateTime(TimeOnly.MinValue));

    /// <summary>Giờ Việt Nam là UTC+7, không có giờ mùa hè.</summary>
    private static DateTime VietnamToUtc(DateTime local) => DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc);

    public EventDistance GetDistance(Guid distanceId)
        => _distances.FirstOrDefault(d => d.Id == distanceId)
           ?? throw new DomainException("Cự ly không thuộc giải này.");

    /// <summary>Vật phẩm tiếp tế khoá cùng hồ sơ: chỉ sửa khi nháp / bị từ chối.</summary>
    public void AssertCanEditSupplies() => EnsureEditable();

    /// <summary>
    /// Kiểm tra trước khi thay toàn bộ giải thưởng: chỉ sửa khi nháp / bị từ chối, cự ly thuộc giải này,
    /// mỗi (cự ly, giới tính, hạng) một dòng.
    /// </summary>
    public void AssertCanReplacePrizes(IReadOnlyList<EventPrize> prizes)
    {
        EnsureEditable();
        var seen = new HashSet<(Guid, PrizeGender, int)>();
        foreach (var prize in prizes)
        {
            if (prize.EventId != Id)
            {
                throw new DomainException("Giải thưởng không thuộc giải này.");
            }

            var distance = GetDistance(prize.DistanceId);
            if (!seen.Add((prize.DistanceId, prize.Gender, prize.Rank)))
            {
                var gender = prize.Gender == PrizeGender.Male ? "Nam" : "Nữ";
                throw new DomainException($"Cự ly «{distance.Name}» – {gender} có hai dòng Top {prize.Rank}.");
            }
        }

        foreach (var byDistance in prizes.GroupBy(p => p.DistanceId))
        {
            var distanceName = GetDistance(byDistance.Key).Name;

            // Đã có một hạng có tiền thì mọi hạng của cự ly + giới tính đó đều phải có tiền.
            foreach (var byGender in byDistance.GroupBy(p => p.Gender))
            {
                if (!byGender.Any(p => p.Amount > 0))
                {
                    continue;
                }

                var missing = byGender.Where(p => p.Amount <= 0).Select(p => p.Rank).Order().ToList();
                if (missing.Count > 0)
                {
                    var gender = byGender.Key == PrizeGender.Male ? "Nam" : "Nữ";
                    var ranks = string.Join(", ", missing.Select(r => $"Top {r}"));
                    throw new DomainException(
                        $"Cự ly «{distanceName}» – {gender}: {ranks} chưa có tiền thưởng. Đã có hạng có tiền thì mọi hạng đều phải có tiền.");
                }
            }

            // Nam và Nữ cùng số hạng, cùng số tiền ở mỗi hạng.
            var male = byDistance.Where(p => p.Gender == PrizeGender.Male).ToDictionary(p => p.Rank, p => p.Amount);
            var female = byDistance.Where(p => p.Gender == PrizeGender.Female).ToDictionary(p => p.Rank, p => p.Amount);
            foreach (var rank in male.Keys.Union(female.Keys).Order())
            {
                if (!male.TryGetValue(rank, out var maleAmount) || !female.TryGetValue(rank, out var femaleAmount))
                {
                    throw new DomainException(
                        $"Cự ly «{distanceName}»: Top {rank} phải có giải cho cả Nam và Nữ.");
                }

                if (maleAmount != femaleAmount)
                {
                    throw new DomainException(
                        $"Cự ly «{distanceName}»: tiền thưởng Top {rank} của Nam và Nữ phải bằng nhau.");
                }
            }
        }
    }

    public void EnsureAcceptsRegistration()
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status == RaceEventStatus.Suspended)
        {
            throw new DomainException("Giải đã bị khóa vì hết hạn gói tổ chức.");
        }
        if (Status != RaceEventStatus.RegistrationOpen)
        {
            throw new DomainException("Giải chưa mở đăng ký.");
        }
    }

    public bool IsPackageExpired(DateTime utcNow)
        => PackageExpiresAtUtc.HasValue && utcNow >= PackageExpiresAtUtc.Value;

    public void EnsurePackageNotExpired(DateTime utcNow)
    {
        if (IsPackageExpired(utcNow) || Status == RaceEventStatus.Suspended)
        {
            throw new DomainException("Gói tổ chức đã hết hạn. Giải đã bị khóa.");
        }
    }

    /// <summary>Khóa giải khi hết hạn gói (idempotent).</summary>
    public bool TrySuspendForExpiredPackage(DateTime utcNow)
    {
        if (!IsPackageExpired(utcNow))
            return false;
        if (Status is RaceEventStatus.Suspended or RaceEventStatus.Cancelled or RaceEventStatus.Completed)
            return false;

        Status = RaceEventStatus.Suspended;
        Touch();
        return true;
    }

    private void EnsureEditable()
    {
        EnsurePackageNotExpired(DateTime.UtcNow);
        if (Status is not (RaceEventStatus.Draft or RaceEventStatus.Rejected))
        {
            throw new DomainException("Không thể chỉnh sửa giải ở trạng thái hiện tại.");
        }
    }

    public void UpdateDraftProfile(
        string? name,
        string? tagline,
        string? location,
        DateOnly? eventDate,
        TimeOnly? startTime,
        string? description,
        string? bannerImage,
        int? totalRunnersCap,
        OrganizerInfo? organizer,
        string? rulesJson,
        string? ticketPricingJson = null,
        DateOnly? endDate = null,
        bool clearEndDate = false)
    {
        EnsureEditable();

        if (name is not null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new DomainException("Tên giải không được để trống.");
            }

            Name = name.Trim();
        }

        if (tagline is not null) Tagline = tagline.Trim();
        if (location is not null)
        {
            if (string.IsNullOrWhiteSpace(location))
            {
                throw new DomainException("Địa điểm không được để trống.");
            }

            Location = location.Trim();
        }
        if (eventDate.HasValue) EventDate = eventDate.Value;
        if (clearEndDate) EndDate = null;
        else if (endDate.HasValue) EndDate = endDate.Value;
        if (startTime.HasValue) StartTime = startTime.Value;
        if (description is not null) Description = description.Trim();
        if (bannerImage is not null) BannerImage = string.IsNullOrWhiteSpace(bannerImage) ? null : bannerImage.Trim();
        if (totalRunnersCap.HasValue)
        {
            // Quy mô VĐV cả giải = theo gói đã mua — không cho organizer sửa.
            if (PackagePurchaseId.HasValue)
            {
                if (totalRunnersCap.Value != TotalRunnersCap)
                {
                    throw new DomainException(
                        $"Quy mô VĐV ({TotalRunnersCap}) theo gói đăng ký — không thể thay đổi.");
                }
            }
            else
            {
                if (totalRunnersCap.Value < 0)
                {
                    throw new DomainException("Tổng suất VĐV không hợp lệ.");
                }

                TotalRunnersCap = totalRunnersCap.Value;
            }
        }
        if (organizer is not null) Organizer = organizer;
        if (rulesJson is not null) RulesJson = string.IsNullOrWhiteSpace(rulesJson) ? "{}" : rulesJson;
        if (ticketPricingJson is not null)
            TicketPricingJson = string.IsNullOrWhiteSpace(ticketPricingJson) ? "{}" : ticketPricingJson;

        Touch();
    }

    /// <summary>
    /// Legacy API cấp giải — đã ngưng. Dùng PUT bib-configs theo từng cự ly.
    /// </summary>
    public void SetBibConfig(string? prefix, int? rangeStart, int? rangeEnd)
    {
        _ = prefix;
        _ = rangeStart;
        _ = rangeEnd;
        throw new DomainException(
            "BIB không còn cấu hình theo cả giải. Hãy setup dải BIB theo từng cự ly (trang Cấu hình BIB).");
    }

    /// <summary>
    /// Dải BIB đi theo số slot khi BTC sửa cự ly: giữ prefix và số bắt đầu đã đặt, dải đứng trước dài ra thì dải sau lùi lại.
    /// Không đủ chỗ tới 9999 thì xếp liền nhau từ 0001; dải nào vẫn không đủ chỗ thì bỏ trống để BTC cấu hình lại.
    /// </summary>
    public static void FitBibRanges(IEnumerable<(EventDistance Distance, string? Prefix, int RangeStart)> saved)
    {
        var ordered = saved.OrderBy(x => x.RangeStart).ToList();
        var last = 0;
        foreach (var (distance, _, start) in ordered)
        {
            last = Math.Max(start, last + 1) + distance.Capacity - 1;
        }

        var keepStarts = last <= MaxBibNumber;
        last = 0;
        foreach (var (distance, prefix, start) in ordered)
        {
            var from = keepStarts ? Math.Max(start, last + 1) : last + 1;
            var to = from + distance.Capacity - 1;
            if (to < from || to > MaxBibNumber)
            {
                distance.RestoreBibConfig(null, null, null);
                continue;
            }

            distance.SetBibConfig(prefix, from, to);
            last = to;
        }
    }

    private const int MaxBibNumber = 9999;

    /// <summary>
    /// Ghi dải BIB theo từng cự ly — validate toàn bộ rồi mới apply (fail-safe).
    /// Chỉ khi giải còn nháp hoặc bị từ chối: gửi duyệt xong là khoá như các phần khác của hồ sơ.
    /// </summary>
    public void ApplyDistanceBibConfigs(
        IReadOnlyList<(Guid DistanceId, string? Prefix, int RangeStart, int RangeEnd)> configs)
    {
        EnsureEditable();

        if (_distances.Count == 0)
        {
            throw new DomainException("Chưa có cự ly — hãy thêm cự ly trước khi cấu hình BIB.");
        }

        if (configs.Count == 0)
        {
            throw new DomainException("Cần cấu hình BIB cho ít nhất một cự ly.");
        }

        var byId = _distances.ToDictionary(d => d.Id);
        var seen = new HashSet<Guid>();
        var prepared = new List<(EventDistance Distance, string? Prefix, int Start, int End, int Size, string Name)>();

        foreach (var cfg in configs)
        {
            if (!byId.TryGetValue(cfg.DistanceId, out var distance))
            {
                throw new DomainException("Cự ly không thuộc giải này.");
            }

            if (!seen.Add(cfg.DistanceId))
            {
                throw new DomainException($"Trùng cấu hình BIB cho cự ly «{distance.Name}».");
            }

            // Validate without mutating — mirror SetBibConfig rules against current capacity.
            ValidateBibRangeForDistance(distance, cfg.Prefix, cfg.RangeStart, cfg.RangeEnd, out var normalizedPrefix);
            var size = cfg.RangeEnd - cfg.RangeStart + 1;
            prepared.Add((distance, normalizedPrefix, cfg.RangeStart, cfg.RangeEnd, size, distance.Name));
        }

        if (seen.Count != _distances.Count)
        {
            throw new DomainException(
                "Cần cấu hình BIB cho đủ mọi cự ly của giải rồi mới lưu.");
        }

        for (var i = 0; i < prepared.Count; i++)
        {
            for (var j = i + 1; j < prepared.Count; j++)
            {
                var a = prepared[i];
                var b = prepared[j];
                if (a.Start <= b.End && b.Start <= a.End)
                {
                    throw new DomainException(
                        $"Dải BIB trùng giữa «{a.Name}» ({a.Start:D4}–{a.End:D4}) và «{b.Name}» ({b.Start:D4}–{b.End:D4}).");
                }
            }
        }

        var totalBibSlots = prepared.Sum(x => x.Size);
        if (TotalRunnersCap > 0 && totalBibSlots > TotalRunnersCap)
        {
            throw new DomainException(
                $"Tổng dải BIB ({totalBibSlots}) vượt quy mô giải/gói ({TotalRunnersCap} VĐV).");
        }

        foreach (var p in prepared)
        {
            p.Distance.SetBibConfig(p.Prefix, p.Start, p.End);
        }

        ClearEventLevelBib();
        Touch();
    }

    public void EnsureDistanceBibConfigsReady()
    {
        if (_distances.Count == 0)
        {
            throw new DomainException("Chưa có cự ly.");
        }

        var missing = _distances.Where(d => !d.HasBibRange).Select(d => d.Name).ToList();
        if (missing.Count > 0)
        {
            throw new DomainException(
                $"Chưa cấu hình dải BIB cho cự ly: {string.Join(", ", missing)}. " +
                "Vào Cấu hình BIB sau khi setup cự ly — hệ thống không tự cấp 1001…");
        }
    }

    private static void ValidateBibRangeForDistance(
        EventDistance distance,
        string? prefix,
        int rangeStart,
        int rangeEnd,
        out string? normalizedPrefix)
    {
        normalizedPrefix = null;
        var p = (prefix ?? string.Empty).Trim().ToUpperInvariant();
        if (p.Length > 0)
        {
            if (p.Length > 12)
            {
                throw new DomainException("Prefix BIB tối đa 12 ký tự.");
            }

            if (!System.Text.RegularExpressions.Regex.IsMatch(p, @"^[A-Z0-9]+-?$"))
            {
                throw new DomainException(
                    "Prefix BIB chỉ gồm chữ/số (A–Z, 0–9), có thể kết thúc bằng '-'.");
            }

            normalizedPrefix = p;
        }

        if (rangeStart < 1 || rangeEnd < 1)
        {
            throw new DomainException("Dải BIB không được là số 0 — dùng 0001–9999.");
        }

        if (rangeStart > 9999 || rangeEnd > 9999)
        {
            throw new DomainException("Số BIB tối đa 4 chữ số (0001–9999).");
        }

        if (rangeEnd < rangeStart)
        {
            throw new DomainException("Đến số phải ≥ từ số.");
        }

        var size = rangeEnd - rangeStart + 1;
        if (distance.Capacity > 0 && size != distance.Capacity)
        {
            throw new DomainException(
                size > distance.Capacity
                    ? $"Dải BIB cự ly «{distance.Name}» có {size} số — vượt sức chứa {distance.Capacity}."
                    : $"Dải BIB cự ly «{distance.Name}» chỉ có {size} số nhưng sức chứa là {distance.Capacity}.");
        }
    }

    private void ClearEventLevelBib()
    {
        BibPrefix = null;
        BibRangeStart = null;
        BibRangeEnd = null;
    }

    private void Touch() => UpdatedAtUtc = DateTime.UtcNow;
}
