using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public readonly record struct OfflineSyncProgress(int Index, int Total, string BibNumber);

public sealed record OfflineAssignmentSyncResult(
    int Confirmed,
    int Conflicts,
    int Waiting,
    bool SessionExpired,
    string Message);

/// <summary>
/// Gửi từng cặp đã lưu của một giải. Không mở đầu đọc.
/// Chỉ đánh dấu server đã xác nhận khi phản hồi khớp giải, đăng ký và EPC.
/// </summary>
public static class OfflineAssignmentSync
{
    public static async Task<OfflineAssignmentSyncResult> PushAsync(
        OfflineAssignmentStore store,
        string? baseUrl,
        Guid organizerId,
        Guid eventId,
        Func<OfflineAssignment, CancellationToken, Task<ApiCall<SyncedAssignmentItem>>> put,
        IProgress<OfflineSyncProgress>? progress,
        CancellationToken cancellationToken)
    {
        var pending = store.List(baseUrl, organizerId, eventId)
            .Where(item => item.Status != OfflineAssignmentStatus.ServerConfirmed)
            .ToList();
        var confirmed = 0;
        var conflicts = 0;
        var waiting = 0;
        var sessionExpired = false;
        for (var index = 0; index < pending.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pending[index];
            progress?.Report(new OfflineSyncProgress(index + 1, pending.Count, row.BibNumber));
            ApiCall<SyncedAssignmentItem> result;
            try
            {
                result = await put(row, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
            {
                waiting++;
                continue;
            }

            if (result.Succeeded && Matches(row, eventId, result.Value))
            {
                if (store.NoteMatched(baseUrl, organizerId, eventId, row.RegistrationId, result.Value!.TagId))
                {
                    confirmed++;
                }
                else
                {
                    waiting++;
                }

                continue;
            }

            if (result.Failure.Kind == OrganizerFailureKind.SessionExpired)
            {
                sessionExpired = true;
                waiting += pending.Count - index;
                break;
            }

            if (result.Failure.Kind == OrganizerFailureKind.Conflict)
            {
                store.NoteConflict(baseUrl, organizerId, eventId, row.RegistrationId, result.Failure.Message);
                conflicts++;
                continue;
            }

            if (result.Failure.Kind is OrganizerFailureKind.Offline or OrganizerFailureKind.Cancelled)
            {
                waiting++;
                continue;
            }

            waiting++;
        }

        var message = sessionExpired
            ? $"Phiên đăng nhập đã hết. Hãy đăng nhập lại. Server đã xác nhận {confirmed}. Xung đột {conflicts}. Còn chờ {waiting}."
            : $"Server đã xác nhận {confirmed}. Xung đột {conflicts}. Còn chờ {waiting}.";
        return new OfflineAssignmentSyncResult(confirmed, conflicts, waiting, sessionExpired, message);
    }

    private static bool Matches(OfflineAssignment row, Guid eventId, SyncedAssignmentItem? saved)
    {
        if (saved is null || saved.EventId != eventId || saved.EventId != row.EventId || saved.RegistrationId != row.RegistrationId)
        {
            return false;
        }

        return EpcText.TryNormalize(saved.TagId, out var epc)
            && string.Equals(epc, row.Epc, StringComparison.OrdinalIgnoreCase);
    }
}
