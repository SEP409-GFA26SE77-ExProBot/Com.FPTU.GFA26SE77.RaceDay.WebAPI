namespace RaceDay.RfidGateway.Organizer;

public enum OrganizerFailureKind
{
    None,
    SessionExpired,
    Forbidden,
    Offline,
    ReaderNotReady,
    ReadExpired,
    Conflict,
    Cancelled,
    Other
}

public sealed record OrganizerFailure(OrganizerFailureKind Kind, string Message)
{
    public static OrganizerFailure None { get; } = new(OrganizerFailureKind.None, "");
}

public static class OrganizerFailures
{
    public static OrganizerFailure FromHttp(int status, string? serverError)
    {
        var error = string.IsNullOrWhiteSpace(serverError) ? null : serverError.Trim();
        if (status == 401 || Contains(error, "Cần đăng nhập"))
        {
            return new OrganizerFailure(OrganizerFailureKind.SessionExpired, "Phiên đăng nhập đã hết. Hãy đăng nhập lại.");
        }

        if (status == 403 || IsForbidden(error))
        {
            return new OrganizerFailure(
                OrganizerFailureKind.Forbidden,
                error ?? "Thiếu quyền với thao tác này.");
        }

        if (Contains(error, "Yêu cầu đọc đã hết hạn"))
        {
            return new OrganizerFailure(OrganizerFailureKind.ReadExpired, "Yêu cầu đọc đã hết hạn.");
        }

        if (IsReaderNotReady(error))
        {
            return new OrganizerFailure(OrganizerFailureKind.ReaderNotReady, error ?? "Đầu đọc chưa sẵn sàng.");
        }

        if (status == 409)
        {
            return new OrganizerFailure(OrganizerFailureKind.Conflict, error ?? "Xung đột dữ liệu.");
        }

        return new OrganizerFailure(OrganizerFailureKind.Other, error ?? $"RaceDay trả lỗi {status}.");
    }

    public static OrganizerFailure FromTransport(Exception exception, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new OrganizerFailure(OrganizerFailureKind.Cancelled, "Đã hủy thao tác.");
        }

        return new OrganizerFailure(OrganizerFailureKind.Offline, "Mất kết nối tới RaceDay.");
    }

    private static bool IsForbidden(string? error) =>
        Contains(error, "không phải chủ giải")
        || Contains(error, "Chỉ chủ giải")
        || Contains(error, "Thiếu quyền");

    private static bool IsReaderNotReady(string? error) =>
        Contains(error, "Đầu đọc chưa")
        || Contains(error, "Đầu đọc đã bị thu hồi")
        || Contains(error, "Không tìm thấy đầu đọc")
        || Contains(error, "Đầu đọc được gán nhiều");

    private static bool Contains(string? text, string fragment) =>
        !string.IsNullOrWhiteSpace(text)
        && text.Contains(fragment, StringComparison.OrdinalIgnoreCase);
}
