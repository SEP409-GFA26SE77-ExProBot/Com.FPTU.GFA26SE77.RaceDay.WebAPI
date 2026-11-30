namespace RaceDay.Modules.Photo.Domain;

/// <summary>WrongTag: ảnh bị gắn sai BIB (photographer sửa BIB). Removal: VĐV yêu cầu gỡ ảnh (duyệt = ẩn cả ảnh).</summary>
public enum PhotoDisputeKind
{
    WrongTag = 0,
    Removal = 1
}

public enum PhotoStatus
{
    Pending = 0,
    Queued = 1,
    Processing = 2,
    Matched = 3,
    NeedsReview = 4,
    ManualCorrected = 5,
    Discarded = 6,
    Failed = 7,
    RunnerReported = 8
}

public enum PhotoTagSource
{
    Ocr = 0,
    Manual = 1
}

public enum PhotoDisputeStatus
{
    Open = 0,
    Approved = 1,
    Rejected = 2
}
