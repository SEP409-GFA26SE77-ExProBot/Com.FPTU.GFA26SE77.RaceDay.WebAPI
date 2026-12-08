using System.Net;
using System.Net.Http;
using System.Text;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineAssignmentSyncTests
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
    public async Task A_replay_after_the_json_was_not_updated_confirms_the_same_pair()
    {
        using var dir = new TempRoot();
        var first = new OfflineAssignmentStore(dir.Path);
        first.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        var assignmentId = Guid.Parse("99999999-9999-4999-8999-999999999999");
        var reopened = new OfflineAssignmentStore(dir.Path);
        Assert.Equal(OfflineAssignmentStatus.SavedLocal, reopened.List(Url, OrganizerId, EventId).Single().Status);

        var calls = 0;
        var result = await OfflineAssignmentSync.PushAsync(
            reopened,
            Url,
            OrganizerId,
            EventId,
            (_, _) =>
            {
                calls++;
                return Task.FromResult(ApiCall<SyncedAssignmentItem>.Ok(Pair(assignmentId, RunnerId, Epc, created: false)));
            },
            progress: null,
            CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Equal(1, result.Confirmed);
        Assert.Equal(0, result.Conflicts);
        Assert.Equal(0, result.Waiting);
        var saved = new OfflineAssignmentStore(dir.Path).List(Url, OrganizerId, EventId).Single();
        Assert.Equal(OfflineAssignmentStatus.ServerConfirmed, saved.Status);
        Assert.Equal("0021", saved.BibNumber);
        Assert.Equal(Epc, saved.Epc);
    }

    [Fact]
    public async Task One_conflict_does_not_release_that_epc_and_the_other_pair_can_send()
    {
        using var dir = new TempRoot();
        var assignments = new OfflineAssignmentStore(dir.Path);
        var timing = new OfflineTimingStore(dir.Path);
        var scope = new OfflineTimingScope(Url, OrganizerId, EventId, DistanceId, CheckpointId, ReaderId);
        var valid = timing.Record(scope, Epc, When, TimestampSources.GatewayClock);
        var blocked = timing.Record(scope, OtherEpc, When.AddSeconds(2), TimestampSources.GatewayClock);
        assignments.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        assignments.Confirm(Url, OrganizerId, EventId, DistanceId, OtherRunner, "0022", "Binh", OtherEpc, ReaderId, When);
        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When);

        var sentBefore = new List<string>();
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                sentBefore.Add(read.TagId);
                return Task.FromResult(Ack(read, "Accepted"));
            },
            _ => null, When, CancellationToken.None);
        Assert.Empty(sentBefore);

        var result = await OfflineAssignmentSync.PushAsync(
            assignments, Url, OrganizerId, EventId,
            (row, _) => Task.FromResult(row.RegistrationId == OtherRunner
                ? ApiCall<SyncedAssignmentItem>.Fail(new OrganizerFailure(OrganizerFailureKind.Conflict, "EPC đã được gán cho đăng ký khác trong giải này."))
                : ApiCall<SyncedAssignmentItem>.Ok(Pair(Guid.NewGuid(), row.RegistrationId, row.Epc, created: true))),
            null,
            CancellationToken.None);
        Assert.Equal(1, result.Confirmed);
        Assert.Equal(1, result.Conflicts);
        Assert.Equal(0, result.Waiting);

        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When.AddMinutes(1));
        var sent = new List<TimingRead>();
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                sent.Add(read);
                return Task.FromResult(Ack(read, "Accepted"));
            },
            _ => "0021", When.AddMinutes(1), CancellationToken.None);

        var only = Assert.Single(sent);
        Assert.Equal(valid.Lap!.ReadId, only.ReadId);
        Assert.Equal(Epc, only.TagId);
        Assert.Equal(When, Specify(only.ObservedAtUtc));
        var held = timing.List(Url, OrganizerId, EventId).Single(item => item.Epc == OtherEpc);
        Assert.Equal(blocked.Lap!.ReadId, held.ReadId);
        Assert.Equal(When.AddSeconds(2), Specify(held.ObservedAtUtc));
        Assert.NotEqual(OfflineTimingStatus.ServerConfirmed, held.Status);
        Assert.Equal(OfflineAssignmentStatus.Conflict, assignments.List(Url, OrganizerId, EventId).Single(item => item.RegistrationId == OtherRunner).Status);
        Assert.Equal(OtherEpc, assignments.List(Url, OrganizerId, EventId).Single(item => item.RegistrationId == OtherRunner).Epc);
    }

    [Fact]
    public async Task Offline_then_checkpoint_then_sync_stores_one_assignment_and_one_timing_read()
    {
        using var dir = new TempRoot();
        var assignments = new OfflineAssignmentStore(dir.Path);
        var timing = new OfflineTimingStore(dir.Path);
        var scope = new OfflineTimingScope(Url, OrganizerId, EventId, DistanceId, CheckpointId, ReaderId);
        assignments.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        var lap = timing.Record(scope, Epc, When, TimestampSources.GatewayClock);
        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When);
        Assert.Equal(OfflineTimingStatus.WaitingForMap, timing.List(Url, OrganizerId, EventId).Single().Status);

        var serverAssignments = new List<SyncedAssignmentItem>();
        var serverTiming = new Dictionary<Guid, TimingRead>();
        var progress = new List<OfflineSyncProgress>();
        var result = await OfflineAssignmentSync.PushAsync(
            assignments, Url, OrganizerId, EventId,
            (row, _) =>
            {
                var created = serverAssignments.All(item => item.RegistrationId != row.RegistrationId);
                var saved = Pair(
                    created ? Guid.NewGuid() : serverAssignments.Single(item => item.RegistrationId == row.RegistrationId).AssignmentId,
                    row.RegistrationId,
                    row.Epc,
                    created);
                if (created)
                {
                    serverAssignments.Add(saved);
                }

                return Task.FromResult(ApiCall<SyncedAssignmentItem>.Ok(saved));
            },
            new SyncProgress(progress),
            CancellationToken.None);
        OfflineAssignmentTiming.Annotate(timing, assignments, scope, When.AddMinutes(1));
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                var outcome = serverTiming.ContainsKey(read.ReadId) ? "Duplicate" : "Accepted";
                serverTiming[read.ReadId] = read;
                return Task.FromResult(Ack(read, outcome));
            },
            _ => "0021", When.AddMinutes(1), CancellationToken.None);

        Assert.Equal(1, result.Confirmed);
        Assert.Equal("0021", Assert.Single(progress).BibNumber);
        Assert.Single(serverAssignments);
        var stored = Assert.Single(serverTiming);
        Assert.Equal(lap.Lap!.ReadId, stored.Key);
        Assert.Equal(Epc, stored.Value.TagId);
        Assert.Equal(CheckpointId, scope.CheckpointId);
        Assert.Equal(When, Specify(stored.Value.ObservedAtUtc));

        await OfflineAssignmentSync.PushAsync(
            assignments, Url, OrganizerId, EventId,
            (row, _) => Task.FromResult(ApiCall<SyncedAssignmentItem>.Ok(Pair(serverAssignments[0].AssignmentId, row.RegistrationId, row.Epc, created: false))),
            null,
            CancellationToken.None);
        await OfflineTimingSync.SendAsync(
            timing, scope, CheckpointId,
            (read, _) =>
            {
                var outcome = serverTiming.ContainsKey(read.ReadId) ? "Duplicate" : "Accepted";
                serverTiming[read.ReadId] = read;
                return Task.FromResult(Ack(read, outcome));
            },
            _ => "0021", When.AddMinutes(2), CancellationToken.None);
        Assert.Single(serverAssignments);
        Assert.Single(serverTiming);
        Assert.Equal(OfflineTimingStatus.ServerConfirmed, timing.List(Url, OrganizerId, EventId).Single().Status);
    }

    [Fact]
    public async Task A_lost_session_or_a_dropped_network_leaves_the_pair_waiting()
    {
        using var dir = new TempRoot();
        var store = new OfflineAssignmentStore(dir.Path);
        store.Confirm(Url, OrganizerId, EventId, DistanceId, RunnerId, "0021", "An", Epc, ReaderId, When);
        store.Confirm(Url, OrganizerId, OtherEvent, DistanceId, OtherRunner, "0022", "Binh", OtherEpc, ReaderId, When);

        var expired = await OfflineAssignmentSync.PushAsync(
            store, Url, OrganizerId, EventId,
            (_, _) => Task.FromResult(ApiCall<SyncedAssignmentItem>.Fail(
                new OrganizerFailure(OrganizerFailureKind.SessionExpired, "Phiên đăng nhập đã hết. Hãy đăng nhập lại."))),
            null,
            CancellationToken.None);
        Assert.True(expired.SessionExpired);
        Assert.Contains("đăng nhập lại", expired.Message);
        Assert.Equal(OfflineAssignmentStatus.SavedLocal, store.List(Url, OrganizerId, EventId).Single().Status);

        var offline = await OfflineAssignmentSync.PushAsync(
            store, Url, OrganizerId, EventId,
            (_, _) => Task.FromResult(ApiCall<SyncedAssignmentItem>.Fail(
                new OrganizerFailure(OrganizerFailureKind.Offline, "Mất kết nối tới RaceDay."))),
            null,
            CancellationToken.None);
        Assert.Equal(1, offline.Waiting);
        Assert.Equal(OfflineAssignmentStatus.SavedLocal, store.List(Url, OrganizerId, EventId).Single().Status);
        Assert.Equal(OfflineAssignmentStatus.SavedLocal, store.List(Url, OrganizerId, OtherEvent).Single().Status);
    }

    [Fact]
    public async Task Put_uses_the_user_token_and_keeps_a_timeout_as_offline()
    {
        var seen = new List<HttpRequestMessage>();
        var client = new OrganizerApiClient(new ScriptedHandler(request =>
        {
            seen.Add(Clone(request));
            var body = """
                {"assignmentId":"99999999-9999-4999-8999-999999999999","eventId":"11111111-1111-1111-1111-111111111111","registrationId":"66666666-6666-6666-6666-666666666666","tagScheme":"EPC","tagId":"E20000112233445566778899","created":true}
                """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }));
        var saved = await client.SyncAssignmentAsync(Url, "user-token", EventId, RunnerId, Epc, CancellationToken.None);
        Assert.True(saved.Succeeded);
        Assert.True(saved.Value!.Created);
        Assert.Equal(EventId, saved.Value.EventId);
        Assert.Equal(RunnerId, saved.Value.RegistrationId);
        var request = Assert.Single(seen);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
        Assert.Equal("user-token", request.Headers.Authorization?.Parameter);
        Assert.DoesNotContain(request.Headers, header => header.Key.Contains("Service", StringComparison.OrdinalIgnoreCase));
        var payload = await request.Content!.ReadAsStringAsync();
        Assert.Contains("\"tagId\":\"E20000112233445566778899\"", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("requestId", payload, StringComparison.OrdinalIgnoreCase);

        var slow = new OrganizerApiClient(new ScriptedHandler(_ => throw new TaskCanceledException("timeout")));
        var failed = await slow.SyncAssignmentAsync(Url, "user-token", EventId, RunnerId, Epc, CancellationToken.None);
        Assert.Equal(OrganizerFailureKind.Offline, failed.Failure.Kind);
    }

    private static SyncedAssignmentItem Pair(Guid assignmentId, Guid registrationId, string epc, bool created) =>
        new()
        {
            AssignmentId = assignmentId,
            EventId = EventId,
            RegistrationId = registrationId,
            TagScheme = "EPC",
            TagId = epc,
            Created = created
        };

    private static TimingReadAck Ack(TimingRead read, string outcome) =>
        new(outcome, read.ReadId, read.ReadId, Guid.NewGuid(), 1, EventId, CheckpointId, RunnerId);

    private static DateTime Specify(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static HttpRequestMessage Clone(HttpRequestMessage request)
    {
        var copy = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers)
        {
            copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (request.Content is not null)
        {
            var body = request.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            copy.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        return copy;
    }

    private sealed class SyncProgress(List<OfflineSyncProgress> steps) : IProgress<OfflineSyncProgress>
    {
        public void Report(OfflineSyncProgress value) => steps.Add(value);
    }

    private sealed class ScriptedHandler(Func<HttpRequestMessage, HttpResponseMessage> next) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(next(request));
    }

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-sync-" + Guid.NewGuid().ToString("N"));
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
