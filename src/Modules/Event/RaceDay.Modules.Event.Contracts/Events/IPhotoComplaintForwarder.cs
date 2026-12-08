namespace RaceDay.Modules.Event.Contracts.Events;

/// <summary>
/// Cross-module (Photo → Event): gửi bản sao khiếu nại ảnh của VĐV tới BTC của giải
/// (event_complaints, danh mục "photo"). Photographer vẫn là người xử lý ảnh.
/// </summary>
public interface IPhotoComplaintForwarder
{
    Task ForwardAsync(PhotoComplaintForward request, CancellationToken cancellationToken = default);
}

/// <param name="Kind">"wrong-tag" (gắn sai BIB) hoặc "removal" (yêu cầu gỡ ảnh).</param>
/// <param name="PhotoBibs">BIB đang gắn trên ảnh (có thể rỗng).</param>
public sealed record PhotoComplaintForward(
    Guid EventId,
    Guid ReporterUserId,
    Guid PhotoId,
    Guid DisputeId,
    string Kind,
    string Reason,
    string? PhotoUrl,
    IReadOnlyList<string> PhotoBibs);
