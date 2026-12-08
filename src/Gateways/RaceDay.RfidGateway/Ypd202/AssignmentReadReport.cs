namespace RaceDay.RfidGateway.Ypd202;

public enum AssignmentReadState
{
    /// <summary>Chưa nối được TCP tới đầu đọc. Thao tác gán vẫn mở, vòng lặp còn thử nối lại.</summary>
    Connecting,

    /// <summary>Thao tác gán đang mở. Lượt rỗng hoặc nhiều thẻ vẫn ở trạng thái này.</summary>
    Reading,

    /// <summary>Một lượt hoàn chỉnh có đúng một EPC. Đã dừng inventory và giữ kết quả theo yêu cầu.</summary>
    Held,

    /// <summary>Không còn dùng cho thao tác đang chờ. Giữ lại để không đổi thứ tự giá trị.</summary>
    NoTag,

    /// <summary>Không còn dùng cho thao tác đang chờ. Giữ lại để không đổi thứ tự giá trị.</summary>
    Incomplete,

    /// <summary>Không còn dùng cho thao tác đang chờ. Giữ lại để không đổi thứ tự giá trị.</summary>
    ReaderSilent,

    /// <summary>Không còn dùng cho thao tác đang chờ. Giữ lại để không đổi thứ tự giá trị.</summary>
    LinkFailed,

    /// <summary>RaceDay đã có kết quả của yêu cầu này từ trước. Không đọc lại.</summary>
    ServerHasResult
}

public enum AssignmentRoundKind
{
    None,
    Empty,
    Tags,
    Multiple,
    UnconfirmedWithEpc,
    Unconfirmed,
    Timeout,
    LinkError,
    Corrupt
}

/// <summary>
/// Tình trạng đọc của một yêu cầu gán, nhìn từ phía đầu đọc.
/// Trạng thái trên RaceDay vẫn là nguồn quyết định việc xác nhận.
/// </summary>
public sealed record AssignmentReadReport(
    Guid RequestId,
    string ReaderId,
    Guid? RegistrationId,
    AssignmentReadState State,
    int EpcCount,
    bool Posted,
    AssignmentRoundKind LastRound,
    string? HeldEpc = null)
{
    /// <summary>Cửa sổ đã đóng mà RaceDay không nhận được kết quả nào.</summary>
    public bool ClosedWithoutResult => State is
        AssignmentReadState.Incomplete
        or AssignmentReadState.ReaderSilent
        or AssignmentReadState.LinkFailed;
}
