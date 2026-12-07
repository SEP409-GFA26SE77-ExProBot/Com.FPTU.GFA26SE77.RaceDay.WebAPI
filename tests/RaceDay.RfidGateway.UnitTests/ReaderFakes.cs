using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

/// <summary>Đồng hồ giả: nghỉ là cộng thời gian ngay, và ghi lại từng lần nghỉ.</summary>
internal sealed class FakeClock(List<string>? trace = null) : IControlClock
{
    public TimeSpan Elapsed { get; private set; }
    public List<TimeSpan> Delays { get; } = [];

    public void Advance(TimeSpan by)
    {
        if (by < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(by));
        }

        Elapsed += by;
    }

    public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Delays.Add(delay);
        trace?.Add($"rest:{delay.TotalMilliseconds:0}");
        Advance(delay);
        return Task.CompletedTask;
    }
}

/// <summary>Đồng hồ mà khoảng nghỉ chỉ kết thúc khi bị hủy.</summary>
internal sealed class BlockingClock : IControlClock
{
    private readonly TaskCompletionSource _resting = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TimeSpan Elapsed => TimeSpan.Zero;
    public List<TimeSpan> Delays { get; } = [];
    public Task Resting => _resting.Task;

    public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
    {
        Delays.Add(delay);
        _resting.TrySetResult();
        return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }
}

internal sealed record Round(Ypd202InventoryResult Result, TimeSpan Takes, Exception? Error = null)
{
    public static Round Tags(DateTime observedAtUtc, TimeSpan takes, params string[] epcs) =>
        new(Inventory("Confirmed", observedAtUtc, epcs), takes);

    public static Round Empty(TimeSpan takes) => new(new Ypd202InventoryResult([], "Confirmed"), takes);

    public static Round Unconfirmed(DateTime observedAtUtc, TimeSpan takes, params string[] epcs) =>
        new(Inventory("Unconfirmed", observedAtUtc, epcs), takes);

    public static Round Fails(Exception error, TimeSpan takes) =>
        new(new Ypd202InventoryResult([], "Confirmed"), takes, error);

    private static Ypd202InventoryResult Inventory(string status, DateTime observedAtUtc, string[] epcs) =>
        new(
            epcs.Select(epc => new Ypd202TagObservation(epc, 0xC2, new DateTimeOffset(observedAtUtc))).ToArray(),
            status);
}

/// <summary>
/// Đầu đọc giả đếm số lệnh inventory. Mỗi lượt tốn thời gian trên đồng hồ giả nhưng không vượt ngân sách được giao,
/// giống đầu đọc thật trả về khi hết thời gian chờ.
/// </summary>
internal sealed class FakeReader(FakeClock clock, List<string>? trace, params Round[] rounds) : IYpd202Session
{
    private readonly Queue<Round> _rounds = new(rounds);
    private int _inFlight;

    public FakeReader(FakeClock clock, params Round[] rounds)
        : this(clock, null, rounds)
    {
    }

    /// <summary>Lượt dùng khi hết kịch bản. Để trống thì lệnh thừa làm test hỏng.</summary>
    public Round? WhenEmpty { get; init; }

    public int InventoryCommands { get; private set; }
    public int MaxInFlight { get; private set; }
    public bool Disposed { get; private set; }
    public List<TimeSpan> Budgets { get; } = [];
    public List<TimeSpan> StartedAt { get; } = [];
    public List<TimeSpan> EndedAt { get; } = [];

    public Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken) =>
        InventoryOnceAsync(cancellationToken, Ypd202InventoryExchange.DefaultBudget);

    public async Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken, TimeSpan budget)
    {
        InventoryCommands++;
        Budgets.Add(budget);
        StartedAt.Add(clock.Elapsed);
        trace?.Add("inventory");
        MaxInFlight = Math.Max(MaxInFlight, Interlocked.Increment(ref _inFlight));
        try
        {
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            var round = _rounds.Count > 0
                ? _rounds.Dequeue()
                : WhenEmpty ?? throw new InvalidOperationException("Đầu đọc giả nhận lệnh inventory ngoài kịch bản.");
            clock.Advance(round.Takes < budget ? round.Takes : budget);
            EndedAt.Add(clock.Elapsed);
            if (round.Error is not null)
            {
                throw round.Error;
            }

            return round.Result;
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    public void Dispose() => Disposed = true;
}

internal sealed class ScriptedCommands(FakeClock? clock, List<string>? trace, params RfidCommandPoll[] polls)
    : IRfidCommandClient
{
    private readonly Queue<RfidCommandPoll> _polls = new(polls);

    public ScriptedCommands(params RfidCommandPoll[] polls)
        : this(null, null, polls)
    {
    }

    /// <summary>Lệnh trả khi hết kịch bản.</summary>
    public RfidCommandPoll? WhenEmpty { get; init; }

    /// <summary>Gọi trước mỗi lần kéo lệnh, với số thứ tự bắt đầu từ 1.</summary>
    public Action<int>? BeforePoll { get; init; }

    /// <summary>Số lần kéo lệnh đầu tiên bị lỗi.</summary>
    public Func<int, Exception?>? PollFailure { get; init; }

    /// <summary>Quyết định lần nộp thứ n (từ 1) của một yêu cầu có lỗi hay không.</summary>
    public Func<Guid, int, Exception?>? PostFailure { get; init; }

    public int Polls { get; private set; }
    public int PostAttempts { get; private set; }
    public List<TimeSpan> PollTimes { get; } = [];
    public List<IReadOnlyList<RfidObservedTag>> Posted { get; } = [];
    public List<Guid> PostedRequestIds { get; } = [];

    public Task<RfidCommandPoll> PollAsync(string readerId, Guid? requestId, CancellationToken cancellationToken)
    {
        Polls++;
        BeforePoll?.Invoke(Polls);
        cancellationToken.ThrowIfCancellationRequested();
        PollTimes.Add(clock?.Elapsed ?? TimeSpan.Zero);
        trace?.Add("poll");
        if (PollFailure?.Invoke(Polls) is Exception failure)
        {
            return Task.FromException<RfidCommandPoll>(failure);
        }

        var poll = _polls.Count > 0
            ? _polls.Dequeue()
            : WhenEmpty ?? throw new InvalidOperationException("Hết kịch bản lệnh.");
        return Task.FromResult(poll);
    }

    public Task PostObservationsAsync(
        Guid requestId,
        string readerId,
        IReadOnlyList<RfidObservedTag> tags,
        CancellationToken cancellationToken)
    {
        PostAttempts++;
        if (PostFailure?.Invoke(requestId, PostAttempts) is Exception failure)
        {
            return Task.FromException(failure);
        }

        trace?.Add("post:" + tags.Count);
        PostedRequestIds.Add(requestId);
        Posted.Add(tags);
        return Task.CompletedTask;
    }
}

internal sealed class RecordingSender(FakeClock? clock = null, List<string>? trace = null) : ITimingReadSender
{
    public List<TimingRead> Reads { get; } = [];
    public List<TimeSpan> SentAt { get; } = [];

    public Task<TimingReadAck> SendAsync(TimingRead read, CancellationToken cancellationToken)
    {
        Reads.Add(read);
        SentAt.Add(clock?.Elapsed ?? TimeSpan.Zero);
        trace?.Add("timing:" + read.TagId);
        return Task.FromResult(new TimingReadAck(
            "Accepted",
            read.ReadId,
            read.ReadId,
            Guid.NewGuid(),
            1,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid()));
    }
}

/// <summary>Luồng TCP giả của đầu đọc: dữ liệu chỉ tới sau khi có lệnh ghi.</summary>
internal sealed class ScriptedReaderStream : Stream
{
    private readonly Queue<byte> _ready = new();
    private readonly Queue<byte[]> _afterWrite = new();

    public List<byte[]> Commands { get; } = [];
    public bool Ready => _ready.Count > 0;

    public void AddStale(byte[] bytes)
    {
        foreach (var item in bytes)
        {
            _ready.Enqueue(item);
        }
    }

    public void AddResponse(byte[] bytes) => _afterWrite.Enqueue(bytes);

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_ready.Count == 0)
        {
            return 0;
        }

        var taken = Math.Min(count, _ready.Count);
        for (var i = 0; i < taken; i++)
        {
            buffer[offset + i] = _ready.Dequeue();
        }

        return taken;
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_ready.Count > 0)
        {
            var taken = Math.Min(buffer.Length, _ready.Count);
            for (var i = 0; i < taken; i++)
            {
                buffer.Span[i] = _ready.Dequeue();
            }

            return ValueTask.FromResult(taken);
        }

        return new ValueTask<int>(WaitAsync(cancellationToken));
    }

    public override void Write(byte[] buffer, int offset, int count) => AcceptWrite(buffer.AsSpan(offset, count).ToArray());

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        AcceptWrite(buffer.ToArray());
        return ValueTask.CompletedTask;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public static byte[] EpcFrame(string epc)
    {
        var bytes = Convert.FromHexString(epc);
        var payload = new byte[5 + bytes.Length];
        payload[0] = 0xC2;
        payload[1] = 0x30;
        payload[2] = 0x00;
        bytes.CopyTo(payload.AsSpan(3));
        return Ypd202Protocol.BuildFrame(0x02, Ypd202Protocol.InventoryCommand, payload);
    }

    public static byte[] EndFrame() =>
        Ypd202Protocol.BuildFrame(0x01, Ypd202Protocol.InventoryCommand, [0x00]);

    public static byte[] Concat(params byte[][] parts)
    {
        var all = new byte[parts.Sum(part => part.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(all.AsSpan(offset));
            offset += part.Length;
        }

        return all;
    }

    private void AcceptWrite(byte[] command)
    {
        Commands.Add(command);
        if (_afterWrite.Count == 0)
        {
            return;
        }

        foreach (var item in _afterWrite.Dequeue())
        {
            _ready.Enqueue(item);
        }
    }

    private static async Task<int> WaitAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.Infinite, cancellationToken);
        return 0;
    }
}
