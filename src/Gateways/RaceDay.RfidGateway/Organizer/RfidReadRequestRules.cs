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
    /// Thao tác đang tự đọc thì không bắt bấm Thử lại. Thử lại chỉ cho yêu cầu đã kết thúc.
    /// </summary>
    public static bool CanRetry(string? status, AssignmentReadReport? local) =>
        local?.State is not (AssignmentReadState.Reading or AssignmentReadState.Connecting)
        && CanRetry(status);

    public static bool BlocksNewRequest(string? status) => CanCancel(status);

    public static string Describe(string? status) => status switch
    {
        "Pending" => "Đang chờ Gateway nhận yêu cầu.",
        "Reading" => "Đang chờ thẻ…",
        "Observed" => "Đã đọc một EPC và đang giữ kết quả. Có thể lấy thẻ ra rồi bấm Xác nhận gán.",
        "Ambiguous" => "Có nhiều thẻ. Hãy giữ lại một thẻ trước anten.",
        "NoTag" => "Đang chờ thẻ…",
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
            AssignmentReadState.Connecting => local.LastRound == AssignmentRoundKind.LinkError
                ? "Lỗi kết nối TCP tới đầu đọc. Đang nối lại. Có thể bấm Hủy."
                : "Chưa kết nối được đầu đọc. Gateway đang thử nối lại. Có thể bấm Hủy.",
            AssignmentReadState.Reading => local.LastRound switch
            {
                AssignmentRoundKind.Empty => "Đang chờ thẻ…",
                AssignmentRoundKind.Multiple => "Có nhiều thẻ. Hãy giữ lại một thẻ trước anten.",
                AssignmentRoundKind.UnconfirmedWithEpc =>
                    "Có frame EPC nhưng lượt chưa có frame kết thúc. Chưa giữ EPC, vẫn đang đọc.",
                AssignmentRoundKind.Unconfirmed =>
                    "Lượt chưa có frame kết thúc và chưa có EPC. Vẫn đang chờ thẻ.",
                AssignmentRoundKind.Timeout => "Đầu đọc chưa phản hồi (timeout). Vẫn đang chờ thẻ. Có thể bấm Hủy.",
                AssignmentRoundKind.LinkError => "Lỗi kết nối TCP tới đầu đọc. Đang nối lại. Có thể bấm Hủy.",
                AssignmentRoundKind.Corrupt => "Frame đầu đọc hỏng. Vẫn đang chờ thẻ. Có thể bấm Hủy.",
                _ => "Đang chờ thẻ…"
            },
            AssignmentReadState.Held => local.Posted
                ? "Đã đọc xong và đang giữ kết quả. Chờ RaceDay ghi nhận."
                : "Đã đọc được EPC và đang giữ kết quả. Chưa gửi được lên RaceDay, Gateway đang gửi lại. Không cần đặt lại thẻ.",
            AssignmentReadState.NoTag => Describe("NoTag"),
            AssignmentReadState.Incomplete => local.EpcCount > 0
                ? "Có frame EPC nhưng lượt chưa có frame kết thúc. Chưa giữ EPC."
                : "Lượt chưa có frame kết thúc. Vẫn đang chờ thẻ.",
            AssignmentReadState.ReaderSilent =>
                "Đầu đọc chưa phản hồi (timeout). Vẫn đang chờ thẻ. Có thể bấm Hủy.",
            AssignmentReadState.LinkFailed =>
                "Lỗi kết nối TCP tới đầu đọc. Đang nối lại. Có thể bấm Hủy.",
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
            AssignmentReadState.Connecting => "đang nối lại",
            AssignmentReadState.Held => local.Posted ? null : "đã giữ EPC, đang gửi lại",
            AssignmentReadState.Incomplete => local.EpcCount > 0
                ? "có frame EPC, chưa kết thúc lượt"
                : "chưa kết thúc lượt",
            AssignmentReadState.ReaderSilent => "đầu đọc timeout",
            AssignmentReadState.LinkFailed => "lỗi TCP",
            AssignmentReadState.Reading => local.LastRound switch
            {
                AssignmentRoundKind.Empty => "Đang chờ thẻ…",
                AssignmentRoundKind.Multiple => "nhiều thẻ",
                AssignmentRoundKind.UnconfirmedWithEpc => "có frame EPC, chưa kết thúc lượt",
                AssignmentRoundKind.Unconfirmed => "chưa kết thúc lượt",
                AssignmentRoundKind.Timeout => "timeout, vẫn đang chờ",
                AssignmentRoundKind.LinkError => "lỗi TCP, đang nối lại",
                AssignmentRoundKind.Corrupt => "frame hỏng",
                _ => "Đang chờ thẻ…"
            },
            _ => null
        };
        return detail is null ? text : $"{text} · {detail}";
    }
}
