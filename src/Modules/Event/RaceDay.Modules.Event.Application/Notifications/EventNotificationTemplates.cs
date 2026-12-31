using System.Globalization;
using System.Net;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;

namespace RaceDay.Modules.Event.Application.Notifications;

internal static class EventNotificationTemplates
{
    private static readonly CultureInfo Vi = new("vi-VN");

    public static EmailMessage EventApprovedEmail(RaceEvent race, string toEmail, bool openedNow)
    {
        var statusLabel = openedNow ? "Đã duyệt & Đang mở đăng ký" : "Đã được duyệt (chờ mở cổng ĐK)";
        var scheduleNote = openedNow
            ? "Giải của bạn đã hiển thị công khai và sẵn sàng nhận đăng ký từ VĐV."
            : race.RegistrationOpensAtUtc is { } openUtc
                ? $"Hệ thống sẽ tự động mở cổng đăng ký vào {FormatVn(openUtc)}."
                : "Bạn có thể mở cổng đăng ký trong trang Quản lý giải.";

        var subject = $"[RaceDay] Giải «{race.Name}» đã được duyệt";
        var plain =
            $"""
            RaceDay — Thông báo duyệt giải chạy

            Xin chào {race.Organizer.Name},

            Giải «{race.Name}» đã được Ban quản trị phê duyệt.
            Trạng thái: {statusLabel}
            Ngày thi đấu: {FormatDate(race)}
            Địa điểm: {race.Location}

            {scheduleNote}

            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "DUYỆT SỰ KIỆN",
            headline: "Giải chạy đã được phê duyệt",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(race.Organizer.Name)}</strong>, sự kiện <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã vượt qua khâu kiểm duyệt.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Trạng thái", statusLabel)}
              {Row("Ngày thi đấu", FormatDate(race))}
              {Row("Địa điểm", race.Location)}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0;">{Esc(scheduleNote)}</p>
            """);

        return new EmailMessage(toEmail, subject, html, plain);
    }

    public static PushMessage EventApprovedPush(RaceEvent race, bool openedNow) =>
        new(
            Title: $"Giải «{race.Name}» đã được duyệt",
            Body: openedNow
                ? "Sự kiện đã mở cổng đăng ký công khai cho VĐV."
                : "Ban quản trị đã duyệt giải — kiểm tra lịch mở đăng ký ngay.",
            ClickUrl: $"/organizer/events/{race.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "event_approved",
                ["eventId"] = race.Id.ToString()
            });

    public static EmailMessage EventRejectedEmail(RaceEvent race, string toEmail, string reason)
    {
        var subject = $"[RaceDay] Giải «{race.Name}» chưa được duyệt";
        var plain =
            $"""
            RaceDay — Thông báo duyệt giải chạy

            Xin chào {race.Organizer.Name},

            Giải «{race.Name}» cần chỉnh sửa trước khi được duyệt lại.
            Lý do: {reason}

            Vui lòng cập nhật hồ sơ sự kiện và gửi duyệt lại trên RaceDay.
            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "CẦN BỔ SUNG HỒ SƠ",
            headline: "Giải chạy chưa được phê duyệt",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(race.Organizer.Name)}</strong>, Ban quản trị chưa thể duyệt sự kiện <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong>.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Lý do từ chối", reason)}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0;">Hãy chỉnh sửa thông tin và gửi duyệt lại trong cổng Organizer.</p>
            """);

        return new EmailMessage(toEmail, subject, html, plain);
    }

    public static PushMessage EventRejectedPush(RaceEvent race, string reason) =>
        new(
            Title: $"Giải «{race.Name}» chưa được duyệt",
            Body: $"Lý do: {TrimBody(reason, 110)}",
            ClickUrl: $"/organizer/events/{race.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "event_rejected",
                ["eventId"] = race.Id.ToString()
            });

    public static EmailMessage RegistrationWindowOpenedEmail(RaceEvent race, string toEmail)
    {
        var subject = $"[RaceDay] Cổng đăng ký «{race.Name}» đã tự động mở";
        var closesText = race.RegistrationClosesAtUtc is { } c ? FormatVn(c) : "Theo cấu hình giải";
        var plain =
            $"""
            RaceDay — Mở cổng đăng ký tự động

            Xin chào {race.Organizer.Name},
            Cổng đăng ký giải «{race.Name}» đã tự động mở theo lịch.
            Thời gian đóng dự kiến: {closesText}
            Ngày thi đấu: {FormatDate(race)}
            """;

        var html = Wrap(
            eyebrow: "MỞ ĐĂNG KÝ TỰ ĐỘNG",
            headline: "Cổng đăng ký giải đã mở",
            lead: $"Giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> hiện đã tự động chuyển sang trạng thái mở bán vé cho VĐV.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Đóng ĐK dự kiến", closesText)}
              {Row("Ngày thi đấu", FormatDate(race))}
            </table>
            """);

        return new EmailMessage(toEmail, subject, html, plain);
    }

    public static PushMessage RegistrationWindowOpenedPush(RaceEvent race) =>
        new(
            Title: $"Đã mở đăng ký · {race.Name}",
            Body: "Cổng đăng ký đã tự động mở theo lịch của sự kiện.",
            ClickUrl: $"/organizer/events/{race.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "registration_opened",
                ["eventId"] = race.Id.ToString()
            });

    public static EmailMessage RegistrationWindowClosedEmail(RaceEvent race, string toEmail)
    {
        var subject = $"[RaceDay] Cổng đăng ký «{race.Name}» đã đóng theo lịch";
        var plain =
            $"""
            RaceDay — Đóng cổng đăng ký tự động

            Xin chào {race.Organizer.Name},
            Cổng đăng ký giải «{race.Name}» đã hết hạn mở bán và tự động đóng lại.
            Hãy rà soát danh sách VĐV, cấu hình BIB và lịch nhận Race Kit chuẩn bị cho ngày đua {FormatDate(race)}.
            """;

        var html = Wrap(
            eyebrow: "ĐÓNG ĐĂNG KÝ TỰ ĐỘNG",
            headline: "Cổng đăng ký giải đã đóng",
            lead: $"Cổng đăng ký giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã tự động đóng theo đúng lịch thiết lập.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Ngày thi đấu", FormatDate(race))}
              {Row("Việc tiếp theo", "Kiểm tra danh sách VĐV & chuẩn bị phát Race Kit")}
            </table>
            """);

        return new EmailMessage(toEmail, subject, html, plain);
    }

    public static PushMessage RegistrationWindowClosedPush(RaceEvent race) =>
        new(
            Title: $"Đã đóng đăng ký · {race.Name}",
            Body: "Cổng đăng ký đã kết thúc theo lịch. Vui lòng rà soát danh sách VĐV.",
            ClickUrl: $"/organizer/events/{race.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "registration_closed",
                ["eventId"] = race.Id.ToString()
            });

    public static PushMessage PaymentReceivedPush(RaceEvent race, EventDistance distance) =>
        new(
            Title: $"Thanh toán thành công · {race.Name}",
            Body: $"Đã ghi nhận lệ phí cự ly {distance.Name}. Hồ sơ đang chờ BTC duyệt.",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "payment_received",
                ["eventId"] = race.Id.ToString()
            });

    public static PushMessage TicketConfirmedPush(EventRegistration reg, RaceEvent race, EventDistance distance) =>
        new(
            Title: $"Vé điện tử sẵn sàng · BIB {reg.BibNumber}",
            Body: $"{race.Name} ({distance.Name}) đã duyệt hồ sơ. Khi đến quầy, mở vé và bấm Tôi muốn check-in để hiện mã QR.",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "ticket_confirmed",
                ["eventId"] = race.Id.ToString(),
                ["bib"] = reg.BibNumber ?? string.Empty
            });

    public static PushMessage RegistrationRejectedPush(RaceEvent race, string reason) =>
        new(
            Title: $"Hồ sơ chưa được duyệt · {race.Name}",
            Body: TrimBody(reason, 120),
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "registration_rejected",
                ["eventId"] = race.Id.ToString()
            });

    public static EmailMessage KitPickupReminderEmail(
        RaceEvent race,
        EventRegistration reg,
        EventDistance distance,
        KitPickupWindow window)
    {
        var openText = window.OpensAtUtc is { } o ? FormatVn(o) : "Theo thông báo BTC";
        var closeText = window.ClosesAtUtc is { } c ? FormatVn(c) : "Trước giờ xuất phát";
        var locationText = string.IsNullOrWhiteSpace(window.Location) ? race.Location : window.Location;
        var subject = $"[RaceDay] Nhắc lịch nhận Race Kit · BIB {reg.BibNumber} · {race.Name}";

        var plain =
            $"""
            RaceDay — Thông báo nhận Race Kit

            Xin chào {reg.FullName},
            Đã sắp đến / đang trong thời gian nhận Race Kit cho giải «{race.Name}».

            Số BIB: {reg.BibNumber}
            Cự ly: {distance.Name} ({distance.DistanceKm} km)
            Thời gian nhận Kit: {openText} → {closeText}
            Địa điểm: {locationText}

            Vui lòng mang theo CCCD hoặc hộ chiếu. Tại quầy, mở vé trong «Đăng ký của tôi» và bấm «Tôi muốn check-in»
            để hiện mã QR cho nhân viên quét.
            """;

        var html = Wrap(
            eyebrow: "NHẬN RACE KIT",
            headline: "Sẵn sàng nhận bộ Race Kit của bạn",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã bước vào khung giờ phát Race Kit.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Số BIB", reg.BibNumber ?? "Đã cấp")}
              {Row("Cự ly", $"{distance.Name} ({distance.DistanceKm} km)")}
              {Row("Khung giờ nhận", $"{openText} – {closeText}")}
              {Row("Địa điểm", locationText)}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0;">
              Tại quầy Check-in, mở vé trong mục <strong>Đăng ký của tôi</strong> và bấm <strong>Tôi muốn check-in</strong> để hiện mã QR. Xuất trình mã QR kèm giấy tờ tùy thân để nhận áo, BIB và chip.
            </p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static PushMessage KitPickupReminderPush(RaceEvent race, EventRegistration reg, KitPickupWindow window)
    {
        var openTime = window.OpensAtUtc is { } o
            ? TimeZoneInfo.ConvertTimeFromUtc(o, RaceLocalTime.Zone).ToString("HH:mm dd/MM")
            : "sớm nhất";
        var loc = string.IsNullOrWhiteSpace(window.Location) ? race.Location : window.Location;
        return new PushMessage(
            Title: $"Nhận Race Kit · {race.Name}",
            Body: $"BIB {reg.BibNumber} · Mở từ {openTime} tại {loc}. Mang CCCD, bấm Tôi muốn check-in để hiện QR.",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "kit_pickup",
                ["eventId"] = race.Id.ToString()
            });
    }

    public static EmailMessage DayBeforeRunnerEmail(
        RaceEvent race,
        EventRegistration reg,
        EventDistance distance,
        TimeOnly startTime)
    {
        var startDate = distance.StartsOn(race.EventDate);
        var checkInTime = startTime.AddMinutes(-90).ToString("HH:mm");
        var subject = $"[RaceDay] Ngày mai xuất phát! BIB {reg.BibNumber} · {race.Name}";
        var plain =
            $"""
            RaceDay — Hẹn gặp bạn ngày mai trên đường chạy!

            Xin chào {reg.FullName},
            Giải «{race.Name}» sẽ diễn ra vào ngày mai ({startDate:dd/MM/yyyy}).

            Số BIB: {reg.BibNumber}
            Cự ly: {distance.Name} ({distance.DistanceKm} km)
            Giờ xuất phát cự ly: {startTime:HH:mm}
            Khuyến nghị có mặt trước: {checkInTime}
            Địa điểm: {race.Location}

            Chúc bạn ngủ sớm, chuẩn bị đầy đủ Race Kit và có một cuộc đua bứt phá!
            """;

        var html = Wrap(
            eyebrow: "NHẮC HẸN T-1 NGÀY ĐUA",
            headline: $"Ngày mai xuất phát · BIB {Esc(reg.BibNumber)}",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, chỉ còn chưa đầy 24 giờ nữa là <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> chính thức khởi tranh!",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Số BIB", reg.BibNumber ?? "—")}
              {Row("Cự ly", $"{distance.Name} ({distance.DistanceKm} km)")}
              {Row("Ngày thi đấu", startDate.ToString("dddd, dd/MM/yyyy", Vi))}
              {Row("Giờ xuất phát", $"{startTime:HH:mm} (có mặt trước {checkInTime})")}
              {Row("Địa điểm", race.Location)}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0;">
              Kiểm tra kỹ BIB, chip tính giờ và nghỉ ngơi đầy đủ trước ngày thi đấu nhé!
            </p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static PushMessage DayBeforeRunnerPush(RaceEvent race, EventRegistration reg, TimeOnly startTime) =>
        new(
            Title: $"Ngày mai giải bắt đầu · {race.Name}",
            Body: $"BIB {reg.BibNumber} xuất phát lúc {startTime:HH:mm} tại {race.Location}. Chuẩn bị sẵn sàng nhé!",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "race_day_minus_1",
                ["eventId"] = race.Id.ToString()
            });

    public static EmailMessage DayBeforeOrganizerEmail(RaceEvent race, string toEmail, int confirmedCount)
    {
        var subject = $"[RaceDay BTC] Ngày mai khai mạc «{race.Name}» ({confirmedCount} VĐV đã xác nhận)";
        var startStr = race.EarliestStart?.ToString("HH:mm") ?? "theo lịch cự ly";
        var plain =
            $"""
            RaceDay BTC — Nhắc vận hành trước ngày đua (T-1)

            Xin chào {race.Organizer.Name},
            Giải «{race.Name}» diễn ra vào ngày mai ({race.EventDate:dd/MM/yyyy}, xuất phát từ {startStr}).
            Hiện có {confirmedCount} VĐV đã xác nhận BIB.
            Vui lòng kiểm tra nhân sự check-in, trạm tiếp tế, thiết bị RFID và quầy phát Race Kit.
            """;

        var html = Wrap(
            eyebrow: "NHẮC HẸN BAN TỔ CHỨC (T-1)",
            headline: "Sẵn sàng vận hành giải vào ngày mai",
            lead: $"Giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> sẽ khởi tranh vào ngày mai <strong style=\"color:#0f172a;\">{race.EventDate:dd/MM/yyyy}</strong>.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("VĐV đã xác nhận", $"{confirmedCount} người")}
              {Row("Giờ xuất phát sớm nhất", startStr)}
              {Row("Địa điểm", race.Location)}
            </table>
            """);

        return new EmailMessage(toEmail, subject, html, plain);
    }

    public static PushMessage DayBeforeOrganizerPush(RaceEvent race, int confirmedCount) =>
        new(
            Title: $"Nhắc BTC: Ngày mai giải «{race.Name}» bắt đầu",
            Body: $"Đã xác nhận {confirmedCount} VĐV. Rà soát nhân sự, trạm tiếp tế và Race Kit ngay.",
            ClickUrl: $"/organizer/events/{race.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "organizer_race_minus_1",
                ["eventId"] = race.Id.ToString()
            });

    public static PushMessage PreStartReminderPush(
        RaceEvent race,
        EventRegistration reg,
        EventDistance distance,
        TimeOnly startTime) =>
        new(
            Title: $"Sắp xuất phát {startTime:HH:mm} · {distance.Name}",
            Body: $"BIB {reg.BibNumber} — {race.Name}. Vui lòng di chuyển vào khu vực xuất phát!",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "race_start_60m",
                ["eventId"] = race.Id.ToString(),
                ["distanceId"] = distance.Id.ToString()
            });

    public static PushMessage RaceStartedPush(
        RaceEvent race,
        EventRegistration reg,
        EventDistance distance,
        TimeOnly startTime) =>
        new(
            Title: $"Xuất phát! {distance.Name} · {race.Name}",
            Body: $"BIB {reg.BibNumber} đã vào đường chạy lúc {startTime:HH:mm}. Chúc bạn về đích an toàn!",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string>
            {
                ["type"] = "race_started",
                ["eventId"] = race.Id.ToString(),
                ["distanceId"] = distance.Id.ToString()
            });

    public static EmailMessage ResultsPublishedEmail(RaceEvent race, EventRegistration reg, EventDistance distance)
    {
        var subject = $"[RaceDay] Kết quả chính thức · {distance.Name} · {race.Name}";
        var finishNote = reg.ResultSeconds.HasValue
            ? $"Thành tích ghi nhận của bạn: {ResultTime.Format(reg.ResultSeconds.Value)}."
            : "Bảng xếp hạng chính thức của cự ly đã được Ban tổ chức công bố.";

        var plain =
            $"""
            RaceDay — Kết quả chính thức đã công bố

            Xin chào {reg.FullName},
            Ban tổ chức giải «{race.Name}» vừa công bố kết quả chính thức cho cự ly {distance.Name} ({distance.DistanceKm} km).
            Số BIB: {reg.BibNumber}
            {finishNote}

            Truy cập RaceDay → Kết quả / Chứng nhận để xem bảng xếp hạng và tải chứng nhận điện tử.
            """;

        var html = Wrap(
            eyebrow: "KẾT QUẢ CHÍNH THỨC",
            headline: $"Đã công bố kết quả {Esc(distance.Name)}",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, kết quả chính thức cự ly <strong style=\"color:#0f172a;\">{Esc(distance.Name)}</strong> thuộc giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã sẵn sàng.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Cự ly", $"{distance.Name} ({distance.DistanceKm} km)")}
              {Row("Số BIB", reg.BibNumber ?? "—")}
              {Row("Ghi nhận", finishNote)}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0;">
              Đăng nhập RaceDay để xem thứ hạng chi tiết và tải giấy chứng nhận hoàn thành (nếu đạt chuẩn Finish).
            </p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static EmailMessage EventCancelledEmail(RaceEvent race, EventRegistration reg, decimal? refundAmount, string ticketUrl)
    {
        var subject = $"[RaceDay] Giải «{race.Name}» đã bị huỷ";
        var reason = string.IsNullOrWhiteSpace(race.CancellationReason) ? "—" : race.CancellationReason;
        var refundText = refundAmount is > 0
            ? $"Bạn được hoàn 100% tiền vé: {refundAmount.Value.ToString("#,0", Vi)} VNĐ. Vui lòng mở vé và nhập số tài khoản ngân hàng; RaceDay sẽ xét duyệt và chuyển khoản hoàn tiền cho bạn."
            : "Vé của bạn không phát sinh khoản thanh toán nên không có tiền hoàn.";
        var proxyNote = reg.IsProxy
            ? "Vé này do người đăng ký hộ quản lý: người đó mở vé và nhập số tài khoản nhận hoàn."
            : string.Empty;

        var plain =
            $"""
            RaceDay — Giải chạy đã bị huỷ

            Xin chào {reg.FullName},
            Ban tổ chức (BTC) đã huỷ giải «{race.Name}» dự kiến diễn ra ngày {FormatDate(race)}.
            Lý do: {reason}
            {refundText}
            {proxyNote}

            Xem vé: {ticketUrl}
            """;

        var html = Wrap(
            eyebrow: "GIẢI ĐÃ BỊ HUỶ",
            headline: $"Giải {Esc(race.Name)} đã bị huỷ",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, Ban tổ chức (BTC) đã huỷ giải <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong>. Vé của bạn chuyển sang trạng thái <strong style=\"color:#dc2626;\">Đã huỷ</strong>.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải chạy", race.Name)}
              {Row("Ngày dự kiến", FormatDate(race))}
              {Row("Lý do huỷ", reason)}
              {Row("Hoàn tiền", refundAmount is > 0 ? $"{refundAmount.Value.ToString("#,0", Vi)} VNĐ (100% tiền vé)" : "Không phát sinh")}
            </table>
            <p style="color:#475569;font-size:14px;line-height:1.6;margin:0 0 16px;">{Esc(refundText)} {Esc(proxyNote)}</p>
            <p style="margin:0;"><a href="{Esc(ticketUrl)}" style="display:inline-block;background:#ea580c;color:#ffffff;font-weight:700;font-size:14px;padding:12px 22px;border-radius:999px;text-decoration:none;">Xem vé &amp; nhập số tài khoản</a></p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static PushMessage EventCancelledPush(RaceEvent race, EventRegistration reg) =>
        new(
            Title: $"Giải đã bị huỷ · {race.Name}",
            Body: "BTC đã huỷ giải. Mở vé để nhập số tài khoản nhận hoàn 100% tiền vé.",
            ClickUrl: $"/my-registrations/{reg.Id}",
            Data: new Dictionary<string, string>
            {
                ["type"] = "event_cancelled",
                ["eventId"] = race.Id.ToString(),
                ["registrationId"] = reg.Id.ToString()
            });

    public static PushMessage ResultsPublishedPush(RaceEvent race, EventRegistration reg, EventDistance distance) =>
        new(
            Title: $"Đã công bố kết quả · {distance.Name}",
            Body: reg.ResultSeconds.HasValue
                ? $"BIB {reg.BibNumber}: Thành tích {ResultTime.Format(reg.ResultSeconds.Value)} tại {race.Name}."
                : $"Xem bảng xếp hạng chính thức giải {race.Name} ngay!",
            ClickUrl: "/results",
            Data: new Dictionary<string, string>
            {
                ["type"] = "results_published",
                ["eventId"] = race.Id.ToString(),
                ["distanceId"] = distance.Id.ToString()
            });

    private static string FormatDate(RaceEvent race) =>
        race.EndDate is { } end && end != race.EventDate
            ? $"{race.EventDate:dd/MM/yyyy} – {end:dd/MM/yyyy}"
            : race.EventDate.ToString("dddd, dd/MM/yyyy", Vi);

    private static string FormatVn(DateTime utc)
    {
        var vn = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), RaceLocalTime.Zone);
        return vn.ToString("HH:mm · dd/MM/yyyy", CultureInfo.InvariantCulture);
    }

    private static string TrimBody(string s, int maxLen)
    {
        var clean = (s ?? string.Empty).Trim();
        return clean.Length <= maxLen ? clean : clean[..(maxLen - 1)] + "…";
    }

    private static string Row(string label, string value) =>
        $"""
        <tr>
          <td style="padding:10px 14px;color:#c2410c;font-size:12px;font-weight:700;width:34%;border-bottom:1px solid #ffedd5;vertical-align:top;background:#fff7ed;">{Esc(label)}</td>
          <td style="padding:10px 14px;color:#0f172a;font-size:14px;border-bottom:1px solid #ffedd5;font-weight:600;background:#ffffff;">{Esc(value)}</td>
        </tr>
        """;

    private static string Esc(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

    private static string Wrap(string eyebrow, string headline, string lead, string bodyHtml) =>
        $"""
        <!DOCTYPE html>
        <html lang="vi"><head><meta charset="utf-8"/><meta name="viewport" content="width=device-width,initial-scale=1"/>
        <title>RaceDay</title></head>
        <body style="margin:0;padding:0;background:#fff7ed;font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif;">
          <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#fff7ed;padding:32px 12px;">
            <tr><td align="center">
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #fed7aa;box-shadow:0 12px 40px rgba(234,88,12,0.08);">
                <tr><td style="background:linear-gradient(135deg,#e85d04 0%,#dc2f02 55%,#9d0208 100%);padding:28px 28px 24px;">
                  <div style="font-size:12px;letter-spacing:0.22em;color:rgba(255,255,255,0.85);font-weight:700;">RACEDAY</div>
                  <div style="margin-top:8px;font-size:11px;letter-spacing:0.16em;color:rgba(255,255,255,0.9);font-weight:700;">{eyebrow}</div>
                  <h1 style="margin:10px 0 0;color:#ffffff;font-size:24px;line-height:1.25;font-weight:800;">{headline}</h1>
                  <div style="margin-top:8px;font-size:13px;color:rgba(255,255,255,0.9);">Nền tảng sự kiện chạy bộ Việt Nam</div>
                </td></tr>
                <tr><td style="padding:28px;">
                  <p style="margin:0 0 8px;color:#475569;font-size:15px;line-height:1.65;">{lead}</p>
                  {bodyHtml}
                </td></tr>
                <tr><td style="padding:18px 28px 26px;border-top:1px solid #ffedd5;background:#fffbeb;">
                  <p style="margin:0;color:#94a3b8;font-size:12px;line-height:1.6;">
                    Thông báo tự động từ <strong style="color:#ea580c;">RaceDay</strong>.
                  </p>
                </td></tr>
              </table>
            </td></tr>
          </table>
        </body></html>
        """;
}
