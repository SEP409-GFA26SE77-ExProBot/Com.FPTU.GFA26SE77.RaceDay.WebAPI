namespace RaceDay.RfidGateway.Organizer;

public static class RfidReadRequestRules
{
    public static bool CanConfirm(string? status, IReadOnlyList<string>? tagIds) =>
        string.Equals(status, "Observed", StringComparison.Ordinal)
        && tagIds is { Count: 1 }
        && !string.IsNullOrWhiteSpace(tagIds[0]);

    public static bool CanCancel(string? status) =>
        status is "Pending" or "Reading" or "Observed" or "Ambiguous" or "NoTag";

    public static bool CanRetry(string? status) =>
        status is "Expired" or "Cancelled" or "NoTag" or "Ambiguous";

    public static bool BlocksNewRequest(string? status) => CanCancel(status);

    public static string Describe(string? status) => status switch
    {
        "Pending" => "Đang chờ Gateway nhận yêu cầu.",
        "Reading" => "Gateway đang đọc thẻ.",
        "Observed" => "Đã đọc một EPC. Xác nhận để gán.",
        "Ambiguous" => "Thấy nhiều EPC. Chỉ để một thẻ trong vùng đọc, hoặc thử lại.",
        "NoTag" => "Không thấy thẻ. Đưa một thẻ vào vùng đọc, hoặc thử lại.",
        "Confirmed" => "Đã xác nhận gán. Có thể bật quét checkpoint.",
        "Cancelled" => "Đã hủy yêu cầu.",
        "Expired" => "Yêu cầu đọc đã hết hạn. Hãy thử lại.",
        null or "" => "Chưa có yêu cầu đọc.",
        _ => status
    };
}
