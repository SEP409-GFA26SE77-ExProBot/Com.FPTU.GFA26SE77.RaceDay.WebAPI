using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Ypd202;

public sealed record ReaderControlRunResult(
    int TimingSent,
    int TimingSuppressed,
    int AssignmentPolls,
    int HeldPolls,
    int CheckpointSkipped = 0);

/// <summary>
/// Vòng YPD-202 kéo lệnh, dùng chung cho WinForms và CLI.
/// Một chu kỳ gồm một lần kéo lệnh RaceDay và nhiều nhất một lệnh inventory, rồi nghỉ đúng một lần.
/// Lượt gán không gửi timing-reads và không có cửa sổ tổng. Lượt rỗng thì đọc tiếp.
/// EPC hợp lệ đầu tiên của phiên gán được giữ ngay, không chờ frame kết thúc, rồi dừng inventory.
/// Nhánh timing chỉ chạy khi <c>allowCheckpointTiming</c> cho phép. CLI không truyền cờ thì vẫn quét.
/// Công suất chỉ chạy trên adapter <see cref="IRfPowerSession"/>, khi bắt đầu quét và khi nối lại.
/// </summary>
public static class Ypd202ReaderControlLoop
{
    /// <summary>Khoảng nghỉ sau mỗi chu kỳ hoàn tất của đầu đọc thật.</summary>
    public static readonly TimeSpan PollCadence = TimeSpan.FromMilliseconds(500);

    /// <summary>Thời gian chờ trước khi nối lại sau lỗi đầu đọc. Không phụ thuộc <see cref="PollCadence"/>.</summary>
    public static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(2);

    public static async Task<ReaderControlRunResult> RunAsync(
        Func<CancellationToken, Task<IYpd202Session>> connect,
        IRfidCommandClient commands,
        ITimingReadSender timing,
        string readerId,
        TimeSpan suppressWindow,
        TimeSpan pollInterval,
        int? maxPolls,
        CancellationToken cancellationToken,
        Action<string>? log = null,
        Action<bool>? readerConnected = null,
        Func<bool>? allowCheckpointTiming = null,
        IControlClock? clock = null,
        Action<AssignmentReadReport>? assignmentReport = null,
        Action<CheckpointPowerReport>? powerReport = null,
        IOfflineTimingCapture? offlineTiming = null,
        TimeSpan? pollBudget = null,
        Func<LocalAssignmentOrder?>? localAssignment = null)
    {
        var sink = log ?? Console.WriteLine;
        var pace = clock ?? new StopwatchControlClock();
        var lastSent = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var sent = 0;
        var suppressed = 0;
        var assignments = 0;
        var heldPolls = 0;
        var skipped = 0;
        var polls = 0;
        IYpd202Session? session = null;
        object? poweredSession = null;
        AssignmentRead? read = null;
        Guid? activeRequestId = null;
        var previousCommand = "";
        var releaseSuppressOnScan = false;
        var timingBlocked = false;
        string? repeatKey = null;

        try
        {
            while (!cancellationToken.IsCancellationRequested && (maxPolls is null || polls < maxPolls))
            {
                var pause = await CycleAsync();
                if (maxPolls is null || polls < maxPolls)
                {
                    await pace.Delay(pause, cancellationToken);
                }
            }
        }
        finally
        {
            session?.Dispose();
            readerConnected?.Invoke(false);
        }

        return new ReaderControlRunResult(sent, suppressed, assignments, heldPolls, skipped);

        // Trả về khoảng nghỉ trước chu kỳ kế tiếp. Vòng ngoài là nơi duy nhất gọi Delay.
        bool TryLocal(out LocalAssignmentOrder order)
        {
            var current = localAssignment?.Invoke();
            if (current is null
                || current.RequestId == Guid.Empty
                || string.IsNullOrWhiteSpace(current.ReaderId)
                || !string.Equals(current.ReaderId.Trim(), readerId, StringComparison.OrdinalIgnoreCase))
            {
                order = new LocalAssignmentOrder(Guid.Empty, Guid.Empty, "");
                return false;
            }

            order = current;
            return true;
        }

        static RfidCommandPoll LocalPoll(LocalAssignmentOrder order) =>
            new("assign", order.RequestId, "Reading", null, order.RegistrationId, order.ReaderId, []);

        bool LocalAssignmentStill(Guid request)
        {
            var still = localAssignment?.Invoke();
            return still is not null
                && still.RequestId == request
                && string.Equals(still.ReaderId.Trim(), readerId, StringComparison.OrdinalIgnoreCase);
        }

        async Task<TimeSpan> CycleAsync()
        {
            if (TryLocal(out var drivingOrder) && !(allowCheckpointTiming?.Invoke() ?? false))
            {
                previousCommand = "assign";
                polls++;
                return await AssignAsync(LocalPoll(drivingOrder), publishObservations: false);
            }

            RfidCommandPoll poll;
            using var pollLimit = pollBudget is TimeSpan budget && budget > TimeSpan.Zero
                ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
                : null;
            pollLimit?.CancelAfter(pollBudget ?? TimeSpan.Zero);
            var pollToken = pollLimit?.Token ?? cancellationToken;
            try
            {
                poll = await commands.PollAsync(readerId, activeRequestId, pollToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (RfidGatewayRejectedException ex)
            {
                timingBlocked = true;
                Once(
                    "poll-rejected:" + ex.StatusCode,
                    ex.StatusCode == 401
                        ? "Máy chủ từ chối quyền đầu đọc. Dừng thu timing."
                        : "Máy chủ từ chối lệnh đọc. Dừng thu timing.");
                return pollInterval;
            }
            catch (Exception ex)
            {
                Once("poll:" + ex.Message, $"Không kéo được lệnh đọc: {ex.Message}");
                if (TryLocal(out var offlineOrder) && !(allowCheckpointTiming?.Invoke() ?? false))
                {
                    polls++;
                    return await AssignAsync(LocalPoll(offlineOrder), publishObservations: false);
                }

                if (!timingBlocked && (allowCheckpointTiming?.Invoke() ?? false))
                {
                    Once(
                        "poll-offline-scan",
                        "WebAPI không trả lời. Vẫn đọc đầu đọc và lưu timing trên máy.");
                    return await CheckpointAsync(new RfidCommandPoll(
                        "checkpoint", null, null, null, null, readerId, []));
                }

                return pollInterval;
            }

            if (poll.RequestId is Guid requestId)
            {
                activeRequestId = requestId;
            }

            var command = poll.Command?.Trim().ToLowerInvariant() ?? "";
            if (command == "hold")
            {
                heldPolls++;
                releaseSuppressOnScan = true;
                Clear(lastSent, readerId, poll.ReleaseTagIds);
                Once("hold", "[hold] Đã gán thẻ. Chờ lệnh bắt đầu quét checkpoint.");
                previousCommand = command;
                polls++;
                return pollInterval;
            }

            if (command == "assign")
            {
                previousCommand = command;
                polls++;
                return await AssignAsync(poll);
            }

            if (TryLocal(out var localOrder) && !(allowCheckpointTiming?.Invoke() ?? false))
            {
                previousCommand = "assign";
                polls++;
                return await AssignAsync(LocalPoll(localOrder), publishObservations: false);
            }

            if (!(allowCheckpointTiming?.Invoke() ?? true))
            {
                skipped++;
                Clear(lastSent, readerId, poll.ReleaseTagIds);
                Once("idle", "[idle] Chưa bật quét checkpoint. Không đọc đầu đọc và không gửi timing.");
                previousCommand = "idle";
                polls++;
                return pollInterval;
            }

            return await CheckpointAsync(poll);
        }

        async Task<TimeSpan> CheckpointAsync(RfidCommandPoll poll)
        {
            if (session is null)
            {
                try
                {
                    session = await connect(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    readerConnected?.Invoke(false);
                    if (maxPolls is not null)
                    {
                        throw;
                    }

                    Write($"Mất kết nối đầu đọc: {ex.Message}. Thử lại sau {ReconnectDelay.TotalSeconds:0} giây.");
                    return ReconnectDelay;
                }
            }

            if (session is IRfPowerSession power && !ReferenceEquals(poweredSession, session))
            {
                var report = await CheckpointPower.ApplyAsync(power, cancellationToken);
                poweredSession = session;
                powerReport?.Invoke(report);
            }

            var startedAt = pace.Elapsed;
            var outcome = await InventoryAsync(session, connect, cancellationToken);
            session = outcome.Session;
            if (!outcome.Success)
            {
                readerConnected?.Invoke(false);
                if (maxPolls is not null)
                {
                    throw outcome.Error ?? new IOException("Không đọc được đầu đọc YPD-202.");
                }

                Write($"Mất kết nối đầu đọc: {outcome.Error?.Message}. Thử lại sau {ReconnectDelay.TotalSeconds:0} giây.");
                session = null;
                poweredSession = null;
                return ReconnectDelay;
            }

            readerConnected?.Invoke(true);
            polls++;
            var result = outcome.Result!;
            var observations = Unique(result);
            if (previousCommand == "hold" || releaseSuppressOnScan)
            {
                lastSent.Clear();
                releaseSuppressOnScan = false;
            }

            Clear(lastSent, readerId, poll.ReleaseTagIds);
            if (observations.Count > 0 && !IsComplete(result))
            {
                Write(
                    $"[checkpoint] Lượt chưa hoàn chỉnh ({result.CompletionStatus}), " +
                    $"vẫn xử lý {observations.Count} EPC đã nhận ({Milliseconds(pace.Elapsed - startedAt)} ms).");
            }

            foreach (var observation in observations)
            {
                var key = SuppressKey(readerId, observation.Epc);
                if (suppressWindow > TimeSpan.Zero
                    && lastSent.TryGetValue(key, out var seenAt)
                    && observation.ObservedAtUtc - seenAt < suppressWindow)
                {
                    suppressed++;
                    Write($"[suppress] EPC:{observation.Epc} trong {suppressWindow.TotalSeconds:0}s.");
                    continue;
                }

                if (suppressWindow > TimeSpan.Zero)
                {
                    lastSent[key] = observation.ObservedAtUtc;
                }

                if (offlineTiming is not null)
                {
                    var captured = offlineTiming.Capture(
                        readerId,
                        observation.Epc,
                        observation.ObservedAtUtc,
                        TimestampSources.GatewayClock);
                    if (captured.Status == OfflineCaptureStatus.WriteFailed)
                    {
                        lastSent.Remove(key);
                        Write(
                            $"Không lưu được lượt checkpoint {captured.CheckpointId}. {captured.Message}");
                    }
                    else if (captured.Status == OfflineCaptureStatus.NotRecording)
                    {
                        lastSent.Remove(key);
                    }
                    else if (captured.Status == OfflineCaptureStatus.Saved)
                    {
                        Write(
                            $"[local] readId={captured.ReadId} EPC:{observation.Epc} " +
                            "chỉ trên máy, chờ gửi.");
                    }

                    continue;
                }

                var timingRead = new TimingRead(
                    Guid.NewGuid(),
                    readerId,
                    "EPC",
                    observation.Epc,
                    observation.ObservedAtUtc,
                    TimestampSources.GatewayClock);
                try
                {
                    var ack = await timing.SendAsync(timingRead, cancellationToken);
                    sent++;
                    Write(
                        $"[{ack.Outcome}] readId={ack.ReadId} checkpoint={ack.CheckpointId} " +
                        $"registration={ack.RegistrationId} log={ack.RaceEventLogId} sequence={ack.Sequence} " +
                        $"timestampSource={timingRead.TimestampSource}");
                }
                catch (TimingReadRejectedException ex)
                {
                    Write($"[rejected] readId={timingRead.ReadId} tag={timingRead.TagId} {ex.Message}");
                }
            }

            if (observations.Count == 0)
            {
                Once(
                    "checkpoint-empty:" + result.CompletionStatus,
                    IsComplete(result)
                        ? "[checkpoint] không thấy EPC."
                        : $"[checkpoint] Lượt chưa hoàn chỉnh ({result.CompletionStatus}), chưa có EPC.");
            }

            previousCommand = "checkpoint";
            return pollInterval;
        }

        async Task<TimeSpan> AssignAsync(RfidCommandPoll poll, bool publishObservations = true)
        {
            if (poll.RequestId is not Guid assignmentId)
            {
                Once("assign-no-id", "[assign] Thiếu requestId, bỏ qua nhịp gán.");
                return pollInterval;
            }

            var pollReader = string.IsNullOrWhiteSpace(poll.ReaderId) ? readerId : poll.ReaderId!.Trim();
            if (!string.Equals(pollReader, readerId, StringComparison.OrdinalIgnoreCase))
            {
                Once("assign-other-reader", "[assign] Lệnh không thuộc đầu đọc này.");
                return pollInterval;
            }

            assignments++;
            if (read is null || !read.Matches(assignmentId, readerId, poll.RegistrationId))
            {
                // Yêu cầu mới: kết quả của yêu cầu trước bị bỏ, không dùng cho BIB khác.
                read = new AssignmentRead(assignmentId, readerId, poll.RegistrationId);
                if (HasServerResult(poll.Status))
                {
                    read.Closed = true;
                    read.State = AssignmentReadState.ServerHasResult;
                    Write($"[assign] request={assignmentId} đã có kết quả {poll.Status} trên RaceDay. Không đọc lại.");
                    Report(read);
                }
            }

            var current = read;
            if (current.Closed)
            {
                if (current.NeedsPost && !current.Posted)
                {
                    current.Posted = await TryPostAsync(current);
                    Report(current);
                }
                else
                {
                    Once(
                        "assign-held:" + assignmentId,
                        $"[assign] request={assignmentId} đã giữ EPC. Không gửi thêm lệnh inventory.");
                }

                return pollInterval;
            }

            if (session is null)
            {
                try
                {
                    session = await connect(cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    readerConnected?.Invoke(false);
                    session = null;
                    poweredSession = null;
                    current.State = AssignmentReadState.Connecting;
                    current.LastRound = RoundOf(ex);
                    current.LastDistinct = 0;
                    Note($"[assign] chẩn đoán frameEpc=0 epc=0 chờ=0ms kếtThúc={EndOf(ex)}");
                    Write($"[assign] {DescribeLink(ex)} Vẫn đang chờ thẻ. Có thể bấm Hủy.");
                    Report(current);
                    return ReconnectDelay;
                }
            }

            current.State = AssignmentReadState.Reading;
            var roundStart = pace.Elapsed;
            var budget = Ypd202InventoryExchange.DefaultBudget;
            Ypd202InventoryResult? result = null;
            Exception? failure = null;
            try
            {
                result = await session.InventoryOnceAsync(cancellationToken, budget, holdFirstValidEpc: true);
                readerConnected?.Invoke(true);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            var took = Milliseconds(pace.Elapsed - roundStart);
            if (failure is not null)
            {
                session?.Dispose();
                session = null;
                poweredSession = null;
                readerConnected?.Invoke(false);
                current.LastRound = RoundOf(failure);
                current.LastDistinct = 0;
                current.State = EndOf(failure) == "tcp"
                    ? AssignmentReadState.Connecting
                    : AssignmentReadState.Reading;
                Note($"[assign] chẩn đoán frameEpc=0 epc=0 chờ={took}ms kếtThúc={EndOf(failure)}");
                Write($"[assign] {DescribeLink(failure)} Vẫn đang chờ thẻ. Có thể bấm Hủy.");
                Report(current);
                return ReconnectDelay;
            }

            if (!publishObservations && !LocalAssignmentStill(assignmentId))
            {
                Write($"[assign] request={assignmentId} đã kết thúc trước khi giữ. Bỏ EPC, không chuyển sang phiên khác.");
                return pollInterval;
            }

            var unique = Unique(result!);
            Note(Diagnostic(result!, unique.Count, took));
            if (IsComplete(result!) && unique.Count == 1)
            {
                current.Tags.Clear();
                current.Tags.AddRange(unique);
                current.LastDistinct = 1;
                current.Closed = true;
                current.NeedsPost = publishObservations;
                current.State = AssignmentReadState.Held;
                current.LastRound = AssignmentRoundKind.Tags;
                Write(
                    $"[assign] request={assignmentId} đúng một EPC ({took} ms). " +
                    "Dừng inventory và giữ kết quả.");
                current.Posted = publishObservations && await TryPostAsync(current);
                Report(current);
                return pollInterval;
            }

            if (IsComplete(result!) && unique.Count > 1)
            {
                current.Tags.Clear();
                current.LastDistinct = unique.Count;
                current.LastRound = AssignmentRoundKind.Multiple;
                current.State = AssignmentReadState.Reading;
                current.Posted = false;
                Once(
                    "assign-multi:" + unique.Count,
                    "[assign] Có nhiều thẻ. Hãy giữ lại một thẻ trước anten.");
                Report(current);
                return pollInterval;
            }

            current.LastDistinct = unique.Count;
            if (IsComplete(result!))
            {
                current.LastRound = AssignmentRoundKind.Empty;
                Once("assign-wait", "[assign] Đang chờ thẻ…");
            }
            else if (unique.Count > 0)
            {
                current.LastRound = AssignmentRoundKind.UnconfirmedWithEpc;
                Once(
                    "assign-gap:" + unique.Count,
                    "[assign] Có frame EPC nhưng lượt chưa có frame kết thúc. Chưa giữ EPC, vẫn đang đọc.");
            }
            else
            {
                current.LastRound = AssignmentRoundKind.Unconfirmed;
                Once("assign-gap-empty", "[assign] Lượt chưa có frame kết thúc và chưa có EPC. Vẫn đang chờ thẻ.");
            }

            Report(current);
            return pollInterval;
        }

        async Task<bool> TryPostAsync(AssignmentRead item)
        {
            try
            {
                await commands.PostObservationsAsync(
                    item.RequestId,
                    readerId,
                    item.Tags.Select(tag => new RfidObservedTag(tag.Epc, tag.ObservedAtUtc)).ToArray(),
                    cancellationToken);
                Write($"[assign] request={item.RequestId} {item.Tags.Count} EPC.");
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Once(
                    "post:" + item.RequestId + ":" + ex.Message,
                    $"[assign] Không nộp được EPC: {ex.Message} Giữ kết quả và gửi lại, không đọc lại thẻ.");
                return false;
            }
        }

        void Report(AssignmentRead item)
        {
            var report = new AssignmentReadReport(
                item.RequestId,
                item.ReaderId,
                item.RegistrationId,
                item.State,
                item.State == AssignmentReadState.Held ? item.Tags.Count : item.LastDistinct,
                item.Posted,
                item.LastRound,
                item.State == AssignmentReadState.Held && item.Tags.Count == 1 ? item.Tags[0].Epc : null);
            if (report == item.LastReport)
            {
                return;
            }

            item.LastReport = report;
            assignmentReport?.Invoke(report);
        }

        void Write(string message)
        {
            repeatKey = null;
            sink(message);
        }

        // Không xóa khóa của Once, để dòng trạng thái lặp không bị ghi lại mỗi lượt.
        void Note(string message) => sink(message);

        static string Diagnostic(Ypd202InventoryResult result, int distinct, string took)
        {
            var reason = string.IsNullOrEmpty(result.EndReason) ? result.CompletionStatus : result.EndReason;
            return $"[assign] chẩn đoán frameEpc={result.ValidEpcFrames} epc={distinct} chờ={took}ms kếtThúc={reason}";
        }

        // Với nhịp 500 ms, dòng trạng thái lặp lại chỉ ghi một lần cho tới khi có dòng khác.
        void Once(string key, string message)
        {
            if (repeatKey == key)
            {
                return;
            }

            repeatKey = key;
            sink(message);
        }
    }

    private static bool IsComplete(Ypd202InventoryResult result) =>
        string.Equals(result.CompletionStatus, "Confirmed", StringComparison.Ordinal);

    private static bool HasServerResult(string? status) =>
        string.Equals(status, "Observed", StringComparison.OrdinalIgnoreCase);

    private static string EndOf(Exception ex) => ex switch
    {
        TimeoutException => "timeout",
        IOException io when IsCorruptFrame(io) => "corrupt",
        IOException => "tcp",
        _ => "error"
    };

    private static bool IsCorruptFrame(IOException ex) =>
        ex.Message.Contains("checksum", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("Unexpected", StringComparison.OrdinalIgnoreCase)
        || ex.Message.Contains("Inventory", StringComparison.OrdinalIgnoreCase);

    private static string Milliseconds(TimeSpan span) => span.TotalMilliseconds.ToString("0");

    private static AssignmentRoundKind RoundOf(Exception ex) => EndOf(ex) switch
    {
        "timeout" => AssignmentRoundKind.Timeout,
        "tcp" => AssignmentRoundKind.LinkError,
        "corrupt" => AssignmentRoundKind.Corrupt,
        _ => AssignmentRoundKind.LinkError
    };

    private static string DescribeLink(Exception ex) => EndOf(ex) switch
    {
        "timeout" => "Hết thời gian chờ phản hồi đầu đọc.",
        "corrupt" => "Frame đầu đọc hỏng.",
        _ => "Lỗi kết nối TCP tới đầu đọc."
    };

    private static List<(string Epc, DateTime ObservedAtUtc)> Unique(Ypd202InventoryResult result)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var observations = new List<(string Epc, DateTime ObservedAtUtc)>();
        foreach (var observation in result.Observations)
        {
            if (!seen.Add(observation.Epc))
            {
                continue;
            }

            var observedAtUtc = observation.ObservedAt.UtcDateTime;
            if (observedAtUtc.Kind != DateTimeKind.Utc)
            {
                observedAtUtc = DateTime.SpecifyKind(observedAtUtc, DateTimeKind.Utc);
            }

            observations.Add((observation.Epc, observedAtUtc));
        }

        return observations;
    }

    private static void Clear(
        Dictionary<string, DateTime> lastSent,
        string readerId,
        IReadOnlyList<string>? tags)
    {
        if (tags is null)
        {
            return;
        }

        foreach (var tag in tags)
        {
            if (!string.IsNullOrWhiteSpace(tag))
            {
                lastSent.Remove(SuppressKey(readerId, tag.Trim()));
            }
        }
    }

    private static string SuppressKey(string readerId, string tagId) => $"{readerId}|EPC|{tagId}";

    private static async Task<InventoryOutcome> InventoryAsync(
        IYpd202Session? session,
        Func<CancellationToken, Task<IYpd202Session>> connect,
        CancellationToken cancellationToken)
    {
        var createdHere = session is null;
        try
        {
            session ??= await connect(cancellationToken);
            var result = await session.InventoryOnceAsync(cancellationToken);
            return InventoryOutcome.Ok(session, result);
        }
        catch (OperationCanceledException)
        {
            if (createdHere)
            {
                session?.Dispose();
            }

            throw;
        }
        catch (Exception ex)
        {
            session?.Dispose();
            return InventoryOutcome.Fail(ex);
        }
    }

    private sealed class AssignmentRead(Guid requestId, string readerId, Guid? registrationId)
    {
        public Guid RequestId { get; } = requestId;
        public string ReaderId { get; } = readerId;
        public Guid? RegistrationId { get; } = registrationId;
        public List<(string Epc, DateTime ObservedAtUtc)> Tags { get; } = [];
        public AssignmentReadState State { get; set; } = AssignmentReadState.Reading;
        public AssignmentRoundKind LastRound { get; set; }
        public AssignmentReadReport? LastReport { get; set; }
        public int LastDistinct { get; set; }
        public bool Closed { get; set; }
        public bool NeedsPost { get; set; }
        public bool Posted { get; set; }

        public bool Matches(Guid request, string reader, Guid? registration) =>
            RequestId == request
            && string.Equals(ReaderId, reader, StringComparison.OrdinalIgnoreCase)
            && RegistrationId == registration;
    }

    private sealed record InventoryOutcome(bool Success, IYpd202Session? Session, Ypd202InventoryResult? Result, Exception? Error)
    {
        public static InventoryOutcome Ok(IYpd202Session session, Ypd202InventoryResult result)
            => new(true, session, result, null);

        public static InventoryOutcome Fail(Exception error) => new(false, null, null, error);
    }
}
