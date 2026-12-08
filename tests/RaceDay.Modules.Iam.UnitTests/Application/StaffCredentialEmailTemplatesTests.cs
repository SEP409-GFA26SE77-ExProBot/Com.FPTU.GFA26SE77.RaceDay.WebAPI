using System.Net;
using RaceDay.Modules.Iam.Application.Users.ProvisionStaff;

namespace RaceDay.Modules.Iam.UnitTests.Application;

public class StaffCredentialEmailTemplatesTests
{
    [Fact]
    public void AccountProvisioned_Builds_Styled_RaceDay_Html_Email()
    {
        var msg = StaffCredentialEmailTemplates.AccountProvisioned(
            notifyEmail: "photo.km5@gmail.com",
            fullName: "Lê Minh <Ảnh>",
            roleName: "Photographer",
            username: "photographerAccount2627",
            plainPassword: "MatKhau@123",
            accountEmail: "photographeraccount2627@staff.raceday.local",
            loginUrl: "http://localhost:3001/",
            eventName: "VnExpress Marathon",
            stationLabel: "KM5 Nước");

        Assert.Equal("photo.km5@gmail.com", msg.To);
        Assert.Equal("[RaceDay] Tài khoản Photographer — kích hoạt nhân sự", msg.Subject);
        Assert.Contains("<!DOCTYPE html>", msg.HtmlBody);
        Assert.Contains("linear-gradient(135deg,#e85d04 0%,#dc2f02 55%,#9d0208 100%)", msg.HtmlBody);
        Assert.Contains("photographerAccount2627", msg.HtmlBody);
        Assert.Contains("MatKhau@123", msg.HtmlBody);
        Assert.Contains("VnExpress Marathon", msg.HtmlBody);
        Assert.Contains(WebUtility.HtmlEncode("KM5 Nước"), msg.HtmlBody);
        Assert.Contains(WebUtility.HtmlEncode("Lê Minh <Ảnh>"), msg.HtmlBody);
        Assert.DoesNotContain("<Ảnh>", msg.HtmlBody);
        Assert.Contains("http://localhost:3001", msg.HtmlBody);
        Assert.NotNull(msg.PlainTextBody);
        Assert.Contains("photographerAccount2627", msg.PlainTextBody!);
    }

    [Fact]
    public void PasswordReset_Builds_Styled_RaceDay_Html_Email()
    {
        var msg = StaffCredentialEmailTemplates.PasswordReset(
            notifyEmail: "staff@example.com",
            fullName: "Nguyễn Văn A",
            username: "racestaffAccount1234",
            plainPassword: "MatKhau@123",
            loginUrl: "http://localhost:3001",
            eventName: "Quy Nhơn 2026");

        Assert.Equal("[RaceDay] Mật khẩu nhân sự đã được khôi phục", msg.Subject);
        Assert.Contains("<!DOCTYPE html>", msg.HtmlBody);
        Assert.Contains(WebUtility.HtmlEncode("KHÔI PHỤC MẬT KHẨU · RACE DAY"), msg.HtmlBody);
        Assert.Contains("racestaffAccount1234", msg.HtmlBody);
        Assert.Contains("MatKhau@123", msg.HtmlBody);
        Assert.Contains(WebUtility.HtmlEncode("Quy Nhơn 2026"), msg.HtmlBody);
    }
}
