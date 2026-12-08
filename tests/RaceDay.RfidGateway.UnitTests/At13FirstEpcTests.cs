using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class At13FirstEpcTests
{
    private const string EpcA = "E200470833106026A8490109";
    private const string EpcB = "E200470833106026A84901AA";
    private const string EpcC = "E200470833106026A84901CC";
    private const string ReaderId = "ypd-202-192.168.1.1";
    private const string Url = "https://tunnel-a.example";
    private static readonly Guid RequestA = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaa1");
    private static readonly Guid RequestB = Guid.Parse("bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbb2");
    private static readonly Guid RegistrationA = Guid.Parse("cccccccc-cccc-4ccc-8ccc-ccccccccccc3");
    private static readonly Guid RegistrationB = Guid.Parse("dddddddd-dddd-4ddd-8ddd-ddddddddddd4");
    private static readonly Guid OrganizerId = Guid.Parse("eeeeeeee-eeee-4eee-8eee-eeeeeeeeeee5");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private static readonly DateTime When = new(2026, 12, 8, 2, 46, 45, DateTimeKind.Utc);

    [Fact]
    public async Task Empty_rounds_then_one_valid_frame_hold_before_the_gap_and_stop_inventory()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(NoTagFrame());
        stream.AddResponse(NoTagFrame());
        stream.AddResponse(NoTagFrame());
        stream.AddResponse(ScriptedReaderStream.EpcFrame(EpcA));
        var reader = new Ypd202Reader(stream, () => stream.Ready);
        var order = new LocalAssignmentOrder(RequestA, RegistrationA, ReaderId);
        var http = new DnsFailCommands();
        var timing = new RecordingSender();
        var reports = new List<AssignmentReadReport>();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        await Run(reader, http, timing, maxPolls: 7, reports, local: () => order);

        watch.Stop();
        Assert.True(watch.Elapsed < Ypd202InventoryExchange.FrameGap, $"Giữ EPC sau {watch.Elapsed}.");
        Assert.Equal(4, stream.Commands.Count);
        Assert.All(stream.Commands, command => Assert.Equal(0x22, command[2]));
        Assert.Equal(0, http.Polls);
        Assert.Equal(0, http.Posts);
        Assert.Empty(timing.Reads);
        var held = Assert.Single(reports, report => report.State == AssignmentReadState.Held);
        Assert.Equal(EpcA, held.HeldEpc);
        Assert.Equal(RequestA, held.RequestId);
        Assert.False(held.Posted);
        Assert.Contains(reports, report => report.LastRound == AssignmentRoundKind.Empty);
        Assert.False(RfidReadRequestRules.CanRetry("Reading", reports[0]));
    }

    [Fact]
    public async Task Two_frames_in_one_buffer_keep_the_first_and_a_split_frame_waits_until_complete()
    {
        var both = new ScriptedReaderStream();
        both.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(EpcA),
            ScriptedReaderStream.EpcFrame(EpcB)));
        both.AddResponse(NoTagFrame());
        using var reader = new Ypd202Reader(both, () => both.Ready);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var first = await reader.InventoryOnceAsync(
            CancellationToken.None,
            Ypd202InventoryExchange.DefaultBudget,
            holdFirstValidEpc: true);
        watch.Stop();

        Assert.True(watch.Elapsed < TimeSpan.FromMilliseconds(400), $"Frame đầu trả về sau {watch.Elapsed}.");
        Assert.Equal("first-epc", first.EndReason);
        Assert.Equal("Confirmed", first.CompletionStatus);
        Assert.Equal(EpcA, Assert.Single(first.Observations).Epc);
        var next = await reader.InventoryOnceAsync(
            CancellationToken.None,
            TimeSpan.FromMilliseconds(300),
            holdFirstValidEpc: true);
        Assert.Empty(next.Observations);
        Assert.Equal("code-0x15", next.EndReason);

        var whole = ScriptedReaderStream.EpcFrame(EpcA);
        var split = new ChunkedReaderStream(whole[..12], whole[12..]);
        using var splitReader = new Ypd202Reader(split, () => false);
        var splitWatch = System.Diagnostics.Stopwatch.StartNew();
        var splitResult = await splitReader.InventoryOnceAsync(
            CancellationToken.None,
            Ypd202InventoryExchange.DefaultBudget,
            holdFirstValidEpc: true);
        splitWatch.Stop();
        Assert.True(splitWatch.Elapsed < Ypd202InventoryExchange.FrameGap);
        Assert.Equal(2, split.Reads);
        Assert.Equal(EpcA, Assert.Single(splitResult.Observations).Epc);

        var cut = new ChunkedReaderStream(whole[..12]);
        using var cutReader = new Ypd202Reader(cut, () => false);
        var error = await Assert.ThrowsAsync<TimeoutException>(() => cutReader.InventoryOnceAsync(
            CancellationToken.None,
            TimeSpan.FromMilliseconds(150),
            holdFirstValidEpc: true));
        Assert.Contains("khung", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", [EpcA]));
        Assert.Equal(1, cut.Reads);
    }

    [Fact]
    public async Task A_bad_checksum_does_not_hold_or_enable_confirm()
    {
        var broken = ScriptedReaderStream.EpcFrame(EpcA);
        broken[^2] ^= 0xFF;
        var stream = new ScriptedReaderStream();
        stream.AddResponse(broken);
        var reader = new Ypd202Reader(stream, () => stream.Ready);
        var order = new LocalAssignmentOrder(RequestA, RegistrationA, ReaderId);
        var reports = new List<AssignmentReadReport>();

        await Run(reader, new DnsFailCommands(), new RecordingSender(), maxPolls: 1, reports, local: () => order);

        var report = Assert.Single(reports);
        Assert.Equal(AssignmentReadState.Reading, report.State);
        Assert.Equal(AssignmentRoundKind.Corrupt, report.LastRound);
        Assert.Null(report.HeldEpc);
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", [EpcA]));
        Assert.True(RfidReadRequestRules.CanCancel("Reading"));
    }

    [Fact]
    public async Task Stale_bytes_and_a_cancelled_session_do_not_move_the_old_epc_to_the_next_bib()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(ScriptedReaderStream.EpcFrame(EpcA));
        var reader = new Ypd202Reader(stream, () => stream.Ready);
        var gate = new LocalAssignmentGate();
        gate.Begin(RequestA, RegistrationA, ReaderId);
        var reports = new List<AssignmentReadReport>();
        var switched = false;

        await Run(
            reader,
            new DnsFailCommands(),
            new RecordingSender(),
            maxPolls: 6,
            reports,
            local: () => gate.Current,
            onReport: report =>
            {
                if (switched || report.RequestId != RequestA || report.State != AssignmentReadState.Held)
                {
                    return;
                }

                switched = true;
                stream.AddStale(ScriptedReaderStream.EpcFrame(EpcA));
                stream.AddResponse(NoTagFrame());
                stream.AddResponse(ScriptedReaderStream.EpcFrame(EpcC));
                gate.End();
                gate.Begin(RequestB, RegistrationB, ReaderId);
            });

        Assert.Equal(EpcA, Assert.Single(reports, report => report.RequestId == RequestA && report.State == AssignmentReadState.Held).HeldEpc);
        var next = Assert.Single(reports, report => report.RequestId == RequestB && report.State == AssignmentReadState.Held);
        Assert.Equal(EpcC, next.HeldEpc);
        Assert.DoesNotContain(reports, report => report.RequestId == RequestB && report.HeldEpc == EpcA);
        Assert.Equal(3, stream.Commands.Count);
    }

    [Fact]
    public async Task A_session_cancelled_while_the_frame_arrives_does_not_keep_that_epc()
    {
        var gate = new LocalAssignmentGate();
        gate.Begin(RequestA, RegistrationA, ReaderId);
        var stream = new CancelDuringReadStream(
            gate,
            RequestB,
            RegistrationB,
            ReaderId,
            ScriptedReaderStream.EpcFrame(EpcA),
            ScriptedReaderStream.EpcFrame(EpcC));
        var reader = new Ypd202Reader(stream, () => false);
        var reports = new List<AssignmentReadReport>();
        var logs = new List<string>();

        await Run(
            reader,
            new DnsFailCommands(),
            new RecordingSender(),
            maxPolls: 3,
            reports,
            local: () => gate.Current,
            log: logs.Add);

        Assert.Contains(logs, line => line.Contains("đã kết thúc trước khi giữ", StringComparison.Ordinal));
        Assert.DoesNotContain(reports, report => report.HeldEpc == EpcA);
        var held = Assert.Single(reports, report => report.State == AssignmentReadState.Held);
        Assert.Equal(RequestB, held.RequestId);
        Assert.Equal(RegistrationB, held.RegistrationId);
        Assert.Equal(EpcC, held.HeldEpc);
        Assert.Equal(2, stream.Commands);
    }

    [Fact]
    public async Task Offline_dns_loss_holds_without_http_and_online_posts_the_held_epc()
    {
        using var dir = new TempAssignRoot();
        var store = new OfflineAssignmentStore(dir.Path);
        var stream = new ScriptedReaderStream();
        stream.AddResponse(NoTagFrame());
        stream.AddResponse(ScriptedReaderStream.EpcFrame(EpcA));
        var reader = new Ypd202Reader(stream, () => stream.Ready);
        var http = new DnsFailCommands();
        var reports = new List<AssignmentReadReport>();

        await Run(
            reader,
            http,
            new RecordingSender(),
            maxPolls: 4,
            reports,
            local: () => new LocalAssignmentOrder(RequestA, RegistrationA, ReaderId));

        Assert.Equal(0, http.Polls);
        Assert.Equal(0, http.Posts);
        Assert.Equal(EpcA, reports.Last(report => report.State == AssignmentReadState.Held).HeldEpc);
        Assert.Empty(store.List(Url, OrganizerId, EventId));

        var saved = store.Confirm(
            Url, OrganizerId, EventId, DistanceId, RegistrationA, "2001", "An", EpcA, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, saved.Outcome);
        Assert.Equal(EpcA, store.List(Url, OrganizerId, EventId).Single().Epc);

        var onlineStream = new ScriptedReaderStream();
        onlineStream.AddResponse(ScriptedReaderStream.EpcFrame(EpcA));
        var onlineReader = new Ypd202Reader(onlineStream, () => onlineStream.Ready);
        var commands = new ScriptedCommands
        {
            WhenEmpty = new RfidCommandPoll("assign", RequestA, "Reading", null, RegistrationA, ReaderId, [])
        };
        var onlineReports = new List<AssignmentReadReport>();
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(onlineReader),
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 3,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: new FakeClock(),
            assignmentReport: onlineReports.Add);

        Assert.True(commands.Polls >= 1);
        Assert.Equal(RequestA, Assert.Single(commands.PostedRequestIds));
        Assert.Equal(EpcA, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Single(onlineStream.Commands);
        Assert.Equal(EpcA, onlineReports.Last(report => report.State == AssignmentReadState.Held).HeldEpc);
        Assert.Equal(EpcA, store.List(Url, OrganizerId, EventId).Single().Epc);
    }

    [Fact]
    public async Task Checkpoint_still_reads_every_epc_and_continues_after_the_first_tag()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(EpcA),
            ScriptedReaderStream.EpcFrame(EpcB),
            ScriptedReaderStream.EndFrame()));
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(EpcC),
            ScriptedReaderStream.EndFrame()));
        var reader = new Ypd202Reader(stream, () => stream.Ready);
        var timing = new RecordingSender();
        var commands = new ScriptedCommands
        {
            WhenEmpty = new RfidCommandPoll("checkpoint", null, "checkpoint", null, null, ReaderId, [])
        };

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.Zero,
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 2,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => true,
            clock: new FakeClock());

        Assert.Equal(2, stream.Commands.Count);
        Assert.Equal([EpcA, EpcB, EpcC], timing.Reads.Select(read => read.TagId).ToArray());
    }

    private static async Task Run(
        Ypd202Reader reader,
        IRfidCommandClient commands,
        RecordingSender timing,
        int maxPolls,
        List<AssignmentReadReport> reports,
        Func<LocalAssignmentOrder?> local,
        Action<string>? log = null,
        Action<AssignmentReadReport>? onReport = null)
    {
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls,
            CancellationToken.None,
            log ?? (_ => { }),
            allowCheckpointTiming: () => false,
            clock: new FakeClock(),
            assignmentReport: report =>
            {
                reports.Add(report);
                onReport?.Invoke(report);
            },
            localAssignment: local);
    }

    private static byte[] NoTagFrame() =>
        Ypd202Protocol.BuildFrame(0x01, 0xFF, [0x15]);

    private sealed class DnsFailCommands : IRfidCommandClient
    {
        public int Polls { get; private set; }
        public int Posts { get; private set; }

        public Task<RfidCommandPoll> PollAsync(string readerId, Guid? requestId, CancellationToken cancellationToken)
        {
            Polls++;
            return Task.FromException<RfidCommandPoll>(new HttpRequestException("No such host is known"));
        }

        public Task PostObservationsAsync(
            Guid requestId,
            string readerId,
            IReadOnlyList<RfidObservedTag> tags,
            CancellationToken cancellationToken)
        {
            Posts++;
            return Task.CompletedTask;
        }
    }

    private sealed class ChunkedReaderStream : Stream
    {
        private readonly byte[][] _chunks;
        public int Reads { get; private set; }

        public ChunkedReaderStream(params byte[][] chunks) => _chunks = chunks;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Reads < _chunks.Length)
            {
                var chunk = _chunks[Reads];
                Reads++;
                chunk.CopyTo(buffer.Span);
                return chunk.Length;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private sealed class CancelDuringReadStream(
        LocalAssignmentGate gate,
        Guid nextRequest,
        Guid nextRegistration,
        string readerId,
        byte[] firstFrame,
        byte[] secondFrame) : Stream
    {
        private int _reads;
        public int Commands { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Commands++;
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Commands++;
            return ValueTask.CompletedTask;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_reads == 0)
            {
                _reads++;
                gate.End();
                gate.Begin(nextRequest, nextRegistration, readerId);
                firstFrame.CopyTo(buffer.Span);
                return firstFrame.Length;
            }

            if (_reads == 1)
            {
                _reads++;
                secondFrame.CopyTo(buffer.Span);
                return secondFrame.Length;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    private sealed class TempAssignRoot : IDisposable
    {
        public TempAssignRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-at13-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
