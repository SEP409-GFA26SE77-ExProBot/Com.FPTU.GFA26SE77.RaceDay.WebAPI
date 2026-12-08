using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public static class OfflineTimingSync
{
    public static async Task SendAsync(
        OfflineTimingStore store,
        OfflineTimingScope scope,
        Guid currentCheckpointId,
        Func<TimingRead, CancellationToken, Task<TimingReadAck>> send,
        Func<Guid, string?>? bibForRegistration,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (currentCheckpointId == Guid.Empty || string.IsNullOrWhiteSpace(scope.ReaderId))
        {
            return;
        }

        var due = store.Due(scope.BaseUrl, scope.OrganizerId, scope.EventId, scope.ReaderId, utcNow);
        foreach (var lap in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (lap.CheckpointId != currentCheckpointId)
            {
                store.MarkBlocked(
                    scope,
                    lap.ReadId,
                    "Đầu đọc không còn ở checkpoint của lượt này. Không gửi theo checkpoint mới.");
                continue;
            }

            if (AlreadyHeld(store, scope, lap))
            {
                store.MarkSuppressed(scope, lap.ReadId, "Đã có lượt trước của vận động viên này tại checkpoint.");
                continue;
            }

            var read = new TimingRead(
                lap.ReadId,
                lap.ReaderId,
                string.IsNullOrWhiteSpace(lap.TagScheme) ? "EPC" : lap.TagScheme,
                lap.Epc,
                SpecifyUtc(lap.ObservedAtUtc),
                string.IsNullOrWhiteSpace(lap.TimestampSource) ? TimestampSources.GatewayClock : lap.TimestampSource);
            try
            {
                var ack = await send(read, cancellationToken);
                if (!IsConfirmed(ack.Outcome) || ack.ReadId != lap.ReadId)
                {
                    store.MarkBlocked(scope, lap.ReadId, "Máy chủ không xác nhận đúng lượt đã gửi.");
                    continue;
                }

                if (ack.RegistrationId != Guid.Empty)
                {
                    store.RememberRegistration(
                        scope,
                        lap.ReadId,
                        ack.RegistrationId,
                        bibForRegistration?.Invoke(ack.RegistrationId));
                }

                store.MarkServerConfirmed(scope, lap.ReadId, ack.Outcome);
            }
            catch (TimingReadRejectedException ex)
            {
                if (ex.StatusCode is 401 or 403)
                {
                    store.MarkBlocked(scope, lap.ReadId, "Đầu đọc bị từ chối hoặc đã thu hồi.");
                }
                else if (ex.StatusCode is 408 or 429 or >= 500)
                {
                    // Lỗi máy chủ tạm thời. Giữ pending để gửi lại đúng readId.
                }
                else if (ex.Message.Contains("chưa được gán", StringComparison.OrdinalIgnoreCase))
                {
                    store.MarkWaitingForMap(scope, lap.ReadId, ex.Message, utcNow.AddSeconds(30));
                }
                else
                {
                    store.MarkBlocked(scope, lap.ReadId, ex.Message);
                }
            }
            catch (HttpRequestException)
            {
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
            }
        }
    }

    private static bool AlreadyHeld(OfflineTimingStore store, OfflineTimingScope scope, OfflineTimingLap lap)
    {
        if (lap.RegistrationId is not Guid registration || registration == Guid.Empty)
        {
            return false;
        }

        return store.List(scope.BaseUrl, scope.OrganizerId, scope.EventId).Any(other =>
            other.ReadId != lap.ReadId
            && other.CheckpointId == lap.CheckpointId
            && other.RegistrationId == registration
            && other.Status != OfflineTimingStatus.Suppressed
            && other.ObservedAtUtc <= lap.ObservedAtUtc);
    }

    private static bool IsConfirmed(string? outcome) =>
        outcome is not null
        && (outcome.Equals("Accepted", StringComparison.OrdinalIgnoreCase)
            || outcome.Equals("Duplicate", StringComparison.OrdinalIgnoreCase));

    private static DateTime SpecifyUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
