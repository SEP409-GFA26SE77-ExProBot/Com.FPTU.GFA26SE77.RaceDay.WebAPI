using System.Globalization;
using System.Net;

namespace RaceDay.Modules.Event.Application.Prizes;

public static class PrizeEmailTemplates
{
    private static string E(string? s) => WebUtility.HtmlEncode(s ?? string.Empty);

    private static string FormatVnd(decimal amount, string currency)
    {
        var formatted = amount.ToString("#,##0", CultureInfo.GetCultureInfo("vi-VN"));
        return string.Equals(currency, "VND", StringComparison.OrdinalIgnoreCase)
            ? $"{formatted} ₫"
            : $"{formatted} {currency}";
    }

    public static (string Subject, string HtmlBody, string PlainText) BuildAwardGrantedEmail(
        string runnerName,
        string eventName,
        string distanceName,
        string? bibNumber,
        int rank,
        string prizeTitle,
        decimal cashAmount,
        string? itemReward,
        string currency,
        string awardsUrl)
    {
        var subject = $"[RaceDay] Chúc mừng bạn đạt {prizeTitle} — {eventName}";
        var amountStr = cashAmount > 0 ? FormatVnd(cashAmount, currency) : "Hiện vật / Quà tặng";
        var itemRow = string.IsNullOrWhiteSpace(itemReward)
            ? string.Empty
            : $"""
               <tr>
                 <td style="padding:8px 0;color:#64748b;font-size:13px;">Hiện vật kèm theo</td>
                 <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;">{E(itemReward)}</td>
               </tr>
               """;
        var bibText = string.IsNullOrWhiteSpace(bibNumber) ? "—" : bibNumber;

        var html = $"""
<!DOCTYPE html>
<html lang="vi">
<body style="margin:0;padding:24px;background:#f7f5f1;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#0f172a;">
  <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #e2e8f0;box-shadow:0 6px 24px rgba(15,23,42,0.06);">
    <div style="background:linear-gradient(135deg,#f97316,#dc2626);padding:24px 28px;color:#ffffff;">
      <p style="margin:0 0 6px;font-size:11px;letter-spacing:0.14em;text-transform:uppercase;opacity:0.9;font-weight:700;">RACEDAY · THÔNG BÁO TRAO GIẢI</p>
      <h1 style="margin:0;font-size:22px;line-height:1.3;font-weight:800;">Chúc mừng {E(runnerName)}!</h1>
    </div>
    <div style="padding:24px 28px;">
      <p style="margin:0 0 16px;font-size:14px;line-height:1.6;color:#334155;">
        Ban tổ chức <strong>{E(eventName)}</strong> đã chính thức xác nhận bạn đạt giải thưởng trong giải chạy vừa qua.
      </p>
      <div style="background:#fff7ed;border:1px solid #fed7aa;border-radius:12px;padding:16px 18px;margin-bottom:20px;">
        <p style="margin:0 0 4px;font-size:12px;color:#c2410c;font-weight:700;text-transform:uppercase;">{E(prizeTitle)}</p>
        <p style="margin:0;font-size:24px;font-weight:800;color:#ea580c;">{E(amountStr)}</p>
      </div>
      <table style="width:100%;border-collapse:collapse;margin-bottom:20px;">
        <tr>
          <td style="padding:8px 0;color:#64748b;font-size:13px;border-bottom:1px solid #f1f5f9;">Giải chạy</td>
          <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;border-bottom:1px solid #f1f5f9;">{E(eventName)}</td>
        </tr>
        <tr>
          <td style="padding:8px 0;color:#64748b;font-size:13px;border-bottom:1px solid #f1f5f9;">Cự ly · Hạng</td>
          <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;border-bottom:1px solid #f1f5f9;">{E(distanceName)} · Hạng #{rank}</td>
        </tr>
        <tr>
          <td style="padding:8px 0;color:#64748b;font-size:13px;border-bottom:1px solid #f1f5f9;">Số BIB</td>
          <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;border-bottom:1px solid #f1f5f9;">{E(bibText)}</td>
        </tr>
        {itemRow}
      </table>
      <p style="margin:0 0 20px;font-size:13px;line-height:1.6;color:#475569;">
        Vui lòng truy cập mục <strong>Giải thưởng của tôi</strong> trên RaceDay để kiểm tra chi tiết và cập nhật thông tin tài khoản ngân hàng nhận thưởng (nếu có tiền thưởng).
      </p>
      <a href="{E(awardsUrl)}" style="display:inline-block;background:linear-gradient(135deg,#f97316,#dc2626);color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:12px 22px;border-radius:999px;">
        Xem giải thưởng &amp; nhập STK nhận thưởng
      </a>
    </div>
    <div style="padding:14px 28px;background:#f8fafc;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;">
      Email được gửi tự động từ nền tảng RaceDay.
    </div>
  </div>
</body>
</html>
""";

        var plain = $"Chúc mừng {runnerName}! Bạn đạt {prizeTitle} (Hạng #{rank} - {distanceName}) tại {eventName}. "
            + $"Mức thưởng: {amountStr}.{(string.IsNullOrWhiteSpace(itemReward) ? "" : $" Hiện vật: {itemReward}.")} "
            + $"Xem chi tiết và cập nhật tài khoản nhận thưởng tại: {awardsUrl}";

        return (subject, html, plain);
    }

    public static (string Subject, string HtmlBody, string PlainText) BuildAwardPaidEmail(
        string runnerName,
        string eventName,
        string prizeTitle,
        decimal cashAmount,
        string? itemReward,
        string currency,
        string? paymentMethod,
        string? transferReference,
        string? paidNote,
        string awardsUrl)
    {
        var subject = $"[RaceDay] Ban tổ chức đã chi trả {prizeTitle} — {eventName}";
        var amountStr = cashAmount > 0 ? FormatVnd(cashAmount, currency) : "Hiện vật / Quà tặng";
        var methodLabel = paymentMethod switch
        {
            "cash" => "Tiền mặt trực tiếp",
            "in_kind" => "Trao hiện vật",
            _ => "Chuyển khoản ngân hàng"
        };

        var refRow = string.IsNullOrWhiteSpace(transferReference)
            ? string.Empty
            : $"""
               <tr>
                 <td style="padding:8px 0;color:#64748b;font-size:13px;border-bottom:1px solid #f1f5f9;">Mã giao dịch</td>
                 <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;border-bottom:1px solid #f1f5f9;">{E(transferReference)}</td>
               </tr>
               """;

        var noteBlock = string.IsNullOrWhiteSpace(paidNote)
            ? string.Empty
            : $"<p style=\"margin:0 0 18px;padding:12px 14px;background:#f8fafc;border-radius:10px;font-size:13px;color:#334155;\"><strong>Ghi chú từ BTC:</strong> {E(paidNote)}</p>";

        var html = $"""
<!DOCTYPE html>
<html lang="vi">
<body style="margin:0;padding:24px;background:#f7f5f1;font-family:-apple-system,BlinkMacSystemFont,'Segoe UI',Roboto,sans-serif;color:#0f172a;">
  <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #e2e8f0;box-shadow:0 6px 24px rgba(15,23,42,0.06);">
    <div style="background:linear-gradient(135deg,#059669,#047857);padding:24px 28px;color:#ffffff;">
      <p style="margin:0 0 6px;font-size:11px;letter-spacing:0.14em;text-transform:uppercase;opacity:0.9;font-weight:700;">RACEDAY · XÁC NHẬN CHI THƯỞNG</p>
      <h1 style="margin:0;font-size:22px;line-height:1.3;font-weight:800;">Giải thưởng của bạn đã được chi trả</h1>
    </div>
    <div style="padding:24px 28px;">
      <p style="margin:0 0 16px;font-size:14px;line-height:1.6;color:#334155;">
        Xin chào <strong>{E(runnerName)}</strong>, Ban tổ chức <strong>{E(eventName)}</strong> đã xác nhận hoàn tất việc chi trả giải thưởng cho bạn.
      </p>
      <div style="background:#ecfdf5;border:1px solid #a7f3d0;border-radius:12px;padding:16px 18px;margin-bottom:20px;">
        <p style="margin:0 0 4px;font-size:12px;color:#047857;font-weight:700;text-transform:uppercase;">{E(prizeTitle)}</p>
        <p style="margin:0;font-size:24px;font-weight:800;color:#059669;">+{E(amountStr)}</p>
      </div>
      <table style="width:100%;border-collapse:collapse;margin-bottom:18px;">
        <tr>
          <td style="padding:8px 0;color:#64748b;font-size:13px;border-bottom:1px solid #f1f5f9;">Hình thức chi trả</td>
          <td style="padding:8px 0;color:#0f172a;font-size:14px;font-weight:600;text-align:right;border-bottom:1px solid #f1f5f9;">{E(methodLabel)}</td>
        </tr>
        {refRow}
      </table>
      {noteBlock}
      <p style="margin:0 0 20px;font-size:13px;line-height:1.6;color:#475569;">
        Hãy kiểm tra tài khoản ngân hàng và bấm <strong>Xác nhận đã nhận thưởng</strong> trên RaceDay. Nếu chưa nhận được tiền hoặc sai số tiền, bạn có thể gửi khiếu nại giải thưởng kèm bằng chứng ngay tại trang Giải thưởng của tôi.
      </p>
      <a href="{E(awardsUrl)}" style="display:inline-block;background:linear-gradient(135deg,#f97316,#dc2626);color:#ffffff;text-decoration:none;font-weight:700;font-size:14px;padding:12px 22px;border-radius:999px;">
        Xem biên lai &amp; xác nhận đã nhận
      </a>
    </div>
    <div style="padding:14px 28px;background:#f8fafc;border-top:1px solid #e2e8f0;font-size:12px;color:#64748b;">
      Email được gửi tự động từ nền tảng RaceDay.
    </div>
  </div>
</body>
</html>
""";

        var plain = $"Xin chào {runnerName}, Ban tổ chức {eventName} đã xác nhận chi trả {prizeTitle} ({amountStr}, hình thức: {methodLabel}). "
            + $"{(string.IsNullOrWhiteSpace(transferReference) ? "" : $"Mã giao dịch: {transferReference}. ")}"
            + $"Kiểm tra biên lai và xác nhận nhận thưởng tại: {awardsUrl}";

        return (subject, html, plain);
    }
}
