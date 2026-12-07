namespace RaceDay.RfidGateway.Ypd202;

public enum AssignmentReadState
{
    /// <summary>Chưa nối được TCP tới đầu đọc. Cửa sổ đọc chưa mở, vòng lặp còn thử nối lại.</summary>
    Connecting,

    /// <summary>Cửa sổ đọc đang mở.</summary>
    Reading,

    /// <summary>Một lượt hoàn chỉnh có EPC. Đã dừng inventory và giữ kết quả theo yêu cầu.</summary>
    Held,

    /// <summary>Hết cửa sổ, chỉ có lượt hoàn chỉnh rỗng.</summary>
    NoTag,

    /// <summary>Hết cửa sổ mà không có lượt hoàn chỉnh. EpcCount > 0 nghĩa là đã nhận frame EPC.</summary>
    Incomplete,

    /// <summary>Hết cửa sổ vì đầu đọc không phản hồi.</summary>
    ReaderSilent,

    /// <summary>Hết cửa sổ vì lỗi TCP.</summary>
    LinkFailed,

    /// <summary>RaceDay đã có kết quả của yêu cầu này từ trước. Không đọc lại.</summary>
    ServerHasResult
}

public enum AssignmentRoundKind
{
    None,
    Empty,
    Tags,
    UnconfirmedWithEpc,
    Unconfirmed,
    Timeout,
    LinkError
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
    AssignmentRoundKind LastRound)
{
    /// <summary>Cửa sổ đã đóng mà RaceDay không nhận được kết quả nào.</summary>
    public bool ClosedWithoutResult => State is
        AssignmentReadState.Incomplete
        or AssignmentReadState.ReaderSilent
        or AssignmentReadState.LinkFailed;
}
