namespace RaceDay.RfidGateway.Organizer;

public enum GatewayAttachKind
{
    Reuse,
    Start,
    Failed
}

public readonly record struct GatewayAttachResult(GatewayAttachKind Kind, string Message);

public readonly record struct GatewaySurface(bool Running, bool CheckpointTiming, int Connections);

public enum AssignmentLaunchStatus
{
    CreateFailed,
    Started,
    Reused,
    StartFailed
}

public enum ScanStartKind
{
    Rejected,

    /// <summary>Phiên Gateway trong ứng dụng đang chạy đúng đầu đọc này. Thành công thì bật quét tại máy.</summary>
    LocalSession,

    /// <summary>Chỉ gửi lệnh lên RaceDay. Phiên trong ứng dụng không được cấp quyền quét.</summary>
    ServerOnly
}

public readonly record struct ScanStartPlan(ScanStartKind Kind, string ReaderId, string Message);

public sealed record AssignmentLaunchResult(
    AssignmentLaunchStatus Status,
    ReadRequestItem? Request,
    string Message,
    OrganizerFailure Failure)
{
    public bool GatewayReady => Status is AssignmentLaunchStatus.Started or AssignmentLaunchStatus.Reused;
}

/// <summary>
/// Quy tắc tab Gán EPC và một phiên Gateway dùng chung hai tab.
/// Đổi tab không nằm ở đây vì form không có handler: bề mặt giữ nguyên.
/// </summary>
public static class AssignmentSessionPolicy
{
    public const string ScanBusyMessage =
        "Đầu đọc đang quét checkpoint. Dừng Gateway trước khi gán EPC.";

    public const string ReadPrompt = "Chọn BIB và đầu đọc đã ghép, rồi bấm Đọc thẻ.";

    public static bool IsScanBusy(bool gatewayRunning, bool checkpointTimingEnabled) =>
        gatewayRunning && checkpointTimingEnabled;

    public static GatewaySurface AfterTabChange(GatewaySurface surface) => surface;

    /// <summary>Một dòng trạng thái của phiên Gateway dùng chung, hiện giống nhau trên hai tab.</summary>
    public static string DescribeGateway(
        bool gatewayRunning,
        string? sessionReaderId,
        bool checkpointTimingEnabled,
        string? openRequestStatus,
        string? checkpointPower = null)
    {
        if (!gatewayRunning)
        {
            return "Gateway: Đang dừng";
        }

        var reader = string.IsNullOrWhiteSpace(sessionReaderId) ? "" : $" · {sessionReaderId.Trim()}";
        if (checkpointTimingEnabled)
        {
            var power = string.IsNullOrWhiteSpace(checkpointPower) ? "" : $" · {checkpointPower.Trim()}";
            return $"Gateway: Đang quét checkpoint{power}{reader}";
        }

        return RfidReadRequestRules.BlocksNewRequest(openRequestStatus)
            ? $"Gateway: Đang chạy{reader} · phục vụ gán EPC, chưa quét checkpoint"
            : $"Gateway: Đang chạy{reader} · chờ lệnh, chưa quét checkpoint";
    }

    /// <summary>
    /// Phản hồi của một yêu cầu chỉ được áp vào tab khi đó vẫn là yêu cầu đang mở.
    /// Sau hủy, hết hạn hoặc thử lại, phản hồi đến muộn của yêu cầu cũ bị bỏ.
    /// </summary>
    public static bool IsCurrent(Guid? currentRequestId, Guid incomingRequestId) =>
        currentRequestId is Guid current
        && current != Guid.Empty
        && current == incomingRequestId;

    /// <summary>
    /// Bật quét checkpoint nhắm vào đầu đọc của phiên đang chạy; khi Gateway dừng thì nhắm vào đầu đọc đang chọn.
    /// Đầu đọc còn yêu cầu gán chưa kết thúc thì không bật.
    /// </summary>
    public static ScanStartPlan PlanScanStart(
        bool gatewayRunning,
        string? sessionReaderId,
        string? selectedReaderId,
        string? openRequestStatus,
        string? openRequestReaderId)
    {
        var local = gatewayRunning && !string.IsNullOrWhiteSpace(sessionReaderId);
        var target = (local ? sessionReaderId : selectedReaderId)?.Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            return new ScanStartPlan(
                ScanStartKind.Rejected,
                "",
                "Chạy Gateway hoặc chọn đầu đọc đã ghép trước khi bật quét.");
        }

        if (RfidReadRequestRules.BlocksNewRequest(openRequestStatus)
            && string.Equals(openRequestReaderId?.Trim(), target, StringComparison.OrdinalIgnoreCase))
        {
            return new ScanStartPlan(
                ScanStartKind.Rejected,
                target,
                "Đầu đọc đang có yêu cầu gán chưa kết thúc. Xác nhận hoặc hủy yêu cầu trước khi bật quét checkpoint.");
        }

        return local
            ? new ScanStartPlan(
                ScanStartKind.LocalSession,
                target,
                "Đã bật quét checkpoint. Đưa BIB qua đầu đọc.")
            : new ScanStartPlan(
                ScanStartKind.ServerOnly,
                target,
                "Đã gửi lệnh bật quét lên RaceDay. Gateway trong ứng dụng này đang dừng nên chưa quét. " +
                "Chạy Gateway rồi bấm Bật quét checkpoint lần nữa để quét tại máy này.");
    }

    public static bool SameSelection(
        Guid requestRegistrationId,
        string? requestReaderId,
        Guid selectedRegistrationId,
        string? selectedReaderId) =>
        requestRegistrationId != Guid.Empty
        && requestRegistrationId == selectedRegistrationId
        && !string.IsNullOrWhiteSpace(requestReaderId)
        && string.Equals(requestReaderId.Trim(), selectedReaderId?.Trim(), StringComparison.OrdinalIgnoreCase);

    public static string? RejectRead(
        bool hasBib,
        string? selectedReaderId,
        string? configuredReaderId,
        bool configReady,
        bool scanBusy,
        string? openStatus)
    {
        if (!hasBib || string.IsNullOrWhiteSpace(selectedReaderId))
        {
            return "Chọn BIB và một đầu đọc đã ghép.";
        }

        if (!configReady || string.IsNullOrWhiteSpace(configuredReaderId))
        {
            return "Hãy ghép và lưu cấu hình local của đầu đọc này trước khi đọc thẻ.";
        }

        if (!string.Equals(selectedReaderId.Trim(), configuredReaderId.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return "File cấu hình local không khớp đầu đọc đang chọn.";
        }

        if (scanBusy)
        {
            return ScanBusyMessage;
        }

        if (RfidReadRequestRules.BlocksNewRequest(openStatus))
        {
            return "Đầu đọc đang có yêu cầu đọc chưa kết thúc.";
        }

        return null;
    }

    public static GatewayAttachKind Attach(bool gatewayRunning, string? runningReaderId, string selectedReaderId)
    {
        if (!gatewayRunning)
        {
            return GatewayAttachKind.Start;
        }

        return string.Equals(runningReaderId?.Trim(), selectedReaderId.Trim(), StringComparison.OrdinalIgnoreCase)
            ? GatewayAttachKind.Reuse
            : GatewayAttachKind.Failed;
    }

    public static async Task<AssignmentLaunchResult> LaunchAsync(
        Func<CancellationToken, Task<ApiCall<ReadRequestItem>>> create,
        Func<Guid, CancellationToken, Task<ApiCall<ReadRequestItem>>> cancel,
        Func<ReadRequestItem, CancellationToken, Task<GatewayAttachResult>> attach,
        CancellationToken cancellationToken)
    {
        var created = await create(cancellationToken);
        if (!created.Succeeded || created.Value is null || created.Value.RequestId == Guid.Empty)
        {
            return new AssignmentLaunchResult(
                AssignmentLaunchStatus.CreateFailed,
                null,
                created.Failure.Message,
                created.Failure);
        }

        GatewayAttachResult attached;
        try
        {
            attached = await attach(created.Value, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            attached = new GatewayAttachResult(GatewayAttachKind.Failed, ex.Message);
        }

        if (attached.Kind == GatewayAttachKind.Failed)
        {
            var cancelled = await cancel(created.Value.RequestId, cancellationToken);
            var message = attached.Message;
            if (!cancelled.Succeeded)
            {
                message = string.IsNullOrWhiteSpace(message)
                    ? cancelled.Failure.Message
                    : message + " " + cancelled.Failure.Message;
            }

            return new AssignmentLaunchResult(
                AssignmentLaunchStatus.StartFailed,
                cancelled.Succeeded ? cancelled.Value ?? created.Value : created.Value,
                string.IsNullOrWhiteSpace(message) ? "Không mở được Gateway." : message,
                cancelled.Succeeded ? OrganizerFailure.None : cancelled.Failure);
        }

        var ready = attached.Kind == GatewayAttachKind.Reuse
            ? AssignmentLaunchStatus.Reused
            : AssignmentLaunchStatus.Started;
        var readyMessage = string.IsNullOrWhiteSpace(attached.Message)
            ? ready == AssignmentLaunchStatus.Reused
                ? "Đã tạo yêu cầu đọc. Gateway đang chạy sẽ nộp EPC."
                : "Đã tạo yêu cầu đọc và mở Gateway ở chế độ chờ gán."
            : attached.Message;
        return new AssignmentLaunchResult(ready, created.Value, readyMessage, OrganizerFailure.None);
    }
}
