namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Chính chủ đang có đơn trong một nhóm chờ thanh toán: không cho tạo đơn lẻ / nhóm mới
/// (nếu chỉ hủy đơn của chủ nhóm, các đơn hộ còn lại kẹt PendingPayment và nhóm không thanh toán được nữa).
/// </summary>
public static class PendingGroupGuard
{
    public const string Message =
        "Bạn đang có đăng ký nhóm chờ thanh toán trên giải này. Hãy thanh toán hoặc hủy nhóm đó trước khi đăng ký mới.";
}
