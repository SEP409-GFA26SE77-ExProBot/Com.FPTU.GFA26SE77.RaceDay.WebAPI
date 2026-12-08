namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Một lần tải gắn với giải và cự ly lúc bấm. Response đến muộn vẫn ghi đúng phạm vi đó.
/// </summary>
public static class OfflineBibDownload
{
    public static async Task<OfflineBibDownloadResult> RunAsync(
        OfflineBibStore store,
        OfflineDownloadScope scope,
        Func<Guid, CancellationToken, Task<ApiCall<List<RegistrationItem>>>> fetch,
        Func<bool> selectionStillMatches,
        CancellationToken cancellationToken,
        DateTime? downloadedAtUtc = null)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Cancelled(scope, SafeMatches(selectionStillMatches));
        }

        if (!OfflineEnvironmentKey.TryCreate(scope.BaseUrl, out _))
        {
            return Failed(scope, selectionStillMatches(), new OrganizerFailure(OrganizerFailureKind.Other, "API BaseUrl không hợp lệ."));
        }

        if (scope.OrganizerId == Guid.Empty)
        {
            return Failed(
                scope,
                selectionStillMatches(),
                new OrganizerFailure(OrganizerFailureKind.Other, "Phiên đăng nhập không có mã người tổ chức."));
        }

        ApiCall<List<RegistrationItem>> call;
        try
        {
            call = await fetch(scope.EventId, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return Cancelled(scope, SafeMatches(selectionStillMatches));
        }

        var applies = SafeMatches(selectionStillMatches);
        if (cancellationToken.IsCancellationRequested || call.Failure.Kind == OrganizerFailureKind.Cancelled)
        {
            return Cancelled(scope, applies);
        }

        if (!call.Succeeded)
        {
            return Failed(scope, applies, call.Failure);
        }

        try
        {
            var saved = store.Commit(scope, call.Value, downloadedAtUtc ?? DateTime.UtcNow);
            var lead = saved.Registrations.Count == 0
                ? "Đã tải thành công 0 BIB"
                : $"Đã tải {saved.Registrations.Count} BIB";
            var place = $"{saved.EventName} · {saved.DistanceName}";
            var message = applies
                ? $"{lead}. {place}. Lúc {OfflineBibClock.FormatVietnam(saved.DownloadedAtUtc)}."
                : $"{lead} cho {place}. Lựa chọn trên màn hình đã đổi, số lượng không gắn vào lựa chọn hiện tại.";
            return new OfflineBibDownloadResult(
                OfflineBibDownloadStatus.Saved,
                scope,
                saved.Registrations.Count,
                saved.DownloadedAtUtc,
                applies,
                message,
                null,
                OrganizerFailureKind.None);
        }
        catch (OfflineBibWriteException ex)
        {
            return new OfflineBibDownloadResult(
                OfflineBibDownloadStatus.NotWritable,
                scope,
                0,
                null,
                SafeMatches(selectionStillMatches),
                ex.Message,
                ex.StoragePath,
                OrganizerFailureKind.Other);
        }
    }

    private static bool SafeMatches(Func<bool> selectionStillMatches)
    {
        try
        {
            return selectionStillMatches();
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            return false;
        }
    }

    private static OfflineBibDownloadResult Cancelled(OfflineDownloadScope scope, bool applies) =>
        new(
            OfflineBibDownloadStatus.Cancelled,
            scope,
            0,
            null,
            applies,
            $"Đã hủy tải danh sách BIB của {Clean(scope.EventName)} · {Clean(scope.DistanceName)}. Bản trên máy không đổi.",
            null,
            OrganizerFailureKind.Cancelled);

    private static OfflineBibDownloadResult Failed(OfflineDownloadScope scope, bool applies, OrganizerFailure failure)
    {
        var detail = string.IsNullOrWhiteSpace(failure.Message) ? "Không tải được danh sách BIB." : failure.Message;
        return new OfflineBibDownloadResult(
            OfflineBibDownloadStatus.Failed,
            scope,
            0,
            null,
            applies,
            $"Không tải được danh sách BIB của {Clean(scope.EventName)} · {Clean(scope.DistanceName)}. {detail}",
            null,
            failure.Kind);
    }

    private static string Clean(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
}
