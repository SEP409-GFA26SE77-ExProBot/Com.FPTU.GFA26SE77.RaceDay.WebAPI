using System.Net;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Email vé / thanh toán — palette khớp FE User (nền sáng + cam RaceDay)
/// và header gradient giống OTP: #e85d04 → #dc2f02 → #9d0208.
/// </summary>
public static class RegistrationEmailTemplates
{
    public static EmailMessage TicketClaim(EventRegistration reg, Uri claimLink)
    {
        var recipientEmail = reg.RecipientEmailNormalized!;
        var url = claimLink.AbsoluteUri;
        var plain =
            $"""
            RaceDay — Nhận vé tham dự

            Xin chào {reg.FullName},

            Một vé tham dự đã được đăng ký cho bạn trên RaceDay.
            Email nhận vé: {recipientEmail}

            Nhận vé RaceDay: {url}

            Đăng nhập hoặc tạo tài khoản bằng email nhận vé ở trên, sau đó xác nhận nhận vé.
            Sau khi nhận thành công, bạn có thể xem vé trong «Đăng ký của tôi» trên RaceDay.

            {ProfileReminder}

            Không chia sẻ liên kết nhận vé cho người khác. Nếu bạn không biết về đăng ký này, hãy bỏ qua email.

            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "NHẬN VÉ THAM DỰ · RACE DAY",
            headline: "Nhận vé RaceDay",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, một vé tham dự đã được đăng ký cho bạn trên <strong style=\"color:#ea580c;\">RaceDay</strong>.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Vận động viên", reg.FullName)}
              {Row("Email nhận vé", recipientEmail)}
            </table>

            <p style="margin:0 0 20px;color:#475569;font-size:14px;line-height:1.65;">
              Đăng nhập hoặc tạo tài khoản bằng <strong style="color:#0f172a;">email nhận vé ở trên</strong>, sau đó xác nhận nhận vé.
              Sau khi nhận thành công, bạn có thể xem vé trong <strong>Đăng ký của tôi</strong> trên RaceDay.
            </p>
            <p style="margin:0 0 20px;color:#475569;font-size:14px;line-height:1.65;">{Esc(ProfileReminder)}</p>

            <table role="presentation" cellspacing="0" cellpadding="0" style="margin:0 auto 20px;">
              <tr><td align="center" bgcolor="#ea580c" style="border-radius:10px;background:#ea580c;">
                <a href="{Esc(url)}" style="display:inline-block;padding:14px 28px;color:#ffffff;font-size:15px;font-weight:700;text-decoration:none;line-height:1.4;">Nhận vé RaceDay</a>
              </td></tr>
            </table>

            <div style="background:#fffbeb;border:1px solid #fde68a;border-radius:12px;padding:14px 16px;margin:18px 0;">
              <p style="margin:0 0 6px;color:#b45309;font-size:12px;letter-spacing:0.1em;font-weight:800;">LƯU Ý KHI NHẬN VÉ</p>
              <p style="margin:0;color:#475569;font-size:13px;line-height:1.65;">
                Không chia sẻ liên kết nhận vé cho người khác. Nếu bạn không biết về đăng ký này, hãy bỏ qua email.
              </p>
            </div>

            <p style="margin:0;color:#94a3b8;font-size:12px;line-height:1.6;">
              Nếu nút không hoạt động, sao chép và mở liên kết sau trong trình duyệt:<br/>
              <a href="{Esc(url)}" style="color:#ea580c;word-break:break-all;overflow-wrap:anywhere;">{Esc(url)}</a>
            </p>
            """);

        return new EmailMessage(recipientEmail, "Nhận vé RaceDay", html, plain);
    }

    private const string ProfileReminder =
        "Trước ngày check-in, hãy hoàn thiện hồ sơ gồm thông tin cá nhân và ảnh CCCD hoặc hộ chiếu để lấy được mã QR.";

    /// <summary>Vé đã nằm trong tài khoản (email nhận vé có sẵn tài khoản): báo có vé, không cần bước nhận vé.</summary>
    public static EmailMessage TicketInAccount(EventRegistration reg, string eventName, Uri ticketLink)
    {
        var recipientEmail = reg.RecipientEmailNormalized!;
        var url = ticketLink.AbsoluteUri;
        var plain =
            $"""
            RaceDay — Vé đã có trong tài khoản của bạn

            Xin chào {reg.FullName},

            Bạn có vé tham dự {eventName}.
            Vé đã nằm trong «Đăng ký của tôi» của tài khoản {recipientEmail}, bạn không cần làm thêm bước nhận vé.

            Xem vé: {url}

            {ProfileReminder}

            Nếu bạn không biết về đăng ký này, hãy liên hệ Ban tổ chức giải.

            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "VÉ THAM DỰ · RACE DAY",
            headline: "Vé đã có trong tài khoản của bạn",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, bạn có vé tham dự <strong style=\"color:#0f172a;\">{Esc(eventName)}</strong>.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải", eventName)}
              {Row("Vận động viên", reg.FullName)}
              {Row("Tài khoản giữ vé", recipientEmail)}
            </table>

            <p style="margin:0 0 20px;color:#475569;font-size:14px;line-height:1.65;">
              Vé đã nằm trong <strong>Đăng ký của tôi</strong>, bạn không cần làm thêm bước nhận vé.
            </p>

            <table role="presentation" cellspacing="0" cellpadding="0" style="margin:0 auto 20px;">
              <tr><td align="center" bgcolor="#ea580c" style="border-radius:10px;background:#ea580c;">
                <a href="{Esc(url)}" style="display:inline-block;padding:14px 28px;color:#ffffff;font-size:15px;font-weight:700;text-decoration:none;line-height:1.4;">Xem vé</a>
              </td></tr>
            </table>

            <p style="margin:0 0 20px;color:#475569;font-size:14px;line-height:1.65;">{Esc(ProfileReminder)}</p>

            <p style="margin:0;color:#94a3b8;font-size:12px;line-height:1.6;">
              Nếu bạn không biết về đăng ký này, hãy liên hệ Ban tổ chức giải.
            </p>
            """);

        return new EmailMessage(recipientEmail, "Vé RaceDay đã có trong tài khoản của bạn", html, plain);
    }

    public static EmailMessage PaymentReceived(
        EventRegistration reg,
        RaceEvent race,
        EventDistance distance,
        decimal amount,
        string currency)
    {
        var subject = $"[RaceDay] Thanh toán thành công — chờ duyệt · {race.Name}";
        var when = FormatStart(race, distance);
        var plain =
            $"""
            RaceDay — Thanh toán đã nhận

            Xin chào {reg.FullName},

            Chúng tôi đã nhận thanh toán đăng ký của bạn.
            Giải: {race.Name}
            Cự ly: {distance.Type} · {distance.Name} ({distance.DistanceKm} km)
            Số tiền: {amount:N0} {currency}
            Trạng thái: Đang chờ Ban tổ chức duyệt hồ sơ

            Thời gian giải: {when}
            Địa điểm: {race.Location}

            Bạn sẽ nhận email vé điện tử (số BIB) ngay khi BTC duyệt, sau đó bấm «Tôi muốn check-in» trên RaceDay để hiện mã QR.

            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "THANH TOÁN THÀNH CÔNG",
            headline: "Đã nhận lệ phí đăng ký",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, khoản thanh toán cho <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã được ghi nhận.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Giải", race.Name)}
              {Row("Cự ly", $"{distance.Type} · {distance.Name} ({distance.DistanceKm} km)")}
              {Row("Số tiền", $"{amount:N0} {currency}")}
              {Row("Trạng thái", "Chờ Ban tổ chức duyệt")}
              {Row("Thời gian", when)}
              {Row("Địa điểm", race.Location)}
            </table>
            <p style="color:#64748b;font-size:14px;line-height:1.6;margin:0;">
              Vé điện tử (số BIB) sẽ được gửi ngay sau khi BTC duyệt hồ sơ. Khi đến quầy, bạn bấm «Tôi muốn check-in» trên RaceDay để hiện mã QR.
            </p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static EmailMessage TicketConfirmed(
        EventRegistration reg,
        RaceEvent race,
        EventDistance distance,
        string ticketCode)
    {
        var subject = $"[RaceDay] Vé điện tử · BIB {reg.BibNumber} · {race.Name}";
        var when = FormatStart(race, distance);
        var remindStart = distance.StartsOn(race.EventDate).ToDateTime(distance.StartAt ?? race.StartTime ?? new TimeOnly(5, 30));
        var checkInHint = remindStart.AddHours(-1.5).ToString("HH:mm");

        var plain =
            $"""
            RaceDay — Vé điện tử đã sẵn sàng

            Xin chào {reg.FullName},

            Hồ sơ đăng ký của bạn đã được DUYỆT.
            Giải: {race.Name}
            Số BIB: {reg.BibNumber}
            Mã vé: {ticketCode}
            Cự ly: {distance.Type} · {distance.Name} ({distance.DistanceKm} km)
            Ngày giờ: {when}
            Địa điểm: {race.Location}

            CÁCH CHECK-IN
            Vé chưa có mã QR. Mở RaceDay (web hoặc app), vào «Đăng ký của tôi», chọn vé này
            và bấm «Tôi muốn check-in». Mã QR hiện ra để nhân viên quét.

            NHẮC HẸN RACE DAY
            - Có mặt trước {checkInHint} để check-in / nhận BIB
            - Mang theo CCCD hoặc hộ chiếu khớp hồ sơ đăng ký
            - Mang điện thoại, bấm «Tôi muốn check-in» trên RaceDay để hiện mã QR
            - Chuẩn bị trang phục, giày chạy, bình nước
            - Tuân thủ hướng dẫn BTC tại điểm xuất phát

            Ban tổ chức: {race.Organizer.Name} · {race.Organizer.Email} · {race.Organizer.Phone}

            Chúc bạn về đích an toàn!
            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "VÉ ĐIỆN TỬ · RACE DAY",
            headline: $"BIB {Esc(reg.BibNumber ?? "")}",
            lead: $"Chúc mừng <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong> — hồ sơ đã được duyệt. Đây là vé tham dự <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong>.",
            bodyHtml:
            $"""
            <div style="margin:20px 0 8px;padding:16px 18px;border-radius:12px;border:1px solid #fdba74;background:#fff7ed;">
              <p style="margin:0 0 8px;color:#c2410c;font-size:15px;font-weight:800;">Cách check-in</p>
              <p style="margin:0;color:#334155;font-size:14px;line-height:1.6;">
                Mở RaceDay (web hoặc app), vào <strong>Đăng ký của tôi</strong>, chọn vé này và bấm <strong>Tôi muốn check-in</strong>.
                Mã QR hiện ra để nhân viên quét.
              </p>
            </div>

            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Số BIB", reg.BibNumber ?? "-")}
              {(string.IsNullOrWhiteSpace(reg.BibName) ? "" : Row("Tên trên BIB", reg.BibName))}
              {Row("Mã vé", ticketCode)}
              {Row("VĐV", reg.FullName)}
              {Row("Giải", race.Name)}
              {Row("Cự ly", $"{distance.Type} · {distance.Name} · {distance.DistanceKm} km")}
              {Row("Xuất phát", when)}
              {Row("Địa điểm", race.Location)}
              {(string.IsNullOrWhiteSpace(reg.ShirtSize) ? "" : Row("Áo", $"{reg.ShirtType} {reg.ShirtSize} {reg.ShirtColor}".Trim()))}
            </table>

            <div style="background:#fff7ed;border:1px solid #fdba74;border-radius:12px;padding:16px 18px;margin:18px 0;">
              <p style="margin:0 0 10px;color:#c2410c;font-size:12px;letter-spacing:.12em;font-weight:800;">NHẮC HẸN RACE DAY</p>
              <ul style="margin:0;padding-left:18px;color:#334155;font-size:14px;line-height:1.7;">
                <li>Có mặt trước <strong style="color:#ea580c;">{checkInHint}</strong> để check-in / nhận BIB (≥ 90 phút trước xuất phát).</li>
                <li>Mang theo <strong>CCCD hoặc hộ chiếu</strong> khớp thông tin đăng ký.</li>
                <li>Mang điện thoại, bấm <strong>Tôi muốn check-in</strong> trên RaceDay để hiện mã QR.</li>
                <li>Chuẩn bị giày chạy, trang phục, bình nước; lắng nghe hướng dẫn BTC tại start line.</li>
                <li>Giữ an toàn: không đeo tai nghe quá to; tuân thủ cutoff của cự ly.</li>
              </ul>
            </div>

            <p style="color:#64748b;font-size:13px;line-height:1.6;margin:0;">
              BTC: <strong style="color:#0f172a;">{Esc(race.Organizer.Name)}</strong>
              · {Esc(race.Organizer.Email)}
              · {Esc(race.Organizer.Phone)}
            </p>
            <p style="color:#94a3b8;font-size:12px;margin:16px 0 0;line-height:1.5;">
              Chúc bạn về đích mạnh mẽ. Hẹn gặp trên đường đua — RaceDay.
            </p>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    public static EmailMessage RegistrationRejected(
        EventRegistration reg,
        RaceEvent race,
        string reason)
    {
        var subject = $"[RaceDay] Hồ sơ bị từ chối · {race.Name}";
        var plain =
            $"""
            RaceDay — Thông báo duyệt hồ sơ

            Xin chào {reg.FullName},
            Hồ sơ đăng ký {race.Name} đã bị BTC từ chối.
            Lý do: {reason}

            Đăng ký sẽ được hủy và nhả slot. Nếu đủ điều kiện theo chính sách hoàn tiền
            (≥90 ngày trước giải: 100%; ≥60 ngày: 85%; dưới 60 ngày hoặc đã xuất phát: 0%),
            số tiền đủ điều kiện sẽ được hoàn về tài khoản thanh toán.

            Muốn tham gia lại, hãy đăng ký mới khi giải còn mở.

            Liên hệ BTC: {race.Organizer.Email} / {race.Organizer.Phone}
            — Đội ngũ RaceDay
            """;

        var html = Wrap(
            eyebrow: "THÔNG BÁO DUYỆT",
            headline: "Hồ sơ bị từ chối — hủy slot & hoàn theo chính sách",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(reg.FullName)}</strong>, đăng ký <strong style=\"color:#0f172a;\">{Esc(race.Name)}</strong> đã bị từ chối. Đơn sẽ hủy; tiền hoàn (nếu đủ điều kiện) theo chính sách ngày còn lại đến giải.",
            bodyHtml:
            $"""
            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {Row("Lý do", reason)}
              {Row("Slot", "Đã hủy đăng ký · nhả chỗ")}
              {Row("Hoàn tiền", "≥90 ngày: 100% · ≥60 ngày: 85% · &lt;60 ngày / đã xuất phát: 0%")}
              {Row("Việc cần làm", "Đăng ký mới nếu muốn tham gia lại khi giải còn mở")}
              {Row("BTC", $"{race.Organizer.Name} · {race.Organizer.Email}")}
            </table>
            """);

        return new EmailMessage(reg.Email, subject, html, plain);
    }

    private static string FormatStart(RaceEvent race, EventDistance distance)
    {
        var date = distance.StartsOn(race.EventDate).ToString("dddd, dd/MM/yyyy", new System.Globalization.CultureInfo("vi-VN"));
        var time = (distance.StartAt ?? race.StartTime)?.ToString("HH:mm") ?? "sẽ thông báo";
        return $"{date} · xuất phát {time}";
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
                  <h1 style="margin:10px 0 0;color:#ffffff;font-size:26px;line-height:1.2;font-weight:800;">{headline}</h1>
                  <div style="margin-top:8px;font-size:13px;color:rgba(255,255,255,0.9);">Nền tảng sự kiện chạy bộ Việt Nam</div>
                </td></tr>
                <tr><td style="padding:28px;">
                  <p style="margin:0 0 8px;color:#475569;font-size:15px;line-height:1.65;">{lead}</p>
                  {bodyHtml}
                </td></tr>
                <tr><td style="padding:18px 28px 26px;border-top:1px solid #ffedd5;background:#fffbeb;">
                  <p style="margin:0;color:#94a3b8;font-size:12px;line-height:1.6;">
                    Email tự động từ <strong style="color:#ea580c;">RaceDay</strong> — sự kiện chạy Việt Nam.<br/>
                    Không chia sẻ vé / QR cho người khác.
                  </p>
                </td></tr>
              </table>
            </td></tr>
          </table>
        </body></html>
        """;

    public static string BuildTicketCode(EventRegistration reg)
    {
        var raw = $"RD-{reg.EventId:N}-{reg.BibNumber}-{reg.UserId:N}";
        return raw[..Math.Min(80, raw.Length)];
    }
}
