using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineAssignmentTests
{
    private const string Url = "https://tunnel-a.example";
    private const string ReaderId = "rd-aabbccddeeff00112233445566778899";
    private const string Epc = "E20000112233445566778899";
    private const string OtherEpc = "E2000011223344556677889A";
    private static readonly DateTime When = new(2026, 12, 7, 1, 15, 1, DateTimeKind.Utc);
    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherEvent = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid RunnerId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid OtherRunner = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid CheckpointId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public async Task Empty_antenna_past_sixty_seconds_then_one_tag_holds_without_timing()
    {
        var clock = new FakeClock();
        var rounds = Enumerable.Range(0, 121)
            .Select(_ => Round.Empty(TimeSpan.FromMilliseconds(5)))
            .Append(Tag(Epc, When))
            .ToArray();
        var reader = new FakeReader(clock, rounds);
        var reports = new List<AssignmentReadReport>();
        var sender = new RecordingSender();
        var capture = new OfflineTimingRecorder(new OfflineTimingStore(Path.Combine(Path.GetTempPath(), "unused-" + Guid.NewGuid().ToString("N"))));
        var order = new LocalAssignmentOrder(Guid.NewGuid(), RunnerId, ReaderId);

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            new AlwaysOffline(),
            sender,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 122,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            assignmentReport: reports.Add,
            offlineTiming: capture,
            localAssignment: () => order);

        Assert.Empty(sender.Reads);
        Assert.Equal(122, reader.InventoryCommands);
        Assert.Contains(reports, item => item.LastRound == AssignmentRoundKind.Empty);
        var held = reports.Last(item => item.State == AssignmentReadState.Held);
        Assert.Equal(Epc, held.HeldEpc);
        Assert.False(held.Posted);
        Assert.True(clock.Delays.Count(item => item == Ypd202ReaderControlLoop.PollCadence) >= 120);
    }

    [Fact]
    public async Task Two_tags_then_one_tag_holds_the_single_epc_and_cancel_stops()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            new Round(new Ypd202InventoryResult(
                [
                    new Ypd202TagObservation(Epc, 1, new DateTimeOffset(When)),
                    new Ypd202TagObservation(OtherEpc, 1, new DateTimeOffset(When))
                ],
                "Confirmed",
                2,
                "end"), TimeSpan.FromMilliseconds(5)),
            Tag(Epc, When.AddSeconds(1)));
        var reports = new List<AssignmentReadReport>();
        var order = new LocalAssignmentOrder(Guid.NewGuid(), RunnerId, ReaderId);
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            new AlwaysOffline(),
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 2,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            assignmentReport: reports.Add,
            localAssignment: () => order);

        Assert.Contains(reports, item => item.LastRound == AssignmentRoundKind.Multiple);
        Assert.Equal(Epc, reports.Last(item => item.State == AssignmentReadState.Held).HeldEpc);

        var gate = new LocalAssignmentGate();
        gate.Begin(Guid.NewGuid(), RunnerId, ReaderId);
        using var stop = new CancellationTokenSource();
        var stopped = new FakeReader(new FakeClock(), Round.Empty(TimeSpan.FromMilliseconds(5)), Round.Empty(TimeSpan.FromMilliseconds(5)));
        try
        {
            await Ypd202ReaderControlLoop.RunAsync(
                _ => Task.FromResult<IYpd202Session>(stopped),
                new AlwaysOffline(),
                new RecordingSender(),
                ReaderId,
                TimeSpan.FromSeconds(15),
                Ypd202ReaderControlLoop.PollCadence,
                maxPolls: null,
                stop.Token,
                _ => { },
                allowCheckpointTiming: () => false,
                assignmentReport: report =>
                {
                    if (report.LastRound == AssignmentRoundKind.Empty)
                    {
                        gate.End();
                        stop.Cancel();
                    }
                },
                localAssignment: () => gate.Current);
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(1, stopped.InventoryCommands);
    }

    [Fact]
    public void Confirm_is_idempotent_and_conflict_keeps_the_old_mapping()
    {
        using var dir = new TempRoot();
        var store = new OfflineAssignmentStore(dir.Path);
        var first = store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, first.Outcome);
        Assert.Equal("Đã lưu trên máy.", first.Message);
        var again = store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When.AddMinutes(1));
        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, again.Outcome);
        Assert.Single(store.List(Url, OrganizerId, EventId));

        var otherBib = store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", OtherEpc, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.Conflict, otherBib.Outcome);
        Assert.Equal(Epc, store.List(Url, OrganizerId, EventId).Single().Epc);

        var otherRunner = store.Confirm(Url, OrganizerId, EventId, DistanceId, OtherRunner, "0022", "Binh", Epc, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.Conflict, otherRunner.Outcome);
        Assert.DoesNotContain(store.List(Url, OrganizerId, EventId), item => item.RegistrationId == OtherRunner);

        var otherEvent = store.Confirm(Url, OrganizerId, OtherEvent, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, otherEvent.Outcome);

        var text = File.ReadAllText(Directory.EnumerateFiles(AssignDir(dir.Path, EventId), "*.json").Single());
        using var json = JsonDocument.Parse(text);
        Assert.Equal(JsonValueKind.String, json.RootElement.GetProperty("bibNumber").ValueKind);
        Assert.Equal("0021", json.RootElement.GetProperty("bibNumber").GetString());
        Assert.DoesNotContain("ServiceKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Parallel_confirms_keep_one_epc_per_registration()
    {
        using var dir = new TempRoot();
        var store = new OfflineAssignmentStore(dir.Path);
        await Task.WhenAll(
            Task.Run(() => store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When)),
            Task.Run(() => store.Confirm(Url, OrganizerId, EventId, DistanceId, OtherRunner, "0022", "Binh", Epc, ReaderId, When)));
        var rows = store.List(Url, OrganizerId, EventId);
        Assert.Single(rows);
        Assert.Equal(Epc, rows[0].Epc);
    }

    [Fact]
    public void A_write_failure_and_a_roster_refresh_keep_the_saved_mapping()
    {
        using var dir = new TempRoot();
        var writes = 0;
        var store = new OfflineAssignmentStore(dir.Path, (path, contents) =>
        {
            writes++;
            if (writes > 1)
            {
                throw new UnauthorizedAccessException(path);
            }

            RaceDay.RfidGateway.Setup.GatewayConfigStore.SaveAtomic(path, contents);
        });
        Assert.Equal(OfflineAssignmentOutcome.SavedLocal, store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When).Outcome);
        var failed = store.Confirm(Url, OrganizerId, EventId, DistanceId, OtherRunner, "0022", "Binh", OtherEpc, ReaderId, When);
        Assert.Equal(OfflineAssignmentOutcome.WriteFailed, failed.Outcome);
        Assert.DoesNotContain("đã lưu", failed.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Epc, store.List(Url, OrganizerId, EventId).Single().Epc);

        var bibs = new OfflineBibStore(dir.Path);
        bibs.Commit(
            new OfflineDownloadScope(Url, OrganizerId, EventId, "Giải", null, DistanceId, "5K"),
            [new RegistrationItem { Id = RunnerId, EventId = EventId, DistanceId = DistanceId, Status = "confirmed", BibNumber = "0099", FullName = "Doi ten" }],
            When);
        Assert.Equal("0021", store.List(Url, OrganizerId, EventId).Single().BibNumber);
    }

    [Fact]
    public async Task A_local_map_blocks_only_that_epc_until_the_server_pair_matches()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        var assignments = new OfflineAssignmentStore(dir.Path);
        var scope = new OfflineTimingScope(Url, OrganizerId, EventId, DistanceId, CheckpointId, ReaderId);
        var saved = timing.Record(scope, Epc, When, TimestampSources.GatewayClock);
        timing.Record(scope, OtherEpc, When.AddSeconds(1), TimestampSources.GatewayClock);
        assignments.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When);
        var sent = new List<string>();
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                sent.Add(read.TagId);
                return Task.FromResult(new TimingReadAck("Accepted", read.ReadId, read.ReadId, Guid.NewGuid(), 1, EventId, CheckpointId, OtherRunner));
            },
            _ => null, When, CancellationToken.None);
        Assert.Equal([OtherEpc], sent);
        var waiting = timing.List(Url, OrganizerId, EventId).Single(item => item.Epc == Epc);
        Assert.Equal(saved.Lap!.ReadId, waiting.ReadId);
        Assert.Equal(When, waiting.ObservedAtUtc.Kind == DateTimeKind.Utc ? waiting.ObservedAtUtc : DateTime.SpecifyKind(waiting.ObservedAtUtc, DateTimeKind.Utc));
        Assert.Equal("0021", waiting.BibNumber);
        Assert.Equal("local", waiting.MapSource);
        Assert.Equal(OfflineTimingStatus.WaitingForMap, waiting.Status);

        assignments.NoteLookup(Url, OrganizerId, EventId, RunnerId, Epc, true, When);
        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When.AddMinutes(1));
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                sent.Add(read.TagId);
                return Task.FromResult(new TimingReadAck("Accepted", read.ReadId, read.ReadId, Guid.NewGuid(), 2, EventId, CheckpointId, RunnerId));
            },
            _ => "0021", When.AddMinutes(1), CancellationToken.None);
        var confirmed = timing.List(Url, OrganizerId, EventId).Single(item => item.Epc == Epc);
        Assert.Equal(saved.Lap.ReadId, confirmed.ReadId);
        Assert.Equal(OfflineTimingStatus.ServerConfirmed, confirmed.Status);
        Assert.Contains(sent, item => item == Epc);
    }

    [Fact]
    public void Server_lookup_distinguishes_the_same_pair_a_missing_pair_and_a_different_epc()
    {
        using var dir = new TempRoot();
        var store = new OfflineAssignmentStore(dir.Path);
        store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        store.NoteLookup(Url, OrganizerId, EventId, RunnerId, null, false, When);
        Assert.Equal(OfflineAssignmentStatus.SavedLocal, store.List(Url, OrganizerId, EventId).Single().Status);
        store.NoteLookup(Url, OrganizerId, EventId, RunnerId, OtherEpc, true, When);
        var conflict = store.List(Url, OrganizerId, EventId).Single();
        Assert.Equal(OfflineAssignmentStatus.Conflict, conflict.Status);
        Assert.Equal(Epc, conflict.Epc);
        Assert.Equal(OtherEpc, conflict.ServerEpc);
        store.NoteLookup(Url, OrganizerId, EventId, RunnerId, Epc, true, When);
        Assert.Equal(OfflineAssignmentStatus.ServerConfirmed, store.List(Url, OrganizerId, EventId).Single().Status);
        Assert.Equal(
            AssignmentSessionPolicy.ScanBusyMessage,
            OfflineAssignmentStore.RejectStart(true, Url, Url, null, EventId));
        Assert.NotNull(OfflineAssignmentStore.RejectStart(false, "https://other.example", Url, null, EventId));
        Assert.NotNull(OfflineAssignmentStore.RejectStart(false, Url, Url, OtherEvent, EventId));
    }

    private static Round Tag(string epc, DateTime when) =>
        new(new Ypd202InventoryResult([new Ypd202TagObservation(epc, 1, new DateTimeOffset(when))], "Confirmed", 1, "end"), TimeSpan.FromMilliseconds(5));

    private static string AssignDir(string root, Guid eventId)
    {
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var key));
        return Path.Combine(root, key, OrganizerId.ToString("D"), eventId.ToString("D"), "assignments");
    }

    private sealed class AlwaysOffline : IRfidCommandClient
    {
        public Task<RfidCommandPoll> PollAsync(string readerId, Guid? requestId, CancellationToken cancellationToken) =>
            Task.FromException<RfidCommandPoll>(new HttpRequestException("offline"));

        public Task PostObservationsAsync(Guid requestId, string readerId, IReadOnlyList<RfidObservedTag> tags, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-assign-" + Guid.NewGuid().ToString("N"));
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
