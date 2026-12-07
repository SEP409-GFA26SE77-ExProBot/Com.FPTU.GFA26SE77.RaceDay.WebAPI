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
/// Lượt gán không gửi timing-reads. Cửa sổ gán tối đa 3 giây kể từ lệnh inventory đầu tiên của yêu cầu;
/// có EPC trong một lượt hoàn chỉnh thì dừng inventory và giữ kết quả theo yêu cầu.
/// Nhánh timing chỉ chạy khi <c>allowCheckpointTiming</c> cho phép. CLI không truyền cờ thì vẫn quét.
/// </summary>
public static class Ypd202ReaderControlLoop
{
    /// <summary>Khoảng nghỉ sau mỗi chu kỳ hoàn tất của đầu đọc thật.</summary>
    public static readonly TimeSpan PollCadence = TimeSpan.FromMilliseconds(500);

    public static readonly TimeSpan AssignmentWindow = TimeSpan.FromSeconds(3);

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
        TimeSpan? assignmentWindow = null,
        Action<AssignmentReadReport>? assignmentReport = null)
    {
        var sink = log ?? Console.WriteLine;
        var pace = clock ?? new StopwatchControlClock();
        var window = assignmentWindow ?? AssignmentWindow;
        var lastSent = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        var sent = 0;
        var suppressed = 0;
        var assignments = 0;
        var heldPolls = 0;
        var skipped = 0;
        var polls = 0;
        IYpd202Session? session = null;
        AssignmentRead? read = null;
        Guid? activeRequestId = null;
        var previousCommand = "";
        var releaseSuppressOnScan = false;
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
        async Task<TimeSpan> CycleAsync()
        {
            RfidCommandPoll poll;
            try
            {
                poll = await commands.PollAsync(readerId, activeRequestId, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Once("poll:" + ex.Message, $"Không kéo được lệnh đọc: {ex.Message}");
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

        async Task<TimeSpan> AssignAsync(RfidCommandPoll poll)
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
                        $"[assign] request={assignmentId} đã đóng cửa sổ đọc. Không gửi thêm lệnh inventory.");
                }

                return pollInterval;
            }

            if (current.WindowStart is null && session is null)
            {
                // Chưa có lệnh inventory nào nên cửa sổ chưa tính. Lỗi nối TCP chờ theo ReconnectDelay.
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
                    current.State = AssignmentReadState.Connecting;
                    current.LastRound = RoundOf(ex);
                    Write($"[assign] {DescribeLink(ex)} Chưa đọc thẻ. Thử nối lại sau {ReconnectDelay.TotalSeconds:0} giây.");
                    Report(current);
                    return ReconnectDelay;
                }
            }

            current.WindowStart ??= pace.Elapsed;
            if (Left(current) <= TimeSpan.Zero)
            {
                await CloseAsync(current);
                return pollInterval;
            }

            current.State = AssignmentReadState.Reading;
            var roundStart = pace.Elapsed;
            var budget = Ypd202InventoryExchange.DefaultBudget;
            Ypd202InventoryResult? result = null;
            Exception? failure = null;
            try
            {
                if (session is null)
                {
                    using var connectLimit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    connectLimit.CancelAfter(Left(current));
                    session = await connect(connectLimit.Token);
                }

                var left = Left(current);
                if (left > TimeSpan.Zero)
                {
                    budget = left < budget ? left : budget;
                    result = await session.InventoryOnceAsync(cancellationToken, budget);
                    readerConnected?.Invoke(true);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                failure = new TimeoutException("Hết thời gian chờ kết nối đầu đọc.");
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            if (failure is not null)
            {
                session?.Dispose();
                session = null;
                readerConnected?.Invoke(false);
                var cutByWindow = failure is TimeoutException
                    && budget < Ypd202InventoryExchange.DefaultBudget
                    && Left(current) <= TimeSpan.Zero;
                if (cutByWindow)
                {
                    // Lượt cuối bị cắt bởi hạn 3 giây, không phải đầu đọc im quá thời gian chờ của nó.
                    Write("[assign] Hết cửa sổ đọc khi đang chờ phản hồi lượt cuối.");
                }
                else
                {
                    current.LastRound = RoundOf(failure);
                    Write($"[assign] {DescribeLink(failure)}");
                }

                if (Left(current) <= ReconnectDelay)
                {
                    await CloseAsync(current);
                    return pollInterval;
                }

                Report(current);
                return ReconnectDelay;
            }

            if (result is null)
            {
                await CloseAsync(current);
                return pollInterval;
            }

            var took = Milliseconds(pace.Elapsed - roundStart);
            var unique = Unique(result);
            if (IsComplete(result) && unique.Count > 0)
            {
                current.Tags.AddRange(unique);
                current.Closed = true;
                current.NeedsPost = true;
                current.State = AssignmentReadState.Held;
                current.LastRound = AssignmentRoundKind.Tags;
                Write(
                    $"[assign] request={assignmentId} lượt hoàn chỉnh có {unique.Count} EPC ({took} ms). " +
                    "Dừng inventory và giữ kết quả.");
                current.Posted = await TryPostAsync(current);
                Report(current);
                return pollInterval;
            }

            if (IsComplete(result))
            {
                current.SawEmpty = true;
                current.LastRound = AssignmentRoundKind.Empty;
                Write($"[assign] Lượt rỗng ({took} ms).");
            }
            else if (unique.Count > 0)
            {
                current.PartialEpcCount = Math.Max(current.PartialEpcCount, unique.Count);
                current.LastRound = AssignmentRoundKind.UnconfirmedWithEpc;
                Write(
                    $"[assign] Lượt chưa hoàn chỉnh, đã nhận EPC ({unique.Count} EPC, {took} ms). " +
                    "Chưa ghi nhận vì thiếu frame kết thúc.");
            }
            else
            {
                current.LastRound = AssignmentRoundKind.Unconfirmed;
                Write($"[assign] Lượt chưa hoàn chỉnh, chưa có EPC ({took} ms).");
            }

            if (Left(current) <= pollInterval)
            {
                // Nghỉ thêm một nhịp sẽ vượt hạn, nên chốt kết quả ngay.
                await CloseAsync(current);
                return pollInterval;
            }

            Report(current);
            return pollInterval;
        }

        async Task CloseAsync(AssignmentRead item)
        {
            item.Closed = true;
            var seconds = window.TotalSeconds.ToString("0.#");
            if (item.PartialEpcCount > 0)
            {
                item.State = AssignmentReadState.Incomplete;
                Write(
                    $"[assign] request={item.RequestId} hết cửa sổ {seconds} giây. " +
                    "Đã nhận EPC nhưng không có lượt hoàn chỉnh. Không ghi nhận EPC.");
            }
            else if (item.SawEmpty)
            {
                item.State = AssignmentReadState.NoTag;
                item.NeedsPost = true;
                item.Posted = await TryPostAsync(item);
            }
            else if (item.LastRound == AssignmentRoundKind.LinkError)
            {
                item.State = AssignmentReadState.LinkFailed;
                Write($"[assign] request={item.RequestId} hết cửa sổ {seconds} giây vì lỗi kết nối TCP. Chưa đọc được thẻ.");
            }
            else if (item.LastRound == AssignmentRoundKind.Timeout)
            {
                item.State = AssignmentReadState.ReaderSilent;
                Write($"[assign] request={item.RequestId} hết cửa sổ {seconds} giây, đầu đọc không phản hồi. Chưa đọc được thẻ.");
            }
            else
            {
                item.State = AssignmentReadState.Incomplete;
                Write($"[assign] request={item.RequestId} hết cửa sổ {seconds} giây, không có lượt hoàn chỉnh.");
            }

            Report(item);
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
                Write(item.Tags.Count == 0
                    ? $"[assign] request={item.RequestId} không thấy EPC."
                    : $"[assign] request={item.RequestId} {item.Tags.Count} EPC.");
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

        TimeSpan Left(AssignmentRead item) =>
            item.WindowStart is TimeSpan start ? window - (pace.Elapsed - start) : window;

        void Report(AssignmentRead item)
        {
            var report = new AssignmentReadReport(
                item.RequestId,
                item.ReaderId,
                item.RegistrationId,
                item.State,
                item.State == AssignmentReadState.Held ? item.Tags.Count : item.PartialEpcCount,
                item.Posted,
                item.LastRound);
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
        string.Equals(status, "Observed", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "Ambiguous", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "NoTag", StringComparison.OrdinalIgnoreCase);

    private static string Milliseconds(TimeSpan span) => span.TotalMilliseconds.ToString("0");

    private static AssignmentRoundKind RoundOf(Exception ex) =>
        ex is TimeoutException ? AssignmentRoundKind.Timeout : AssignmentRoundKind.LinkError;

    private static string DescribeLink(Exception ex) => ex switch
    {
        TimeoutException => "Hết thời gian chờ phản hồi đầu đọc.",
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

        /// <summary>Mốc đồng hồ của lệnh inventory đầu tiên. Một yêu cầu chỉ có một cửa sổ.</summary>
        public TimeSpan? WindowStart { get; set; }

        public bool SawEmpty { get; set; }
        public int PartialEpcCount { get; set; }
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
