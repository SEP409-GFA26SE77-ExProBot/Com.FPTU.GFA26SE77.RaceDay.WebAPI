using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineTimingTests
{
    private const string Url = "https://tunnel-a.example";
    private const string OtherUrl = "https://tunnel-b.example";
    private const string ReaderId = "rd-aabbccddeeff00112233445566778899";
    private const string Epc = "E20000112233445566778899";
    private const string OtherEpc = "E2000011223344556677889A";
    private static readonly DateTime When = new(2026, 12, 7, 1, 15, 1, DateTimeKind.Utc);
    private static readonly Guid Organizer = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid StartId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid FinishId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid RunnerId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public async Task A_saved_lap_keeps_its_read_id_and_time_until_duplicate_confirms_it()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var scope = Scope(StartId);
        var saved = store.Record(scope, Epc, When, TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Saved, saved.Status);
        var readId = saved.Lap!.ReadId;
        var text = File.ReadAllText(Directory.EnumerateFiles(TimingDir(dir.Path), "*.json").Single());
        Assert.DoesNotContain("ServiceKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", text, StringComparison.OrdinalIgnoreCase);

        var sends = new List<TimingRead>();
        await OfflineTimingSync.SendAsync(
            store, scope, StartId,
            (read, _) =>
            {
                sends.Add(read);
                throw new HttpRequestException("mat phan hoi");
            },
            _ => "0021", When, CancellationToken.None);

        var pending = Assert.Single(store.List(Url, Organizer, EventId));
        Assert.Equal(readId, pending.ReadId);
        Assert.Equal(When, Specify(pending.ObservedAtUtc));
        Assert.Equal(OfflineTimingStatus.Pending, pending.Status);
        Assert.Equal(readId, Assert.Single(sends).ReadId);

        await OfflineTimingSync.SendAsync(
            store, scope, StartId,
            (read, _) =>
            {
                sends.Add(read);
                return Task.FromResult(Ack("Duplicate", read.ReadId));
            },
            _ => "0021", When, CancellationToken.None);

        var confirmed = Assert.Single(store.List(Url, Organizer, EventId));
        Assert.Equal(readId, confirmed.ReadId);
        Assert.Equal(When, Specify(confirmed.ObservedAtUtc));
        Assert.Equal(OfflineTimingStatus.ServerConfirmed, confirmed.Status);
        Assert.Equal("Duplicate", confirmed.ServerOutcome);
        Assert.Equal("0021", confirmed.BibNumber);
        Assert.Equal(2, sends.Count);
        Assert.All(sends, item => Assert.Equal(readId, item.ReadId));
        Assert.All(sends, item => Assert.Equal(When, item.ObservedAtUtc));
        using var json = JsonDocument.Parse(File.ReadAllText(Directory.EnumerateFiles(TimingDir(dir.Path), "*.json").Single()));
        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("bibNumber").ValueKind);
    }

    [Fact]
    public void The_same_epc_after_fifteen_seconds_and_a_restart_is_still_one_lap()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var scope = Scope(StartId);
        var first = store.Record(scope, Epc, When, TimestampSources.GatewayClock);
        var again = store.Record(scope, Epc, When.AddSeconds(20), TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Duplicate, again.Status);
        Assert.Equal(first.Lap!.ReadId, again.Lap!.ReadId);

        var restarted = new OfflineTimingStore(dir.Path);
        var lap = Assert.Single(restarted.List(Url, Organizer, EventId));
        Assert.Equal(first.Lap.ReadId, lap.ReadId);
        Assert.Equal(When, Specify(lap.ObservedAtUtc));
        Assert.Empty(restarted.List(OtherUrl, Organizer, EventId));
    }

    [Fact]
    public void Start_and_finish_are_two_laps_and_two_epcs_stay_apart()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        store.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        store.Record(Scope(FinishId), Epc, When.AddSeconds(30), TimestampSources.GatewayClock);
        store.Record(Scope(StartId), OtherEpc, When.AddMilliseconds(10), TimestampSources.GatewayClock);
        var laps = store.List(Url, Organizer, EventId);
        Assert.Equal(3, laps.Count);
        Assert.Equal(2, laps.Count(item => item.CheckpointId == StartId));
        Assert.Single(laps, item => item.CheckpointId == FinishId);
    }

    [Fact]
    public void Learning_the_bib_updates_the_same_lap()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var scope = Scope(StartId);
        var saved = store.Record(scope, Epc, When, TimestampSources.GatewayClock);
        Assert.Null(saved.Lap!.RegistrationId);
        store.RememberRegistration(scope, saved.Lap.ReadId, RunnerId, "0021");
        var lap = Assert.Single(store.List(Url, Organizer, EventId));
        Assert.Equal(saved.Lap.ReadId, lap.ReadId);
        Assert.Equal(RunnerId, lap.RegistrationId);
        Assert.Equal("0021", lap.BibNumber);
        Assert.Equal(When, Specify(lap.ObservedAtUtc));
    }

    [Fact]
    public async Task An_unknown_tag_does_not_block_another_and_a_checkpoint_change_is_not_sent()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var start = Scope(StartId);
        store.Record(start, Epc, When, TimestampSources.GatewayClock);
        store.Record(start, OtherEpc, When.AddSeconds(1), TimestampSources.GatewayClock);
        var sent = new List<string>();
        await OfflineTimingSync.SendAsync(
            store, start, StartId,
            (read, _) =>
            {
                sent.Add(read.TagId);
                if (read.TagId == Epc)
                {
                    throw new TimingReadRejectedException(400, "Thẻ chưa được gán cho vận động viên trong phạm vi giải này.");
                }

                return Task.FromResult(Ack("Accepted", read.ReadId));
            },
            _ => null, When, CancellationToken.None);

        var laps = store.List(Url, Organizer, EventId);
        Assert.Equal(OfflineTimingStatus.WaitingForMap, laps.Single(item => item.Epc == Epc).Status);
        Assert.Equal(OfflineTimingStatus.ServerConfirmed, laps.Single(item => item.Epc == OtherEpc).Status);
        Assert.Equal(2, sent.Count);

        var moved = store.Record(Scope(FinishId), "E2000011223344556677889B", When, TimestampSources.GatewayClock);
        sent.Clear();
        await OfflineTimingSync.SendAsync(
            store, Scope(FinishId), StartId,
            (read, _) =>
            {
                sent.Add(read.TagId);
                return Task.FromResult(Ack("Accepted", read.ReadId));
            },
            _ => null, When, CancellationToken.None);
        Assert.Empty(sent);
        Assert.Equal(OfflineTimingStatus.Blocked, store.List(Url, Organizer, EventId).Single(item => item.ReadId == moved.Lap!.ReadId).Status);
    }

    [Fact]
    public void A_write_failure_keeps_the_previous_lap_and_does_not_claim_success()
    {
        using var dir = new TempRoot();
        var writes = 0;
        var store = new OfflineTimingStore(dir.Path, (_, _) =>
        {
            writes++;
            if (writes > 1)
            {
                throw new UnauthorizedAccessException("access denied");
            }

            throw new InvalidOperationException("replaced below");
        });
        // The first call must succeed through the real writer. Use a store that fails only the second file.
        var real = new OfflineTimingStore(dir.Path, (path, contents) =>
        {
            writes++;
            if (writes > 1)
            {
                throw new UnauthorizedAccessException("access denied " + path);
            }

            RaceDay.RfidGateway.Setup.GatewayConfigStore.SaveAtomic(path, contents);
        });
        var first = real.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Saved, first.Status);
        var failed = real.Record(Scope(StartId), OtherEpc, When, TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.WriteFailed, failed.Status);
        Assert.Contains(StartId.ToString("D"), failed.Message);
        Assert.DoesNotContain("đã lưu", failed.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Epc, Assert.Single(real.List(Url, Organizer, EventId)).Epc);
        _ = store;
    }

    [Fact]
    public async Task Parallel_records_do_not_overwrite_each_other()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var scope = Scope(StartId);
        await Task.WhenAll(
            Task.Run(() => store.Record(scope, Epc, When, TimestampSources.GatewayClock)),
            Task.Run(() => store.Record(scope, OtherEpc, When.AddSeconds(1), TimestampSources.GatewayClock)));
        Assert.Equal(2, store.List(Url, Organizer, EventId).Count);
    }

    [Fact]
    public async Task Poll_failure_while_scanning_stores_a_lap_without_waiting_for_http()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var recorder = new OfflineTimingRecorder(store);
        recorder.Use(Scope(StartId));
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var when = new DateTimeOffset(When);
        var reader = new FakeReader(clock, trace)
        {
            WhenEmpty = new Round(
                new Ypd202InventoryResult(
                    [new Ypd202TagObservation(Epc, 1, when)],
                    "Confirmed",
                    1,
                    "end"),
                TimeSpan.FromMilliseconds(20))
        };
        var commands = new ScriptedCommands(clock, trace)
        {
            WhenEmpty = new RfidCommandPoll("checkpoint", null, null, null, null, ReaderId, []),
            PollFailure = poll => poll == 1 ? new HttpRequestException("offline") : null
        };
        var sender = new RecordingSender();

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            sender,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 1,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => true,
            clock: clock,
            offlineTiming: recorder);

        Assert.Empty(sender.Reads);
        var lap = Assert.Single(store.List(Url, Organizer, EventId));
        Assert.Equal(Epc, lap.Epc);
        Assert.Equal(OfflineTimingStatus.Pending, lap.Status);
        Assert.Contains(trace, item => item == "inventory");
    }

    [Fact]
    public async Task A_slow_poll_does_not_block_the_inventory()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var recorder = new OfflineTimingRecorder(store);
        recorder.Use(Scope(StartId));
        var reader = new FakeReader(new FakeClock())
        {
            WhenEmpty = new Round(
                new Ypd202InventoryResult(
                    [new Ypd202TagObservation(Epc, 1, new DateTimeOffset(When))],
                    "Confirmed",
                    1,
                    "end"),
                TimeSpan.FromMilliseconds(5))
        };
        var started = DateTime.UtcNow;
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            new HangingPoll(),
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 1,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => true,
            offlineTiming: recorder,
            pollBudget: TimeSpan.FromMilliseconds(200));

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(3));
        Assert.Equal(1, reader.InventoryCommands);
        Assert.Single(store.List(Url, Organizer, EventId));
    }

    [Fact]
    public async Task Losing_the_reader_creates_no_lap_and_assignment_creates_no_timing()
    {
        using var dir = new TempRoot();
        var store = new OfflineTimingStore(dir.Path);
        var recorder = new OfflineTimingRecorder(store);
        recorder.Use(Scope(StartId));
        using var stop = new CancellationTokenSource();
        var logs = new List<string>();
        var task = Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromException<IYpd202Session>(new IOException("reset")),
            new ScriptedCommands { WhenEmpty = new RfidCommandPoll("checkpoint", null, null, null, null, ReaderId, []) },
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: null,
            stop.Token,
            line =>
            {
                logs.Add(line);
                if (line.Contains("Mất kết nối đầu đọc", StringComparison.Ordinal))
                {
                    stop.Cancel();
                }
            },
            allowCheckpointTiming: () => true,
            offlineTiming: recorder);
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        Assert.Empty(store.List(Url, Organizer, EventId));
        Assert.Contains(logs, line => line.Contains("Mất kết nối đầu đọc", StringComparison.Ordinal));

        var sender = new RecordingSender();
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(new FakeReader(new FakeClock())
            {
                WhenEmpty = new Round(
                    new Ypd202InventoryResult(
                        [new Ypd202TagObservation(Epc, 1, new DateTimeOffset(When))],
                        "Confirmed",
                        1,
                        "end"),
                    TimeSpan.FromMilliseconds(5))
            }),
            new ScriptedCommands
            {
                WhenEmpty = new RfidCommandPoll("assign", Guid.NewGuid(), "Reading", EventId, RunnerId, ReaderId, [])
            },
            sender,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 1,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => true,
            offlineTiming: recorder);
        Assert.Empty(sender.Reads);
        Assert.Empty(store.List(Url, Organizer, EventId));
    }

    private static OfflineTimingScope Scope(Guid checkpoint) =>
        new(Url, Organizer, EventId, DistanceId, checkpoint, ReaderId);

    private static TimingReadAck Ack(string outcome, Guid readId) =>
        new(outcome, readId, readId, Guid.NewGuid(), 1, EventId, StartId, RunnerId);

    private static DateTime Specify(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static string TimingDir(string root)
    {
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var key));
        return Path.Combine(root, key, Organizer.ToString("D"), EventId.ToString("D"), "timing");
    }

    private sealed class HangingPoll : IRfidCommandClient
    {
        public async Task<RfidCommandPoll> PollAsync(string readerId, Guid? requestId, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("poll không được hoàn tất.");
        }

        public Task PostObservationsAsync(
            Guid requestId, string readerId, IReadOnlyList<RfidObservedTag> tags, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-timing-" + Guid.NewGuid().ToString("N"));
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
