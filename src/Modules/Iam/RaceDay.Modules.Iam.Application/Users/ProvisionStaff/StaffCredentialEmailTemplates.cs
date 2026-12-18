using System.Net;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Iam.Application.Users.ProvisionStaff;

/// <summary>
/// Email cấp / khôi phục tài khoản nhân sự — đồng bộ palette RaceDay (#fff7ed + cam/đỏ gradient)
/// giống template vé QR và OTP.
/// </summary>
public static class StaffCredentialEmailTemplates
{
    public static EmailMessage AccountProvisioned(
        string notifyEmail,
        string fullName,
        string roleName,
        string username,
        string plainPassword,
        string accountEmail,
        string loginUrl,
        string? eventName,
        string? stationLabel)
    {
        var roleLabel = FormatRoleLabel(roleName);
        var subject = $"[RaceDay] Tài khoản {roleName} — kích hoạt nhân sự";
        var safeUrl = string.IsNullOrWhiteSpace(loginUrl) ? "http://localhost:3001" : loginUrl.TrimEnd('/');

        var plain =
            $"""
            RaceDay — Kích hoạt tài khoản nhân sự ({roleName})

            Xin chào {fullName},

            Bạn được cấp tài khoản {roleLabel} trên hệ thống RaceDay (tài khoản đã kích hoạt sẵn, không cần đăng ký hoặc nhập OTP).
            {(string.IsNullOrWhiteSpace(eventName) ? "" : $"Giải: {eventName}\n")}{(string.IsNullOrWhiteSpace(stationLabel) ? "" : $"Nhiệm vụ / điểm: {stationLabel}\n")}
            Cổng đăng nhập: {safeUrl}
            Tên đăng nhập: {username}
            Mật khẩu mặc định: {plainPassword}
            Email hệ thống (chỉ dùng nội bộ): {accountEmail}

            Lưu ý: Đăng nhập bằng Tên đăng nhập ở trên và đổi mật khẩu mặc định sau lần đăng nhập đầu tiên.

            — Đội ngũ RaceDay | Nền tảng sự kiện chạy bộ Việt Nam
            """;

        var rows = new List<string>
        {
            Row("Vai trò", roleLabel),
        };
        if (!string.IsNullOrWhiteSpace(eventName))
        {
            rows.Add(Row("Giải đấu", eventName));
        }
        if (!string.IsNullOrWhiteSpace(stationLabel))
        {
            rows.Add(Row("Khu vực / trạm", stationLabel));
        }
        rows.Add(Row("Cổng đăng nhập", safeUrl));

        var html = Wrap(
            subject: subject,
            eyebrow: "KÍCH HOẠT NHÂN SỰ · RACE DAY",
            headline: $"Tài khoản {Esc(roleName)}",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, Ban tổ chức đã cấp cho bạn tài khoản <strong style=\"color:#ea580c;\">{Esc(roleLabel)}</strong> trên RaceDay (đã kích hoạt sẵn, không cần OTP).",
            bodyHtml:
            $"""
            {CredentialsBox(
                title: "THÔNG TIN ĐĂNG NHẬP WORKSPACE",
                username: username,
                passwordLabel: "Mật khẩu mặc định",
                password: plainPassword)}

            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {string.Join("\n", rows)}
            </table>

            {LoginCtaButton(safeUrl, "Đăng nhập Workspace ngay")}

            <div style="background:#fffbeb;border:1px solid #fde68a;border-radius:12px;padding:14px 16px;margin:18px 0 0;">
              <p style="margin:0 0 8px;color:#b45309;font-size:12px;letter-spacing:0.1em;font-weight:800;">LƯU Ý BẢO MẬT &amp; ĐĂNG NHẬP</p>
              <ul style="margin:0;padding-left:18px;color:#475569;font-size:13px;line-height:1.7;">
                <li>Dùng đúng <strong>Tên đăng nhập (Username)</strong> ở trên để đăng nhập vào cổng Admin/Staff.</li>
                <li>Email hệ thống <code style="background:#ffffff;border:1px solid #fed7aa;border-radius:6px;padding:1px 6px;font-family:Consolas,'Courier New',monospace;color:#0f172a;">{Esc(accountEmail)}</code> chỉ dùng để định danh nội bộ.</li>
                <li>Vì an toàn tài khoản, hãy <strong>đổi mật khẩu mặc định</strong> ngay sau khi đăng nhập thành công.</li>
              </ul>
            </div>
            """);

        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    public static EmailMessage PasswordReset(
        string notifyEmail,
        string fullName,
        string username,
        string plainPassword,
        string loginUrl,
        string? eventName)
    {
        var subject = "[RaceDay] Mật khẩu nhân sự đã được khôi phục";
        var safeUrl = string.IsNullOrWhiteSpace(loginUrl) ? "http://localhost:3001" : loginUrl.TrimEnd('/');

        var plain =
            $"""
            RaceDay — Khôi phục mật khẩu nhân sự

            Xin chào {fullName},

            Ban tổ chức đã khôi phục mật khẩu cho tài khoản nhân sự của bạn.
            {(string.IsNullOrWhiteSpace(eventName) ? "" : $"Giải: {eventName}\n")}
            Cổng đăng nhập: {safeUrl}
            Tên đăng nhập: {username}
            Mật khẩu mới: {plainPassword}

            Vui lòng đổi mật khẩu ngay sau khi đăng nhập thành công.

            — Đội ngũ RaceDay | Nền tảng sự kiện chạy bộ Việt Nam
            """;

        var rows = new List<string>();
        if (!string.IsNullOrWhiteSpace(eventName))
        {
            rows.Add(Row("Giải đấu", eventName));
        }
        rows.Add(Row("Cổng đăng nhập", safeUrl));

        var html = Wrap(
            subject: subject,
            eyebrow: "KHÔI PHỤC MẬT KHẨU · RACE DAY",
            headline: "Mật khẩu nhân sự mới",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, Ban tổ chức đã đặt lại mật khẩu cho tài khoản nhân sự của bạn trên RaceDay.",
            bodyHtml:
            $"""
            {CredentialsBox(
                title: "THÔNG TIN ĐĂNG NHẬP ĐÃ KHÔI PHỤC",
                username: username,
                passwordLabel: "Mật khẩu khôi phục",
                password: plainPassword)}

            <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
              {string.Join("\n", rows)}
            </table>

            {LoginCtaButton(safeUrl, "Đăng nhập & đổi mật khẩu")}

            <div style="background:#fffbeb;border:1px solid #fde68a;border-radius:12px;padding:14px 16px;margin:18px 0 0;">
              <p style="margin:0 0 6px;color:#b45309;font-size:12px;letter-spacing:0.1em;font-weight:800;">NHẮC NHỞ BẢO MẬT</p>
              <p style="margin:0;color:#475569;font-size:13px;line-height:1.65;">
                Vui lòng đăng nhập bằng <strong>Tên đăng nhập</strong> ở trên và đổi sang mật khẩu cá nhân ngay lập tức. Nếu bạn không yêu cầu thao tác này, hãy báo ngay cho Ban tổ chức.
              </p>
            </div>
            """);

        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    /// <summary>Organizer khác thêm lại tài khoản đã được giải phóng. Không kèm mật khẩu.</summary>
    public static EmailMessage AddedToOrganizer(
        string notifyEmail,
        string fullName,
        string roleName,
        string username,
        string? organizerName,
        string loginUrl)
    {
        var roleLabel = FormatRoleLabel(roleName);
        var team = string.IsNullOrWhiteSpace(organizerName) ? "một ban tổ chức mới" : $"ban tổ chức {organizerName.Trim()}";
        var subject = "[RaceDay] Bạn đã được thêm vào ban tổ chức";
        var safeUrl = SafeUrl(loginUrl);
        var plain =
            $"""
            RaceDay — Bạn đã được thêm vào {team}

            Xin chào {fullName},

            Tài khoản nhân sự {roleLabel} của bạn đã được thêm vào {team}. Bạn tiếp tục dùng tài khoản và mật khẩu hiện có.

            Tên đăng nhập: {username}
            Cổng đăng nhập: {safeUrl}

            Nếu quên mật khẩu, hãy nhờ ban tổ chức đặt lại.

            — Đội ngũ RaceDay
            """;
        var rows = new List<string>
        {
            Row("Vai trò", roleLabel),
            Row("Tên đăng nhập", username),
            Row("Cổng đăng nhập", safeUrl)
        };
        var html = Wrap(
            subject: subject,
            eyebrow: "NHÂN SỰ · RACE DAY",
            headline: "Bạn đã được thêm vào ban tổ chức",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, tài khoản nhân sự của bạn đã được thêm vào <strong style=\"color:#ea580c;\">{Esc(team)}</strong>. Bạn tiếp tục dùng tài khoản và mật khẩu hiện có.",
            bodyHtml:
            $"""
            {InfoTable(rows)}

            {LoginCtaButton(safeUrl, "Đăng nhập")}
            """);
        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    /// <summary>Được phân công vào giải. Không kèm mật khẩu.</summary>
    public static EmailMessage EventAssigned(
        string notifyEmail,
        string fullName,
        string eventName,
        string eventDates,
        string? startTime,
        string stationLabel,
        string? username,
        string loginUrl)
    {
        var subject = $"[RaceDay] Phân công nhân sự: {eventName}";
        var safeUrl = SafeUrl(loginUrl);
        var rows = new List<string>
        {
            Row("Giải đấu", eventName),
            Row("Ngày diễn ra", eventDates)
        };
        if (!string.IsNullOrWhiteSpace(startTime))
        {
            rows.Add(Row("Giờ xuất phát", startTime));
        }
        rows.Add(Row("Vị trí", stationLabel));
        if (!string.IsNullOrWhiteSpace(username))
        {
            rows.Add(Row("Tên đăng nhập", username));
        }
        rows.Add(Row("Cổng đăng nhập", safeUrl));

        var plain =
            $"""
            RaceDay — Phân công nhân sự

            Xin chào {fullName},

            Bạn được phân công làm nhân sự cho giải {eventName}.
            Ngày diễn ra: {eventDates}
            {(string.IsNullOrWhiteSpace(startTime) ? "" : $"Giờ xuất phát: {startTime}\n")}Vị trí: {stationLabel}
            {(string.IsNullOrWhiteSpace(username) ? "" : $"Tên đăng nhập: {username}\n")}Cổng đăng nhập: {safeUrl}

            — Đội ngũ RaceDay
            """;
        var html = Wrap(
            subject: subject,
            eyebrow: "PHÂN CÔNG · RACE DAY",
            headline: "Bạn được phân công vào giải",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, ban tổ chức đã phân công bạn cho giải <strong style=\"color:#ea580c;\">{Esc(eventName)}</strong>.",
            bodyHtml:
            $"""
            {InfoTable(rows)}

            {LoginCtaButton(safeUrl, "Đăng nhập")}
            """);
        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    /// <summary>Đổi vị trí trong giải.</summary>
    public static EmailMessage EventStationChanged(
        string notifyEmail,
        string fullName,
        string eventName,
        string eventDates,
        string oldStationLabel,
        string newStationLabel,
        string? username)
    {
        var subject = $"[RaceDay] Đổi vị trí: {eventName}";
        var rows = new List<string>
        {
            Row("Giải đấu", eventName),
            Row("Ngày diễn ra", eventDates),
            Row("Vị trí cũ", oldStationLabel),
            Row("Vị trí mới", newStationLabel)
        };
        if (!string.IsNullOrWhiteSpace(username))
        {
            rows.Add(Row("Tên đăng nhập", username));
        }

        var plain =
            $"""
            RaceDay — Đổi vị trí

            Xin chào {fullName},

            Ban tổ chức đã đổi vị trí của bạn ở giải {eventName} ({eventDates}).
            Vị trí cũ: {oldStationLabel}
            Vị trí mới: {newStationLabel}
            {(string.IsNullOrWhiteSpace(username) ? "" : $"Tên đăng nhập: {username}\n")}
            — Đội ngũ RaceDay
            """;
        var html = Wrap(
            subject: subject,
            eyebrow: "PHÂN CÔNG · RACE DAY",
            headline: "Vị trí của bạn đã thay đổi",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, ban tổ chức đã đổi vị trí của bạn ở giải <strong style=\"color:#ea580c;\">{Esc(eventName)}</strong>.",
            bodyHtml: InfoTable(rows));
        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    /// <summary>Bị gỡ khỏi giải (ban tổ chức gỡ, hoặc giải đổi ngày nên trùng lịch).</summary>
    public static EmailMessage RemovedFromEvent(
        string notifyEmail,
        string fullName,
        string eventName,
        string eventDates,
        string reason)
    {
        var subject = $"[RaceDay] Gỡ phân công: {eventName}";
        var rows = new List<string>
        {
            Row("Giải đấu", eventName),
            Row("Ngày diễn ra", eventDates),
            Row("Lý do", reason)
        };
        var plain =
            $"""
            RaceDay — Gỡ phân công

            Xin chào {fullName},

            Bạn không còn là nhân sự của giải {eventName} ({eventDates}).
            Lý do: {reason}

            — Đội ngũ RaceDay
            """;
        var html = Wrap(
            subject: subject,
            eyebrow: "PHÂN CÔNG · RACE DAY",
            headline: "Bạn đã được gỡ khỏi giải",
            lead: $"Xin chào <strong style=\"color:#0f172a;\">{Esc(fullName)}</strong>, bạn không còn là nhân sự của giải <strong style=\"color:#ea580c;\">{Esc(eventName)}</strong>.",
            bodyHtml: InfoTable(rows));
        return new EmailMessage(notifyEmail, subject, html, plain);
    }

    private static string SafeUrl(string? loginUrl)
        => string.IsNullOrWhiteSpace(loginUrl) ? "http://localhost:3001" : loginUrl.TrimEnd('/');

    private static string InfoTable(IEnumerable<string> rows) =>
        $"""
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:16px 0;border:1px solid #fed7aa;border-radius:12px;overflow:hidden;background:#fff7ed;">
          {string.Join("\n", rows)}
        </table>
        """;

    private static string FormatRoleLabel(string roleName) => roleName.Trim() switch
    {
        var r when r.Equals("Photographer", StringComparison.OrdinalIgnoreCase) => "Photographer (Nhiếp ảnh sự kiện)",
        var r when r.Equals("Race-staff", StringComparison.OrdinalIgnoreCase) => "Race-staff (Nhân sự vận hành)",
        _ => roleName
    };

    private static string CredentialsBox(
        string title,
        string username,
        string passwordLabel,
        string password) =>
        $"""
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:18px 0;background:#fff7ed;border:1px solid #fdba74;border-radius:14px;">
          <tr>
            <td style="padding:18px 20px;">
              <div style="font-size:11px;color:#c2410c;letter-spacing:0.14em;font-weight:800;margin-bottom:14px;">{Esc(title)}</div>
              <table role="presentation" width="100%" cellspacing="0" cellpadding="0">
                <tr>
                  <td style="padding:0 0 10px;">
                    <div style="font-size:12px;color:#64748b;margin-bottom:4px;font-weight:600;">Tên đăng nhập (Username)</div>
                    <div style="display:inline-block;background:#ffffff;border:1px solid #fed7aa;border-radius:8px;padding:8px 14px;font-family:Consolas,'Courier New',monospace;font-size:16px;font-weight:800;color:#9d0208;letter-spacing:0.02em;">{Esc(username)}</div>
                  </td>
                </tr>
                <tr>
                  <td>
                    <div style="font-size:12px;color:#64748b;margin-bottom:4px;font-weight:600;">{Esc(passwordLabel)}</div>
                    <div style="display:inline-block;background:#ffffff;border:1px solid #fed7aa;border-radius:8px;padding:8px 14px;font-family:Consolas,'Courier New',monospace;font-size:16px;font-weight:800;color:#9d0208;letter-spacing:0.03em;">{Esc(password)}</div>
                  </td>
                </tr>
              </table>
            </td>
          </tr>
        </table>
        """;

    private static string LoginCtaButton(string loginUrl, string label) =>
        $"""
        <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="margin:20px 0 4px;">
          <tr>
            <td align="center">
              <a href="{Esc(loginUrl)}" style="display:inline-block;background:linear-gradient(135deg,#e85d04 0%,#dc2f02 100%);background-color:#ea580c;color:#ffffff;text-decoration:none;font-size:14px;font-weight:700;padding:12px 26px;border-radius:10px;box-shadow:0 6px 18px rgba(234,88,12,0.22);">
                {Esc(label)} &rarr;
              </a>
            </td>
          </tr>
        </table>
        """;

    private static string Row(string label, string value) =>
        $"""
        <tr>
          <td style="padding:10px 14px;color:#c2410c;font-size:12px;font-weight:700;width:36%;border-bottom:1px solid #ffedd5;vertical-align:top;background:#fff7ed;">{Esc(label)}</td>
          <td style="padding:10px 14px;color:#0f172a;font-size:14px;border-bottom:1px solid #ffedd5;font-weight:600;background:#ffffff;word-break:break-word;">{Esc(value)}</td>
        </tr>
        """;

    private static string Wrap(string subject, string eyebrow, string headline, string lead, string bodyHtml) =>
        $"""
        <!DOCTYPE html>
        <html lang="vi">
        <head>
          <meta charset="utf-8" />
          <meta name="viewport" content="width=device-width,initial-scale=1" />
          <title>{Esc(subject)}</title>
        </head>
        <body style="margin:0;padding:0;background:#fff7ed;font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif;">
          <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="background:#fff7ed;padding:32px 12px;">
            <tr>
              <td align="center">
                <table role="presentation" width="100%" cellspacing="0" cellpadding="0" style="max-width:560px;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #fed7aa;box-shadow:0 12px 40px rgba(234,88,12,0.08);">
                  <tr>
                    <td style="background:linear-gradient(135deg,#e85d04 0%,#dc2f02 55%,#9d0208 100%);background-color:#dc2f02;padding:28px 28px 24px;">
                      <div style="font-size:12px;letter-spacing:0.22em;color:rgba(255,255,255,0.85);font-weight:700;">RACEDAY</div>
                      <div style="margin-top:8px;font-size:11px;letter-spacing:0.16em;color:rgba(255,255,255,0.9);font-weight:700;">{Esc(eyebrow)}</div>
                      <h1 style="margin:10px 0 0;color:#ffffff;font-size:24px;line-height:1.25;font-weight:800;">{headline}</h1>
                      <div style="margin-top:8px;font-size:13px;color:rgba(255,255,255,0.9);">Nền tảng sự kiện chạy bộ Việt Nam</div>
                    </td>
                  </tr>
                  <tr>
                    <td style="padding:28px;">
                      <p style="margin:0 0 8px;color:#475569;font-size:15px;line-height:1.65;">{lead}</p>
                      {bodyHtml}
                    </td>
                  </tr>
                  <tr>
                    <td style="padding:18px 28px 26px;border-top:1px solid #ffedd5;background:#fffbeb;">
                      <p style="margin:0;color:#94a3b8;font-size:12px;line-height:1.6;">
                        Email tự động từ <strong style="color:#ea580c;">RaceDay</strong> — sự kiện chạy Việt Nam.<br />
                        Không chia sẻ thông tin đăng nhập cho người khác.
                      </p>
                    </td>
                  </tr>
                </table>
              </td>
            </tr>
          </table>
        </body>
        </html>
        """;

    private static string Esc(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
}
