using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.Organizer;

public static class RfidReadRequestRules
{
    public static bool CanConfirm(string? status, IReadOnlyList<string>? tagIds) =>
        string.Equals(status, "Observed", StringComparison.Ordinal)
        && tagIds is { Count: 1 }
        && !string.IsNullOrWhiteSpace(tagIds[0]);

    public static bool CanConfirmSelection(
        string? status,
        IReadOnlyList<string>? tagIds,
        Guid requestRegistrationId,
        string? requestReaderId,
        Guid selectedRegistrationId,
        string? selectedReaderId) =>
        CanConfirm(status, tagIds)
        && AssignmentSessionPolicy.SameSelection(
            requestRegistrationId,
            requestReaderId,
            selectedRegistrationId,
            selectedReaderId);

    public static bool CanCancel(string? status) =>
        status is "Pending" or "Reading" or "Observed" or "Ambiguous" or "NoTag";

    public static bool CanRetry(string? status) =>
        status is "Expired" or "Cancelled" or "NoTag" or "Ambiguous";

    /// <summary>
    /// Đầu đọc đã đóng cửa sổ 3 giây mà RaceDay không nhận kết quả nào (Unconfirmed, timeout, lỗi TCP)
    /// thì yêu cầu vẫn là Reading trên RaceDay. Cho thử lại ngay, không bắt chờ hết hạn.
    /// </summary>
    public static bool CanRetry(string? status, AssignmentReadReport? local) =>
        CanRetry(status)
        || (status is "Reading" && local is { ClosedWithoutResult: true });

    public static bool BlocksNewRequest(string? status) => CanCancel(status);

    public static string Describe(string? status) => status switch
    {
        "Pending" => "Đang chờ Gateway nhận yêu cầu.",
        "Reading" => "Gateway đang đọc thẻ.",
        "Observed" => "Đã đọc một EPC và đang giữ kết quả. Có thể lấy thẻ ra rồi bấm Xác nhận gán.",
        "Ambiguous" => "Thấy nhiều EPC. Chỉ để một thẻ trong vùng đọc rồi bấm Thử lại, hoặc hủy.",
        "NoTag" => "Không thấy thẻ. Đưa một thẻ vào vùng đọc rồi bấm Thử lại.",
        "Confirmed" => "Đã xác nhận gán. Có thể bật quét checkpoint.",
        "Cancelled" => "Đã hủy yêu cầu.",
        "Expired" => "Yêu cầu đọc đã hết hạn. Hãy thử lại.",
        null or "" => "Chưa có yêu cầu đọc.",
        _ => status
    };

    /// <summary>
    /// Khi RaceDay còn ghi Pending hoặc Reading, tình trạng phía đầu đọc cho biết vì sao chưa có kết quả.
    /// </summary>
    public static string Describe(string? status, AssignmentReadReport? local)
    {
        if (local is null || status is not ("Pending" or "Reading"))
        {
            return Describe(status);
        }

        return local.State switch
        {
            AssignmentReadState.Connecting =>
                "Chưa kết nối được đầu đọc. Gateway đang thử nối lại. Kiểm tra IP, cổng và nguồn đầu đọc.",
            AssignmentReadState.Reading => local.LastRound switch
            {
                AssignmentRoundKind.Empty =>
                    "Gateway đang đọc thẻ. Lượt vừa rồi không thấy thẻ, đang thử lại trong cửa sổ 3 giây.",
                AssignmentRoundKind.UnconfirmedWithEpc =>
                    "Đầu đọc đã trả EPC nhưng lượt đọc chưa hoàn chỉnh (Unconfirmed). Đang thử lại.",
                AssignmentRoundKind.Unconfirmed => "Lượt đọc chưa hoàn chỉnh (Unconfirmed). Đang thử lại.",
                AssignmentRoundKind.Timeout => "Đầu đọc chưa phản hồi (timeout). Đang thử lại.",
                AssignmentRoundKind.LinkError => "Lỗi kết nối TCP tới đầu đọc. Đang thử nối lại.",
                _ => Describe(status)
            },
            AssignmentReadState.Held => local.Posted
                ? "Đã đọc xong và đang giữ kết quả. Chờ RaceDay ghi nhận."
                : "Đã đọc được EPC và đang giữ kết quả. Chưa gửi được lên RaceDay, Gateway đang gửi lại. Không cần đặt lại thẻ.",
            AssignmentReadState.NoTag => local.Posted
                ? Describe("NoTag")
                : "Không thấy thẻ trong 3 giây. Chưa gửi được kết quả lên RaceDay, Gateway đang gửi lại.",
            AssignmentReadState.Incomplete => local.EpcCount > 0
                ? "Đầu đọc đã trả EPC nhưng không có lượt đọc hoàn chỉnh trong 3 giây (Unconfirmed). " +
                  "EPC chưa được ghi nhận. Bấm Thử lại."
                : "Không có lượt đọc hoàn chỉnh trong 3 giây (Unconfirmed). Bấm Thử lại.",
            AssignmentReadState.ReaderSilent =>
                "Đầu đọc không phản hồi trong 3 giây (timeout). Kiểm tra đầu đọc rồi bấm Thử lại.",
            AssignmentReadState.LinkFailed =>
                "Lỗi kết nối TCP tới đầu đọc. Kiểm tra mạng và đầu đọc rồi bấm Thử lại.",
            _ => Describe(status)
        };
    }

    /// <summary>Nhãn ngắn cạnh trạng thái RaceDay, để phân biệt bốn tình huống trên đầu đọc thật.</summary>
    public static string StatusLabel(string? status, AssignmentReadReport? local)
    {
        var text = string.IsNullOrWhiteSpace(status) ? "—" : status;
        if (local is null || status is not ("Pending" or "Reading"))
        {
            return text;
        }

        var detail = local.State switch
        {
            AssignmentReadState.Connecting => "chưa nối được đầu đọc",
            AssignmentReadState.Held => local.Posted ? null : "đã giữ EPC, đang gửi lại",
            AssignmentReadState.NoTag => local.Posted ? null : "không thấy thẻ, đang gửi lại",
            AssignmentReadState.Incomplete => local.EpcCount > 0
                ? "Unconfirmed, đã nhận EPC"
                : "Unconfirmed",
            AssignmentReadState.ReaderSilent => "đầu đọc timeout",
            AssignmentReadState.LinkFailed => "lỗi TCP",
            AssignmentReadState.Reading => local.LastRound switch
            {
                AssignmentRoundKind.Empty => "lượt rỗng, đang thử lại",
                AssignmentRoundKind.UnconfirmedWithEpc => "Unconfirmed có EPC, đang thử lại",
                AssignmentRoundKind.Unconfirmed => "Unconfirmed, đang thử lại",
                AssignmentRoundKind.Timeout => "timeout, đang thử lại",
                AssignmentRoundKind.LinkError => "lỗi TCP, đang nối lại",
                _ => null
            },
            _ => null
        };
        return detail is null ? text : $"{text} · {detail}";
    }
}
