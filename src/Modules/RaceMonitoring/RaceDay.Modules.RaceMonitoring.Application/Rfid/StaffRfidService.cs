using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public sealed record StaffAssignmentView(
    Guid MemberId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string ExternalId,
    string StationId,
    string? EventName,
    string? CheckpointName);

public sealed record StaffReaderView(
    string ReaderId,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string StationId,
    string? EventName,
    string? CheckpointName);

public sealed record StaffSessionOpened(
    Guid SessionId,
    string Secret,
    DateTime ExpiresAtUtc,
    DateTime ServerNowUtc,
    string State,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId,
    string ReaderId);

public sealed record StaffSessionStatusView(
    Guid SessionId,
    string State,
    string BoardMode,
    DateTime ExpiresAtUtc,
    DateTime ServerNowUtc,
    bool ReaderPaired);

public sealed record StaffTimelineItem(
    Guid Id,
    long Sequence,
    DateTime OccurredAtUtc,
    string? BibNumber,
    Guid? CheckpointId,
    string? SourceType,
    bool Simulated);

public sealed class StaffRfidService(
    ICurrentUserAccessor currentUser,
    IActiveRaceStaffCheckpointQuery assignments,
    IRfidReaderRepository readers,
    StaffGatewaySessionStore sessions,
    RfidReadRequestBoard board,
    IEventCheckpointQuery checkpointNames,
    IEventOrganizerAccessQuery events,
    ICheckpointScanRepository scans,
    ITimingReadResolver timing,
    IStaffTimingIngest ingest,
    IRaceEventLogRepository logs,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<StaffAssignmentView>> ListAssignmentsAsync(CancellationToken cancellationToken)
    {
        var userId = RequireStaff();
        var grants = await StaffCheckpointGateway.LoadAsync(assignments, userId, cancellationToken);
        var views = new List<StaffAssignmentView>();
        foreach (var grant in grants)
        {
            var names = await NamesAsync(grant, cancellationToken);
            views.Add(ToAssignment(grant, names));
        }

        return views;
    }

    public async Task<IReadOnlyList<StaffReaderView>> ListReadersAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var grant = await RequireGrantAsync(eventId, cancellationToken);
        var rows = await readers.ListByEventAsync(eventId, cancellationToken);
        var names = await NamesAsync(grant, cancellationToken);
        return StaffReaderScope.PairedAt(grant, rows)
            .Select(reader => ToReader(reader, grant, names))
            .ToArray();
    }

    public async Task<StaffReaderView> GetReaderAsync(string readerId, CancellationToken cancellationToken)
    {
        var userId = RequireStaff();
        var reader = await readers.FindByReaderIdAsync(readerId, cancellationToken);
        var grants = await StaffCheckpointGateway.LoadAsync(assignments, userId, cancellationToken);
        var grant = reader is null
            ? null
            : grants.SingleOrDefault(item =>
                item.EventId == reader.EventId
                && item.DistanceId == reader.DistanceId
                && item.CheckpointId == reader.CheckpointId
                && grants.Count(other => other.EventId == reader.EventId) == 1);
        if (reader is null || grant is null)
        {
            throw new StaffRfidForbiddenException("Đầu đọc không thuộc trạm được phân công.");
        }

        var paired = StaffReaderScope.RequirePaired(grant, reader);
        var names = await NamesAsync(grant, cancellationToken);
        return ToReader(paired, grant, names);
    }

    public async Task<StaffSessionOpened> OpenAsync(
        Guid eventId,
        string readerId,
        DateTime jwtExpiresAtUtc,
        CancellationToken cancellationToken)
    {
        var grant = await RequireGrantAsync(eventId, cancellationToken);
        var reader = StaffReaderScope.RequirePaired(
            grant,
            await readers.FindByReaderIdAsync(readerId, cancellationToken));
        var now = UtcNow();
        var opened = sessions.TryOpen(
            RequireStaff(),
            grant.MemberId,
            reader.ReaderId,
            grant.EventId,
            grant.DistanceId,
            grant.CheckpointId,
            grant.StationId,
            now,
            jwtExpiresAtUtc);
        return opened.Failure switch
        {
            StaffSessionFailure.None => new StaffSessionOpened(
                opened.Lease!.SessionId,
                opened.Secret!,
                opened.Lease.ExpiresAtUtc,
                now,
                "idle",
                grant.EventId,
                grant.DistanceId,
                grant.CheckpointId,
                reader.ReaderId),
            StaffSessionFailure.Busy => throw new RfidConflictException(StaffGatewaySessionStore.BusyMessage),
            StaffSessionFailure.JwtExpired => throw new StaffSessionUnauthorizedException("JWT đã hết hạn."),
            _ => throw new StaffSessionUnauthorizedException("Không mở được phiên.")
        };
    }

    public Task<StaffSessionStatusView> StatusAsync(
        Guid sessionId,
        string? secret,
        CancellationToken cancellationToken)
        => WithSessionAsync(sessionId, secret, releaseOnDeny: true, async (lease, grant, reader, cancellation) =>
        {
            _ = grant;
            _ = cancellation;
            return await Task.FromResult(Status(lease, reader));
        }, cancellationToken);

    public Task<StaffSessionStatusView> RenewAsync(
        Guid sessionId,
        string? secret,
        DateTime jwtExpiresAtUtc,
        CancellationToken cancellationToken)
        => WithSessionAsync(sessionId, secret, releaseOnDeny: true, (lease, grant, reader, _) =>
        {
            var renewed = sessions.Renew(sessionId, lease.UserId, secret, UtcNow(), jwtExpiresAtUtc);
            if (renewed.Failure == StaffSessionFailure.JwtExpired)
            {
                throw new StaffSessionUnauthorizedException("JWT đã hết hạn.");
            }

            EnsureSession(renewed);
            return Task.FromResult(Status(renewed.Lease!, reader));
        }, cancellationToken);

    public Task<StaffSessionStatusView> SetScanningAsync(
        Guid sessionId,
        string? secret,
        bool scanning,
        CancellationToken cancellationToken)
        => WithSessionAsync(sessionId, secret, releaseOnDeny: true, (lease, grant, reader, _) =>
        {
            if (scanning && !board.TryBeginStaffScan(reader.ReaderId))
            {
                throw new RfidConflictException("Đầu đọc đang bận gán thẻ.");
            }

            var updated = sessions.SetScanning(sessionId, lease.UserId, secret, scanning, UtcNow());
            EnsureSession(updated);
            return Task.FromResult(Status(updated.Lease!, reader));
        }, cancellationToken);

    public async Task CloseAsync(Guid sessionId, string? secret, CancellationToken cancellationToken)
    {
        var userId = RequireStaff();
        var now = UtcNow();
        var authenticated = sessions.Authenticate(sessionId, userId, secret, now);
        if (authenticated.Failure is StaffSessionFailure.NotFound or StaffSessionFailure.Expired)
        {
            sessions.Release(sessionId);
            throw Unauthorized(authenticated.Failure);
        }

        if (authenticated.Failure is StaffSessionFailure.SecretMismatch or StaffSessionFailure.WrongOwner)
        {
            throw Unauthorized(authenticated.Failure);
        }

        var lease = authenticated.Lease!;
        bool stillAllowed;
        try
        {
            stillAllowed = await StillAllowedAsync(lease, cancellationToken);
        }
        catch
        {
            sessions.Close(sessionId, userId, secret, UtcNow());
            throw;
        }

        var current = sessions.Authenticate(sessionId, userId, secret, UtcNow());
        if (!current.Succeeded)
        {
            throw Unauthorized(current.Failure);
        }

        sessions.Close(sessionId, userId, secret, UtcNow());
        if (!stillAllowed)
        {
            throw new StaffRfidForbiddenException("Phân công checkpoint không còn hiệu lực.");
        }
    }

    public Task<IngestTimingReadResult> SubmitTimingAsync(
        Guid sessionId,
        string? secret,
        TimingReadRequest body,
        CancellationToken cancellationToken)
        => WithSessionAsync(sessionId, secret, releaseOnDeny: true, async (lease, grant, reader, cancellation) =>
        {
            if (!string.Equals(body.ReaderId?.Trim(), reader.ReaderId, StringComparison.OrdinalIgnoreCase))
            {
                throw new StaffRfidForbiddenException("Lượt đọc không thuộc đầu đọc của phiên.");
            }

            if (board.ModeOf(reader.ReaderId) == RfidReaderModes.Assign)
            {
                throw new RfidConflictException("Đầu đọc đang bận gán thẻ.");
            }

            var existing = await scans.GetByIdAsync(body.ReadId, cancellation);
            if (existing is not null && existing.CheckpointId != lease.CheckpointId)
            {
                throw new StaffRfidForbiddenException("Lượt đọc đã thuộc checkpoint khác.");
            }

            var resolved = await timing.ResolveAsync(reader.ReaderId, body.TagScheme!, body.TagId!, cancellation);
            if (resolved.EventId != grant.EventId || resolved.CheckpointId != grant.CheckpointId)
            {
                throw new StaffRfidForbiddenException("Thẻ không thuộc trạm của phiên.");
            }

            return await ingest.IngestAsync(body with { ReaderId = reader.ReaderId }, cancellation);
        }, cancellationToken);

    public Task<IReadOnlyList<StaffTimelineItem>> TimelineAsync(
        Guid sessionId,
        string? secret,
        long? afterSequence,
        CancellationToken cancellationToken)
        => WithSessionAsync(sessionId, secret, releaseOnDeny: true, async (lease, _, _, cancellation) =>
        {
            var rows = await logs.ListForCheckpointAsync(
                lease.EventId,
                lease.CheckpointId,
                afterSequence,
                50,
                cancellation);
            IReadOnlyList<StaffTimelineItem> items = rows.Select(row => new StaffTimelineItem(
                row.Id,
                row.Sequence,
                row.OccurredAtUtc,
                row.BibNumber,
                row.CheckpointId,
                row.SourceType,
                row.SourceType == RaceEventLogSource.Simulation)).ToArray();
            return items;
        }, cancellationToken);

    private async Task<T> WithSessionAsync<T>(
        Guid sessionId,
        string? secret,
        bool releaseOnDeny,
        Func<StaffSessionLease, ActiveRaceStaffCheckpoint, RfidReader, CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var userId = RequireStaff();
        var authenticated = sessions.Authenticate(sessionId, userId, secret, UtcNow());
        EnsureSession(authenticated);
        var lease = authenticated.Lease!;
        var grants = await StaffCheckpointGateway.LoadAsync(assignments, userId, cancellationToken);
        var again = sessions.Authenticate(sessionId, userId, secret, UtcNow());
        if (!again.Succeeded)
        {
            throw Unauthorized(again.Failure);
        }

        var grant = grants.SingleOrDefault(item => StaffReaderScope.SameSession(item, lease));
        var reader = grant is null
            ? null
            : await readers.FindByReaderIdAsync(lease.ReaderId, cancellationToken);
        if (grant is null || reader is null || StaffReaderScope.PairedAt(grant, [reader]).Count != 1)
        {
            if (releaseOnDeny)
            {
                sessions.Release(sessionId);
            }

            throw new StaffRfidForbiddenException(
                reader?.Status == RfidReaderStatus.Revoked
                    ? "Đầu đọc đã bị thu hồi."
                    : "Phân công checkpoint không còn hiệu lực.");
        }

        var ready = sessions.Authenticate(sessionId, userId, secret, UtcNow());
        if (!ready.Succeeded)
        {
            throw Unauthorized(ready.Failure);
        }

        return await action(lease, grant, reader, cancellationToken);
    }

    private async Task<bool> StillAllowedAsync(StaffSessionLease lease, CancellationToken cancellationToken)
    {
        var grants = await StaffCheckpointGateway.LoadAsync(assignments, lease.UserId, cancellationToken);
        var grant = grants.SingleOrDefault(item => StaffReaderScope.SameSession(item, lease));
        if (grant is null)
        {
            return false;
        }

        var reader = await readers.FindByReaderIdAsync(lease.ReaderId, cancellationToken);
        return reader is not null && StaffReaderScope.PairedAt(grant, [reader]).Count == 1;
    }

    private Guid RequireStaff()
    {
        if (currentUser.UserId is not Guid userId || userId == Guid.Empty)
        {
            throw new StaffSessionUnauthorizedException("Cần đăng nhập.");
        }

        if (!currentUser.IsInRole("Race-staff"))
        {
            throw new StaffRfidForbiddenException("Chỉ Race-staff đang làm việc mới dùng được đầu đọc này.");
        }

        return userId;
    }

    private async Task<ActiveRaceStaffCheckpoint> RequireGrantAsync(Guid eventId, CancellationToken cancellationToken)
    {
        var userId = RequireStaff();
        var grants = await StaffCheckpointGateway.LoadAsync(assignments, userId, cancellationToken);
        return StaffReaderScope.RequireSingle(grants, eventId);
    }

    private StaffSessionStatusView Status(StaffSessionLease lease, RfidReader reader)
        => new(
            lease.SessionId,
            lease.State == StaffSessionState.Scanning ? "scanning" : "idle",
            board.ModeOf(reader.ReaderId),
            lease.ExpiresAtUtc,
            UtcNow(),
            reader.Status == RfidReaderStatus.Paired);

    private async Task<(string? EventName, string? CheckpointName)> NamesAsync(
        ActiveRaceStaffCheckpoint grant,
        CancellationToken cancellationToken)
    {
        try
        {
            var race = await events.GetAsync(grant.EventId, cancellationToken);
            var checkpoint = await checkpointNames.GetAsync(grant.CheckpointId, cancellationToken);
            return (race?.Name, checkpoint?.CheckpointName);
        }
        catch (Exception ex) when (StaffCheckpointGateway.IsInfrastructure(ex))
        {
            throw new StaffCheckpointUnavailableException("Không kiểm được phân công checkpoint. Hãy thử lại.", ex);
        }
    }

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.Kind == DateTimeKind.Utc ? now : DateTime.SpecifyKind(now, DateTimeKind.Utc);
    }

    private static void EnsureSession(StaffSessionResult result)
    {
        if (result.Succeeded)
        {
            return;
        }

        throw Unauthorized(result.Failure);
    }

    private static StaffSessionUnauthorizedException Unauthorized(StaffSessionFailure failure)
        => new(failure switch
        {
            StaffSessionFailure.SecretMismatch => "Phiên Staff không hợp lệ.",
            StaffSessionFailure.WrongOwner => "Phiên Staff không thuộc tài khoản này.",
            StaffSessionFailure.Expired => "Phiên Staff đã hết hạn.",
            StaffSessionFailure.JwtExpired => "JWT đã hết hạn.",
            _ => "Phiên Staff không còn trên máy chủ."
        });

    private static StaffAssignmentView ToAssignment(
        ActiveRaceStaffCheckpoint grant,
        (string? EventName, string? CheckpointName) names)
        => new(
            grant.MemberId,
            grant.EventId,
            grant.DistanceId,
            grant.CheckpointId,
            grant.ExternalId,
            grant.StationId,
            names.EventName,
            names.CheckpointName);

    private static StaffReaderView ToReader(
        RfidReader reader,
        ActiveRaceStaffCheckpoint grant,
        (string? EventName, string? CheckpointName) names)
        => new(
            reader.ReaderId,
            reader.EventId,
            reader.DistanceId,
            reader.CheckpointId,
            grant.StationId,
            names.EventName,
            names.CheckpointName);

}
