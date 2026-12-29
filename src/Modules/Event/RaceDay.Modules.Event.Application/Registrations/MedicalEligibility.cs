namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// VĐV khai có bệnh lý (bất kỳ mã nào khác <c>none</c>) thì bị từ chối ngay khi gửi đơn, không chờ BTC duyệt.
/// </summary>
public static class MedicalEligibility
{
    public const string RefusedMessage =
        "Không thể đăng ký: VĐV có khai báo bệnh lý hoặc tình trạng sức khỏe không đủ điều kiện tham gia giải.";

    public static bool IsEligible(IEnumerable<string?>? medicalCodes)
        => medicalCodes is null || medicalCodes.All(code =>
            string.IsNullOrWhiteSpace(code) || code.Trim().Equals("none", StringComparison.OrdinalIgnoreCase));

    public static string RefusedMemberMessage(string? fullName)
        => $"Không thể đăng ký cho {(string.IsNullOrWhiteSpace(fullName) ? "một thành viên trong nhóm" : fullName.Trim())}: "
           + "người này có khai báo bệnh lý hoặc tình trạng sức khỏe không đủ điều kiện tham gia giải.";
}
