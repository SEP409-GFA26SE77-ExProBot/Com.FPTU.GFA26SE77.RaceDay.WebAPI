using System.Text.Json;

namespace RaceDay.RfidGateway.Staff;

public sealed record StaffObservedTag(string Epc, DateTime ObservedAtUtc);

public sealed record StaffSessionConfig(
    string Host,
    int Port,
    int PollIntervalMs,
    int RepeatSuppressSeconds,
    StaffQueueScope Scope);

public sealed class StaffWorkstation
{
    public int Generation { get; set; }
    public string AccessToken { get; set; } = "";
    public Guid UserId { get; set; }
    public DateTime JwtExpiresAtUtc { get; set; }
    public StaffProfile? Profile { get; set; }
    public StaffQueueScope? BoundScope { get; set; }
    public bool SessionOpen { get; set; }
    public Guid SessionId { get; set; }
    public string SessionSecret { get; set; } = "";
    public bool Scanning { get; set; }
    public bool Blocked { get; set; }
    public bool PausedForAssign { get; set; }
    public bool IdleSessionHeld { get; set; }
    public string Message { get; set; } = "";
    public string StorageWarning { get; set; } = "";
    public DateTime CollectUntilUtc { get; set; }
    public DateTime LastStatusUtc { get; set; }
    public DateTime LastInventoryUtc { get; set; }
    public DateTime NextRenewUtc { get; set; }
    public int RenewFailures { get; set; }
    public bool LoggedIn => !string.IsNullOrWhiteSpace(AccessToken) && UserId != Guid.Empty;
}

/// <summary>
/// Capture does not wait on HTTP. Server time is an anchor plus elapsed time, not the Windows clock.
/// One opened session keeps the endpoint and scope captured when the server grant matched.
/// </summary>
public sealed class StaffWorkstationController
{
    public static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan RenewWithin = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    private readonly StaffApiClient _api;
    private readonly StaffTimingQueue _queue;
    private readonly TimeProvider _clock;
    private readonly Func<string, int, CancellationToken, Task<IReadOnlyList<StaffObservedTag>>> _inventory;
    private readonly Dictionary<string, DateTime> _seen = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _inventoryGate = new(1, 1);
    private CancellationTokenSource _inventoryLifetime = new();
    private long? _anchorTimestamp;
    private DateTime _anchorServerUtc;
    private int _scanEpoch;
    private int _stopEpoch;
    private int _interaction;
    private int _opening;
    private int _closing;

    public StaffWorkstationController(
        StaffApiClient api,
        StaffTimingQueue queue,
        TimeProvider clock,
        Func<string, int, CancellationToken, Task<IReadOnlyList<StaffObservedTag>>>? inventory = null)
    {
        _api = api;
        _queue = queue;
        _clock = clock;
        _inventory = inventory ?? ((_, _, _) => Task.FromResult<IReadOnlyList<StaffObservedTag>>([]));
    }

    public StaffWorkstation State { get; } = new();
    public StaffSessionConfig? ActiveConfig { get; private set; }
    public int InventoryCalls { get; private set; }
    public bool HasRamOnlyLaps => CloseWarning() is not null;

    public string? CloseWarning()
    {
        var unsavedLaps = _queue.UnpersistedCount > 0;
        var unsavedBlocks = _queue.HoldCount > 0;
        if (unsavedLaps && unsavedBlocks)
        {
            return StaffStorageWarning.CloseBoth;
        }

        if (unsavedLaps)
        {
            return StaffStorageWarning.Close;
        }

        return unsavedBlocks ? StaffStorageWarning.UnsavedBlock : null;
    }
    public bool ConfigurationLocked =>
        State.SessionOpen
        || State.IdleSessionHeld
        || State.Scanning
        || Volatile.Read(ref _opening) != 0
        || Volatile.Read(ref _closing) != 0;

    public int BeginLogin() => Interlocked.Increment(ref _interaction);

    public bool IsLogin(int attempt) => attempt == Volatile.Read(ref _interaction);

    public bool TryApplyLogin(int attempt, string token, Guid userId, DateTime expiry)
    {
        if (!IsLogin(attempt) || string.IsNullOrWhiteSpace(token) || userId == Guid.Empty)
        {
            return false;
        }

        if (State.UserId != Guid.Empty && State.UserId != userId)
        {
            _seen.Clear();
        }

        State.AccessToken = token;
        State.UserId = userId;
        State.JwtExpiresAtUtc = expiry;
        return true;
    }

    public void ClearSeen() => _seen.Clear();

    public void DropProfile() => State.Profile = null;

    public async Task<StaffCall<StaffReaderItem>> DownloadAsync(Guid eventId, string readerId, CancellationToken cancellationToken)
    {
        if (!State.LoggedIn)
        {
            return Failed<StaffReaderItem>(StaffCallKind.Unauthorized, "Hãy đăng nhập trước khi tải cấu hình.");
        }

        if (ConfigurationLocked)
        {
            return Failed<StaffReaderItem>(StaffCallKind.BadRequest, "Đang giữ phiên. Không tải đè cấu hình.");
        }

        var generation = State.Generation;
        var userId = State.UserId;
        var result = await _api.GetReaderAsync(State.AccessToken, readerId, cancellationToken);
        if (generation != State.Generation || userId != State.UserId)
        {
            return Cancelled<StaffReaderItem>();
        }

        if (!result.Succeeded || result.Value is null)
        {
            return result;
        }

        if (result.Value.EventId != eventId || !string.Equals(result.Value.ReaderId, readerId, StringComparison.OrdinalIgnoreCase))
        {
            return Failed<StaffReaderItem>(StaffCallKind.Forbidden, "Đầu đọc không thuộc giải đang chọn. Hãy tải lại.");
        }

        return result;
    }

    public Task<StaffCall<StaffSessionItem>> OpenAsync(CancellationToken cancellationToken)
        => OpenAsync(null, cancellationToken);

    public async Task<StaffCall<StaffSessionItem>> OpenAsync(StaffAssignmentItem? selected, CancellationToken cancellationToken)
    {
        var profile = State.Profile;
        if (!State.LoggedIn)
        {
            return Failed<StaffSessionItem>(StaffCallKind.Unauthorized, "Hãy đăng nhập trước khi chạy Gateway.");
        }

        if (profile is null || !profile.EndpointReady)
        {
            return Failed<StaffSessionItem>(StaffCallKind.BadRequest, "Cần IP và cổng hợp lệ trước khi chạy Gateway.");
        }

        if (selected is not null && !SameSelection(selected, profile))
        {
            return Failed<StaffSessionItem>(StaffCallKind.BadRequest, "Phân công đang chọn không khớp cấu hình. Hãy tải lại.");
        }

        if (State.Blocked)
        {
            return Failed<StaffSessionItem>(StaffCallKind.Forbidden, State.Message);
        }

        if (ConfigurationLocked || Interlocked.CompareExchange(ref _opening, 1, 0) != 0)
        {
            return Failed<StaffSessionItem>(StaffCallKind.BadRequest, "Đang giữ phiên. Không mở Gateway lần nữa.");
        }

        try
        {
            var generation = State.Generation;
            var userId = State.UserId;
            var token = State.AccessToken;
            var remote = await _api.GetReaderAsync(token, profile.ReaderId, cancellationToken);
            if (!SameCaller(generation, userId))
            {
                return Cancelled<StaffSessionItem>();
            }

            if (!remote.Succeeded || remote.Value is null)
            {
                return DenyOpen(profile, remote.Kind, remote.Message);
            }

            if (!SamePlace(remote.Value, profile))
            {
                return Failed<StaffSessionItem>(StaffCallKind.Forbidden, "Cấu hình lệch máy chủ. Hãy tải lại.");
            }

            var started = _clock.GetTimestamp();
            var opened = await _api.OpenAsync(token, profile.EventId, profile.ReaderId, cancellationToken);
            if (!SameCaller(generation, userId))
            {
                if (opened.Succeeded && opened.Value is not null && !string.IsNullOrWhiteSpace(opened.Value.Secret))
                {
                    await ReleaseQuietly(token, opened.Value.SessionId, opened.Value.Secret);
                }

                return Cancelled<StaffSessionItem>();
            }

            if (!opened.Succeeded || opened.Value is null || string.IsNullOrWhiteSpace(opened.Value.Secret))
            {
                return DenyOpen(profile, opened.Kind, opened.Message);
            }

            if (!SameGrant(opened.Value, profile) || (selected is not null && !SameSelection(selected, profile)))
            {
                await ReleaseQuietly(token, opened.Value.SessionId, opened.Value.Secret);
                State.BoundScope = null;
                ActiveConfig = null;
                State.SessionOpen = false;
                return Failed<StaffSessionItem>(StaffCallKind.Forbidden, "Phiên được cấp không khớp cấu hình đã xác minh. Hãy tải lại.");
            }

            var scope = new StaffQueueScope(
                _api.BaseUrl,
                userId,
                opened.Value.EventId,
                opened.Value.DistanceId,
                opened.Value.CheckpointId,
                opened.Value.ReaderId ?? profile.ReaderId);
            RememberClock(opened.Value.ServerNowUtc, opened.Value.ExpiresAtUtc, _clock.GetElapsedTime(started));
            try
            {
                _queue.RememberGrant(scope);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                var released = await ReleaseQuietly(token, opened.Value.SessionId, opened.Value.Secret);
                ActiveConfig = null;
                State.SessionOpen = false;
                State.SessionId = Guid.Empty;
                State.SessionSecret = "";
                State.IdleSessionHeld = false;
                State.BoundScope = null;
                RefreshStorageWarning();
                var message = released
                    ? "Chưa lưu được dấu phiên. Phiên vừa cấp đã được nhả. Không đọc thẻ."
                    : "Chưa lưu được dấu phiên và chưa nhả được phiên trên máy chủ. Không đọc thẻ.";
                State.Message = message;
                return Failed<StaffSessionItem>(StaffCallKind.Offline, message);
            }

            ActiveConfig = new StaffSessionConfig(
                profile.Host,
                profile.Port,
                profile.PollIntervalMs,
                profile.RepeatSuppressSeconds,
                scope);
            State.SessionOpen = true;
            State.SessionId = opened.Value.SessionId;
            State.SessionSecret = opened.Value.Secret;
            State.Scanning = false;
            State.IdleSessionHeld = true;
            State.PausedForAssign = false;
            State.BoundScope = scope;
            State.Message = "Gateway đang giữ phiên idle.";
            return opened;
        }
        finally
        {
            Interlocked.Exchange(ref _opening, 0);
        }
    }

    public async Task<StaffCall<StaffSessionItem>> ArmAsync(CancellationToken cancellationToken)
    {
        if (Volatile.Read(ref _closing) != 0)
        {
            return Failed<StaffSessionItem>(StaffCallKind.BadRequest, "Đang đóng phiên. Không bật quét.");
        }

        if (!State.SessionOpen)
        {
            return Failed<StaffSessionItem>(StaffCallKind.Unauthorized, "Chưa có phiên.");
        }

        var epoch = Interlocked.Increment(ref _scanEpoch);
        var generation = State.Generation;
        var sessionId = State.SessionId;
        var secret = State.SessionSecret;
        var access = State.AccessToken;
        var armed = await _api.SetScanAsync(access, sessionId, secret, true, cancellationToken);
        if (epoch != Volatile.Read(ref _scanEpoch) || generation != State.Generation)
        {
            if (armed.Succeeded
                && generation == State.Generation
                && !State.Scanning
                && Volatile.Read(ref _scanEpoch) == Volatile.Read(ref _stopEpoch)
                && Volatile.Read(ref _stopEpoch) > epoch)
            {
                await _api.SetScanAsync(access, sessionId, secret, false, CancellationToken.None);
            }

            return Cancelled<StaffSessionItem>();
        }

        if (!armed.Succeeded)
        {
            ApplyFailure(armed.Kind, armed.Message, stationWide: true);
            State.Scanning = false;
            return armed;
        }

        State.Scanning = true;
        State.PausedForAssign = false;
        State.IdleSessionHeld = false;
        State.Message = "Đang quét checkpoint.";
        return armed;
    }

    public async Task<StaffCall<StaffSessionItem>> StopScanAsync(CancellationToken cancellationToken)
    {
        var epoch = Interlocked.Increment(ref _scanEpoch);
        Volatile.Write(ref _stopEpoch, epoch);
        CancelInventory();
        State.Scanning = false;
        State.IdleSessionHeld = State.SessionOpen;
        var generation = State.Generation;
        var sessionId = State.SessionId;
        var secret = State.SessionSecret;
        var access = State.AccessToken;
        if (!State.SessionOpen)
        {
            State.Message = "Đã dừng thu tại máy.";
            return Failed<StaffSessionItem>(StaffCallKind.Offline, State.Message);
        }

        var stopped = await _api.SetScanAsync(access, sessionId, secret, false, cancellationToken);
        if (generation != State.Generation)
        {
            return Cancelled<StaffSessionItem>();
        }

        State.Message = stopped.Kind == StaffCallKind.Offline
            ? "Đã dừng thu tại máy. Chưa báo được máy chủ."
            : stopped.Succeeded
                ? "Đã dừng quét. Phiên idle vẫn được giữ."
                : stopped.Message;
        if (stopped.Kind is StaffCallKind.Forbidden or StaffCallKind.Unauthorized)
        {
            ApplyFailure(stopped.Kind, stopped.Message, stationWide: true);
        }

        return stopped;
    }

    public Task<StaffCall<JsonElement>> CloseAsync(CancellationToken cancellationToken)
        => DisconnectAsync(cancellationToken, keepLogin: true);

    public async Task<StaffCall<JsonElement>> CloseAsync(TimeSpan timeout)
    {
        using var source = new CancellationTokenSource(timeout);
        return await DisconnectAsync(source.Token, keepLogin: true);
    }

    public async Task ReconcileAsync(IReadOnlyList<StaffAssignmentItem> assignments, CancellationToken cancellationToken)
    {
        if (!State.LoggedIn || assignments is null)
        {
            return;
        }

        var generation = State.Generation;
        var userId = State.UserId;
        var markers = _queue.ListConfirmedMarkers(_api.BaseUrl, userId);
        var verified = new Dictionary<Guid, IReadOnlyList<StaffReaderItem>>();
        var removed = new HashSet<Guid>();
        var unverified = new HashSet<Guid>();
        foreach (var eventId in markers.Select(item => item.EventId).Distinct())
        {
            var readers = await _api.ListReadersAsync(State.AccessToken, eventId, cancellationToken);
            if (!SameCaller(generation, userId))
            {
                return;
            }

            if (readers.Succeeded && readers.Value is not null)
            {
                verified[eventId] = readers.Value;
            }
            else if (readers.Kind == StaffCallKind.Forbidden
                     && string.Equals(readers.Code, StaffApiClient.StaffForbiddenCode, StringComparison.Ordinal))
            {
                removed.Add(eventId);
            }
            else
            {
                unverified.Add(eventId);
            }
        }

        foreach (var marker in markers)
        {
            if (unverified.Contains(marker.EventId))
            {
                continue;
            }

            if (removed.Contains(marker.EventId))
            {
                if (!assignments.Any(item => item.EventId == marker.EventId))
                {
                    HoldQueue(marker);
                }

                continue;
            }

            var readers = verified[marker.EventId];
            var assigned = assignments.Any(item =>
                item.EventId == marker.EventId
                && item.DistanceId == marker.DistanceId
                && item.CheckpointId == marker.CheckpointId);
            var readerRemains = readers.Any(item =>
                item.EventId == marker.EventId
                && item.DistanceId == marker.DistanceId
                && item.CheckpointId == marker.CheckpointId
                && string.Equals(item.ReaderId, marker.ReaderId, StringComparison.OrdinalIgnoreCase));
            if (!assigned || !readerRemains)
            {
                HoldQueue(marker);
            }
        }
    }

    public async Task DisconnectAsync(TimeSpan timeout)
    {
        using var source = new CancellationTokenSource(timeout);
        await DisconnectAsync(source.Token, keepLogin: false);
    }

    public async Task CaptureOnceAsync(CancellationToken cancellationToken)
    {
        PersistLocal();
        if (!await _inventoryGate.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            var config = ActiveConfig;
            if (config is null || !State.Scanning || State.PausedForAssign || State.Blocked)
            {
                return;
            }

            if (!CollectionOpen())
            {
                State.Scanning = false;
                State.IdleSessionHeld = State.SessionOpen;
                State.Message = "Hết hạn phiên. Đã dừng thu mới và giữ hàng đợi.";
                return;
            }

            var poll = TimeSpan.FromMilliseconds(Math.Max(config.PollIntervalMs, 1));
            if (State.LastInventoryUtc != default && ServerNow() - State.LastInventoryUtc < poll)
            {
                return;
            }

            var generation = State.Generation;
            var userId = State.UserId;
            var epoch = Volatile.Read(ref _scanEpoch);
            State.LastInventoryUtc = ServerNow();
            InventoryCalls++;
            IReadOnlyList<StaffObservedTag> tags;
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _inventoryLifetime.Token);
                tags = await _inventory(config.Host, config.Port, linked.Token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or System.Net.Sockets.SocketException or JsonException)
            {
                State.Message = "Không đọc được đầu đọc. Sẽ thử lại.";
                return;
            }

            if (epoch != Volatile.Read(ref _scanEpoch)
                || generation != State.Generation
                || userId != State.UserId
                || !State.Scanning
                || !CollectionOpen()
                || ActiveConfig != config)
            {
                return;
            }

            foreach (var tag in tags)
            {
                if (string.IsNullOrWhiteSpace(tag.Epc))
                {
                    continue;
                }

                var observed = tag.ObservedAtUtc.Kind == DateTimeKind.Utc
                    ? tag.ObservedAtUtc
                    : DateTime.SpecifyKind(tag.ObservedAtUtc, DateTimeKind.Utc);
                var key = SeenKey(config.Scope, tag.Epc);
                if (_seen.TryGetValue(key, out var previous)
                    && observed - previous < TimeSpan.FromSeconds(Math.Max(config.RepeatSuppressSeconds, 0)))
                {
                    continue;
                }

                var saved = _queue.TryAppend(config.Scope, tag.Epc, observed);
                if (saved.Problem is not null)
                {
                    RefreshStorageWarning();
                    State.Message = saved.Problem;
                    continue;
                }

                if (saved.Lap is not null)
                {
                    _seen[key] = saved.Lap.ObservedAtUtc;
                }
            }
        }
        finally
        {
            _inventoryGate.Release();
        }
    }

    public async Task MaintainOnceAsync(CancellationToken cancellationToken)
    {
        PersistLocal();
        var scope = State.BoundScope;
        if (scope is null || !State.SessionOpen)
        {
            return;
        }

        var generation = State.Generation;
        var userId = State.UserId;
        if (State.LastStatusUtc == default || ServerNow() - State.LastStatusUtc >= StatusInterval)
        {
            var status = await _api.StatusAsync(State.AccessToken, State.SessionId, State.SessionSecret, cancellationToken);
            if (!SameCaller(generation, userId))
            {
                return;
            }

            State.LastStatusUtc = ServerNow();
            if (!status.Succeeded)
            {
                ApplyFailure(status.Kind, status.Message, stationWide: true);
                return;
            }

            if (string.Equals(status.Value?.BoardMode, "assign", StringComparison.OrdinalIgnoreCase))
            {
                State.Scanning = false;
                State.PausedForAssign = true;
                State.Message = "Đầu đọc đang bận gán thẻ. Không thu tiếp.";
            }
            else
            {
                State.PausedForAssign = false;
            }
        }

        if (ShouldRenew())
        {
            var started = _clock.GetTimestamp();
            var renewed = await _api.RenewAsync(State.AccessToken, State.SessionId, State.SessionSecret, cancellationToken);
            if (!SameCaller(generation, userId))
            {
                return;
            }

            if (renewed.Succeeded && renewed.Value is not null)
            {
                RememberClock(renewed.Value.ServerNowUtc, renewed.Value.ExpiresAtUtc, _clock.GetElapsedTime(started));
                State.RenewFailures = 0;
                State.NextRenewUtc = default;
            }
            else if (renewed.Kind is StaffCallKind.Forbidden or StaffCallKind.Unauthorized)
            {
                ApplyFailure(renewed.Kind, renewed.Message, stationWide: true);
                return;
            }
            else
            {
                State.RenewFailures++;
                var delay = TimeSpan.FromSeconds(Math.Min(30, 5 * State.RenewFailures));
                State.NextRenewUtc = ServerNow() + delay;
                State.Message = renewed.Message;
            }
        }

        if (State.SessionOpen && !State.Blocked && !State.PausedForAssign)
        {
            await FlushAsync(cancellationToken);
        }
    }

    public async Task TickAsync(CancellationToken cancellationToken)
    {
        await CaptureOnceAsync(cancellationToken);
        await MaintainOnceAsync(cancellationToken);
    }

    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        var scope = State.BoundScope;
        if (scope is null || !State.SessionOpen || State.Blocked || State.UserId != scope.UserId)
        {
            return;
        }

        var generation = State.Generation;
        var userId = State.UserId;
        var sessionId = State.SessionId;
        var secret = State.SessionSecret;
        var access = State.AccessToken;
        var attempted = new HashSet<Guid>();
        if (_queue.HasUnreadableHolds(scope))
        {
            RefreshStorageWarning();
        }

        foreach (var lap in Due(scope))
        {
            if (!attempted.Add(lap.ReadId))
            {
                continue;
            }

            if (!SameCaller(generation, userId) || State.SessionId != sessionId || State.Blocked)
            {
                return;
            }

            if (!_queue.NoteAttempt(scope, lap.ReadId, ServerNow()))
            {
                RefreshStorageWarning();
            }

            if (_queue.IsSendSuppressed(scope, lap.ReadId))
            {
                RefreshStorageWarning();
                continue;
            }

            var sent = await _api.SubmitTimingAsync(
                access,
                sessionId,
                secret,
                lap.ReadId,
                lap.ReaderId,
                lap.TagId,
                lap.ObservedAtUtc,
                cancellationToken);
            if (!SameCaller(generation, userId) || State.SessionId != sessionId)
            {
                return;
            }

            if (sent.Succeeded)
            {
                if (sent.Value is JsonElement body && MatchesAcceptance(body, lap, scope))
                {
                    if (!_queue.Mark(scope, lap.ReadId, StaffLapStatus.Sent))
                    {
                        RefreshStorageWarning();
                        State.Message = "Đã gửi nhưng chưa ghi được trạng thái. Sẽ thử ghi lại, không tạo lượt mới.";
                    }
                }

                continue;
            }

            if (sent.Kind == StaffCallKind.UnassignedTag)
            {
                if (!_queue.Mark(scope, lap.ReadId, StaffLapStatus.WaitingForMap))
                {
                    RefreshStorageWarning();
                }

                continue;
            }

            if (sent.Kind == StaffCallKind.BadRequest)
            {
                if (!_queue.Mark(scope, lap.ReadId, StaffLapStatus.Rejected))
                {
                    RefreshStorageWarning();
                }

                continue;
            }

            if (sent.Kind == StaffCallKind.Forbidden)
            {
                if (IsSingleLapDenial(sent.Message))
                {
                    if (!_queue.Mark(scope, lap.ReadId, StaffLapStatus.Rejected))
                    {
                        RefreshStorageWarning();
                    }

                    continue;
                }

                HoldQueue(scope);
                ApplyFailure(sent.Kind, sent.Message, stationWide: true);
                return;
            }

            if (sent.Kind == StaffCallKind.Unauthorized)
            {
                ApplyFailure(sent.Kind, sent.Message, stationWide: false);
                return;
            }

            if (sent.Kind == StaffCallKind.Busy)
            {
                State.Scanning = false;
                State.PausedForAssign = true;
                State.Message = sent.Message;
                return;
            }

            if (sent.Kind is StaffCallKind.Offline or StaffCallKind.Retryable or StaffCallKind.Unavailable)
            {
                State.Message = sent.Message;
                return;
            }
        }
    }

    public void ObserveRemote(StaffCallKind kind, string message, bool stationWide)
    {
        if (kind == StaffCallKind.Ok)
        {
            return;
        }

        ApplyFailure(kind, message, stationWide);
    }

    public void StopLocal()
    {
        var epoch = Interlocked.Increment(ref _scanEpoch);
        Volatile.Write(ref _stopEpoch, epoch);
        CancelInventory();
        State.Scanning = false;
        State.Generation++;
    }

    private async Task<StaffCall<JsonElement>> DisconnectAsync(CancellationToken cancellationToken, bool keepLogin)
    {
        Interlocked.Exchange(ref _closing, 1);
        try
        {
            var token = State.AccessToken;
            var sessionId = State.SessionId;
            var secret = State.SessionSecret;
            var open = State.SessionOpen;
            var scope = State.BoundScope;
            var profile = State.Profile;
            StopLocal();
            StaffCall<JsonElement> closed = Failed<JsonElement>(StaffCallKind.Ok, "Gateway đã dừng.");
            if (open && sessionId != Guid.Empty && !string.IsNullOrWhiteSpace(secret))
            {
                try
                {
                    closed = await _api.CloseAsync(token, sessionId, secret, cancellationToken);
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or JsonException)
                {
                    closed = Failed<JsonElement>(StaffCallKind.Offline, "Đã dừng tại máy. Chưa nhả được phiên.");
                }
            }

            if (closed.Kind == StaffCallKind.Forbidden)
            {
                if (scope is not null)
                {
                    HoldQueue(scope);
                }
                else if (profile is not null)
                {
                    RetireGrantedQueue(profile);
                }
            }

            if (State.SessionId != sessionId && State.SessionId != Guid.Empty)
            {
                State.Message = closed.Message;
                return closed;
            }

            State.SessionOpen = false;
            State.SessionSecret = "";
            State.SessionId = Guid.Empty;
            State.IdleSessionHeld = false;
            State.PausedForAssign = false;
            State.BoundScope = null;
            ActiveConfig = null;
            State.Scanning = false;
            if (!keepLogin)
            {
                State.AccessToken = "";
                State.UserId = Guid.Empty;
                State.Blocked = false;
                State.Profile = null;
                State.JwtExpiresAtUtc = default;
                _seen.Clear();
            }
            else if (closed.Kind == StaffCallKind.Forbidden)
            {
                State.Blocked = true;
            }

            State.Message = closed.Message;
            return closed;
        }
        finally
        {
            Interlocked.Exchange(ref _closing, 0);
        }
    }

    private IEnumerable<StaffTimingLap> Due(StaffQueueScope scope)
    {
        var now = ServerNow();
        foreach (var status in new[] { StaffLapStatus.Pending, StaffLapStatus.WaitingForMap })
        {
            foreach (var lap in _queue.List(scope, status))
            {
                if (_queue.IsSendSuppressed(scope, lap.ReadId))
                {
                    continue;
                }

                if (lap.LastAttemptUtc != default && now - lap.LastAttemptUtc < RetryAfter)
                {
                    continue;
                }

                yield return lap;
            }
        }
    }

    public void PersistLocalFiles() => PersistLocal();

    private void PersistLocal()
    {
        _queue.PersistRecoverable();
        RefreshStorageWarning();
    }

    private void HoldQueue(StaffQueueScope scope)
    {
        _queue.BlockPending(scope);
        _queue.PersistRecoverable();
        RefreshStorageWarning();
    }

    private void RetireGrantedQueue(StaffProfile profile)
    {
        if (State.UserId == Guid.Empty)
        {
            return;
        }

        var scope = new StaffQueueScope(
            _api.BaseUrl,
            State.UserId,
            profile.EventId,
            profile.DistanceId,
            profile.CheckpointId,
            profile.ReaderId);
        if (!_queue.HasConfirmedMarker(scope))
        {
            return;
        }

        HoldQueue(scope);
    }

    private StaffCall<StaffSessionItem> DenyOpen(StaffProfile profile, StaffCallKind kind, string message)
    {
        if (kind == StaffCallKind.Forbidden)
        {
            RetireGrantedQueue(profile);
            State.Blocked = true;
            State.Scanning = false;
            State.SessionOpen = false;
            State.IdleSessionHeld = false;
            State.BoundScope = null;
            ActiveConfig = null;
        }
        else
        {
            ApplyFailure(kind, message, stationWide: true);
        }

        State.Message = message;
        return Failed<StaffSessionItem>(kind, message);
    }

    private void RefreshStorageWarning()
    {
        State.StorageWarning = _queue.HasUnreadableHolds()
            ? StaffStorageWarning.UnreadableHolds
            : _queue.NeedsAttention
                ? StaffStorageWarning.RamOnly
                : "";
    }

    private bool ShouldRenew()
    {
        if (!State.SessionOpen || State.Blocked || State.JwtExpiresAtUtc <= ServerNow())
        {
            return false;
        }

        if (State.JwtExpiresAtUtc <= State.CollectUntilUtc)
        {
            return false;
        }

        if (State.NextRenewUtc != default && ServerNow() < State.NextRenewUtc)
        {
            return false;
        }

        return State.CollectUntilUtc - ServerNow() <= RenewWithin;
    }

    private bool CollectionOpen() => State.CollectUntilUtc != default && ServerNow() < State.CollectUntilUtc;

    private void RememberClock(DateTime serverNowUtc, DateTime expiresAtUtc, TimeSpan responseLatency)
    {
        _anchorTimestamp = _clock.GetTimestamp();
        _anchorServerUtc = DateTime.SpecifyKind(serverNowUtc, DateTimeKind.Utc);
        var expires = DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc) - responseLatency;
        if (State.JwtExpiresAtUtc != default && State.JwtExpiresAtUtc < expires)
        {
            expires = State.JwtExpiresAtUtc;
        }

        State.CollectUntilUtc = expires;
    }

    private DateTime ServerNow()
    {
        if (_anchorTimestamp is not long anchor)
        {
            return DateTime.SpecifyKind(_clock.GetUtcNow().UtcDateTime, DateTimeKind.Utc);
        }

        var elapsed = _clock.GetElapsedTime(anchor);
        var value = _anchorServerUtc + elapsed;
        return value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }

    private bool SameCaller(int generation, Guid userId)
        => generation == State.Generation && userId == State.UserId;

    private static bool SamePlace(StaffReaderItem remote, StaffProfile profile)
        => remote.EventId == profile.EventId
           && remote.DistanceId == profile.DistanceId
           && remote.CheckpointId == profile.CheckpointId
           && string.Equals(remote.ReaderId, profile.ReaderId, StringComparison.OrdinalIgnoreCase);

    private static bool SameScope(StaffQueueScope scope, StaffProfile profile)
        => scope.EventId == profile.EventId
           && scope.DistanceId == profile.DistanceId
           && scope.CheckpointId == profile.CheckpointId
           && string.Equals(scope.ReaderId, profile.ReaderId, StringComparison.OrdinalIgnoreCase);

    private static bool SameGrant(StaffSessionItem opened, StaffProfile profile)
        => opened.EventId == profile.EventId
           && opened.DistanceId == profile.DistanceId
           && opened.CheckpointId == profile.CheckpointId
           && string.Equals(opened.ReaderId, profile.ReaderId, StringComparison.OrdinalIgnoreCase);

    private static bool SameSelection(StaffAssignmentItem selected, StaffProfile profile)
        => selected.EventId == profile.EventId
           && selected.DistanceId == profile.DistanceId
           && selected.CheckpointId == profile.CheckpointId;

    private static string SeenKey(StaffQueueScope scope, string epc)
        => scope.UserId.ToString("D") + "|" + scope.ReaderId + "|" + scope.CheckpointId.ToString("D") + "|" + epc;

    private void ApplyFailure(StaffCallKind kind, string message, bool stationWide)
    {
        State.Message = message;
        if (kind == StaffCallKind.Forbidden && stationWide)
        {
            if (State.BoundScope is not null)
            {
                HoldQueue(State.BoundScope);
            }

            State.Blocked = true;
            State.Scanning = false;
            State.SessionOpen = false;
            State.IdleSessionHeld = false;
            var epoch = Interlocked.Increment(ref _scanEpoch);
            Volatile.Write(ref _stopEpoch, epoch);
            CancelInventory();
            return;
        }

        if (kind == StaffCallKind.Unauthorized && !State.Blocked)
        {
            State.Scanning = false;
            State.SessionOpen = false;
            State.SessionSecret = "";
            State.IdleSessionHeld = false;
            var epoch = Interlocked.Increment(ref _scanEpoch);
            Volatile.Write(ref _stopEpoch, epoch);
            CancelInventory();
            return;
        }

        if (kind == StaffCallKind.Busy)
        {
            State.Scanning = false;
            State.PausedForAssign = true;
        }
    }

    private void CancelInventory()
    {
        var previous = Interlocked.Exchange(ref _inventoryLifetime, new CancellationTokenSource());
        previous.Cancel();
    }

    private async Task<bool> ReleaseQuietly(string accessToken, Guid sessionId, string secret)
    {
        try
        {
            using var source = new CancellationTokenSource(CloseTimeout);
            var closed = await _api.CloseAsync(accessToken, sessionId, secret, source.Token);
            return closed.Kind is StaffCallKind.Ok or StaffCallKind.Forbidden or StaffCallKind.Unauthorized;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException or JsonException)
        {
            return false;
        }
    }

    private static bool IsSingleLapDenial(string? message)
        => message?.Contains("Lượt đọc", StringComparison.OrdinalIgnoreCase) == true
           || message?.Contains("Thẻ không thuộc trạm", StringComparison.OrdinalIgnoreCase) == true;

    private static bool MatchesAcceptance(JsonElement value, StaffTimingLap lap, StaffQueueScope scope)
    {
        if (value.ValueKind != JsonValueKind.Object
            || !TryText(value, "outcome", out var outcome)
            || outcome is not ("Accepted" or "Duplicate")
            || !TryGuid(value, "readId", out var readId)
            || readId != lap.ReadId
            || !TryGuid(value, "eventId", out var eventId)
            || eventId != scope.EventId
            || !TryGuid(value, "checkpointId", out var checkpointId)
            || checkpointId != scope.CheckpointId)
        {
            return false;
        }

        return true;
    }

    private static bool TryText(JsonElement value, string name, out string? text)
    {
        text = null;
        if (!value.TryGetProperty(name, out var property))
        {
            return false;
        }

        text = property.GetString();
        return !string.IsNullOrWhiteSpace(text);
    }

    private static bool TryGuid(JsonElement value, string name, out Guid id)
    {
        id = Guid.Empty;
        return value.TryGetProperty(name, out var property)
               && property.ValueKind == JsonValueKind.String
               && Guid.TryParse(property.GetString(), out id)
               && id != Guid.Empty;
    }

    private static StaffCall<T> Failed<T>(StaffCallKind kind, string message) => new(kind, default, message);

    private static StaffCall<T> Cancelled<T>() => Failed<T>(StaffCallKind.Cancelled, "Thao tác đã bị thay bằng lượt mới.");
}
