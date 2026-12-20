using System.Net;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.WinForms;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffQueueCheckTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventX = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid EventY = Guid.Parse("99999999-9999-9999-9999-999999999999");
    private static readonly Guid DistanceId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CheckpointX = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid CheckpointY = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Login_blocks_event_x_when_readers_return_staff_forbidden(bool legacyMarker)
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var user = Guid.NewGuid();
            var start = Scope(user, EventX, CheckpointX, "rd-reader");
            var otherEvent = Scope(user, EventY, CheckpointY, "rd-y");
            var someoneElse = Scope(Guid.NewGuid(), EventX, CheckpointX, "rd-reader");
            var locked = queue.TryAppend(start, "START", Now.AddMinutes(-5));
            queue.TryAppend(otherEvent, "KEEP", Now.AddMinutes(-4));
            queue.TryAppend(someoneElse, "OTHER", Now.AddMinutes(-3));
            if (legacyMarker)
            {
                WriteLegacyGrant(root, start);
            }
            else
            {
                queue.RememberGrant(start);
            }

            queue.RememberGrant(otherEvent);
            var counts = new Counts();
            using var form = FormFor(queue, user, otherEvent, counts, ReadersOfX.StaffForbidden);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Blocked, queue.List(start).Single().Status);
            Assert.Equal(locked.Lap!.ReadId, queue.List(start).Single().ReadId);
            Assert.Equal(locked.Lap.ObservedAtUtc, queue.List(start).Single().ObservedAtUtc);
            Assert.Equal(StaffLapStatus.Pending, queue.List(otherEvent).Single().Status);
            Assert.Equal(StaffLapStatus.Pending, queue.List(someoneElse).Single().Status);
            Assert.Contains("Trạm Y", form.ListedEvents(), StringComparison.Ordinal);
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
            Assert.Equal(0, counts.Inventory);

            var reloaded = new StaffTimingQueue(root);
            var renewedPosts = new Dictionary<Guid, int>();
            using var api = new StaffApiClient("http://127.0.0.1:9", new QueueHandler(request =>
            {
                if (request.RequestUri!.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal))
                {
                    using var document = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
                    var readId = document.RootElement.GetProperty("readId").GetGuid();
                    renewedPosts[readId] = renewedPosts.GetValueOrDefault(readId) + 1;
                    return Task.FromResult(Json(HttpStatusCode.OK, Accepted(readId, EventX, CheckpointX)));
                }

                return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
            }));
            var renewed = Ready(api, reloaded, user, start);
            Assert.False(renewed.State.Blocked);
            renewed.FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.Equal(0, renewedPosts.GetValueOrDefault(locked.Lap.ReadId));
            var fresh = reloaded.TryAppend(start, "FRESH", Now);
            renewed.FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.Equal(0, renewedPosts.GetValueOrDefault(locked.Lap.ReadId));
            Assert.Equal(1, renewedPosts.GetValueOrDefault(fresh.Lap!.ReadId));
        });
    }

    [Fact]
    public void Login_blocks_event_x_when_the_assignment_list_is_empty()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var start = Scope(user, EventX, CheckpointX, "rd-reader");
            queue.TryAppend(start, "START", Now);
            queue.RememberGrant(start);
            var counts = new Counts();
            using var form = FormFor(queue, user, null, counts, ReadersOfX.StaffForbidden);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Blocked, queue.List(start).Single().Status);
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
            Assert.Equal("", form.ListedEvents());
        });
    }

    [Theory]
    [InlineData(ReadersOfX.Unauthorized)]
    [InlineData(ReadersOfX.Timeout)]
    [InlineData(ReadersOfX.TooMany)]
    [InlineData(ReadersOfX.Unavailable)]
    [InlineData(ReadersOfX.Transport)]
    [InlineData(ReadersOfX.ForbiddenWithoutCode)]
    [InlineData(ReadersOfX.ForbiddenOtherCode)]
    public void Login_does_not_block_event_x_when_removal_is_not_confirmed(ReadersOfX readers)
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var start = Scope(user, EventX, CheckpointX, "rd-reader");
            queue.TryAppend(start, "START", Now);
            queue.RememberGrant(start);
            var counts = new Counts();
            using var form = FormFor(queue, user, null, counts, readers);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Pending, queue.List(start).Single().Status);
            Assert.Equal(0, counts.Posts);
        });
    }

    [Fact]
    public void Repeated_directory_faults_keep_the_first_read()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid(), EventX, CheckpointX, "rd-reader");
        var other = scope with { ReaderId = "other-reader" };
        queue.DirectoryFault = new IOException("lần một");
        var first = queue.TryAppend(scope, "EPC", Now.AddMinutes(-2));
        queue.DirectoryFault = new IOException("lần hai");
        var second = queue.TryAppend(scope, "EPC", Now);
        Assert.Equal(first.Lap!.ReadId, second.Lap!.ReadId);
        Assert.Equal(first.Lap.ObservedAtUtc, second.Lap.ObservedAtUtc);
        queue.DirectoryFault = new IOException("trạm khác");
        var elsewhere = queue.TryAppend(other, "EPC", Now);
        Assert.NotEqual(first.Lap.ReadId, elsewhere.Lap!.ReadId);
        Assert.Equal(2, queue.PersistRecoverable());
        var stored = Assert.Single(queue.List(scope));
        Assert.Equal(first.Lap.ReadId, stored.ReadId);
        Assert.Equal(first.Lap.ObservedAtUtc, stored.ObservedAtUtc);
        Assert.Single(LapFiles(queue, scope));
        Assert.Single(LapFiles(queue, other));
    }

    [Fact]
    public void A_directory_fault_after_a_failed_write_keeps_a_blocked_read()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid(), EventX, CheckpointX, "rd-reader");
        queue.FailNextWrites = 1;
        var first = queue.TryAppend(scope, "EPC", Now.AddMinutes(-3));
        first.Lap!.Status = StaffLapStatus.Blocked;
        queue.DirectoryFault = new IOException("thư mục");
        var second = queue.TryAppend(scope, "EPC", Now);
        Assert.Equal(first.Lap.ReadId, second.Lap!.ReadId);
        Assert.Equal(first.Lap.ObservedAtUtc, second.Lap.ObservedAtUtc);
        Assert.Equal(StaffLapStatus.Blocked, second.Lap.Status);
        Assert.Equal(1, queue.PersistRecoverable());
        var stored = Assert.Single(queue.List(scope));
        Assert.Equal(StaffLapStatus.Blocked, stored.Status);
        Assert.Equal(first.Lap.ReadId, stored.ReadId);
    }

    [Fact]
    public void A_directory_fault_does_not_hide_the_lap_already_on_disk()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid(), EventX, CheckpointX, "rd-reader");
        var first = queue.TryAppend(scope, "EPC", Now.AddMinutes(-4));
        Assert.True(first.Created);
        queue.DirectoryFault = new IOException("thư mục");
        var during = queue.TryAppend(scope, "EPC", Now);
        Assert.Equal(first.Lap!.ReadId, during.Lap!.ReadId);
        Assert.Equal(first.Lap.ObservedAtUtc, during.Lap.ObservedAtUtc);
        var after = queue.TryAppend(scope, "EPC", Now.AddMinutes(1));
        Assert.Equal(first.Lap.ReadId, after.Lap!.ReadId);
        Assert.Equal(first.Lap.ObservedAtUtc, after.Lap.ObservedAtUtc);
        Assert.Single(LapFiles(queue, scope));
    }

    [Fact]
    public void Closing_warns_when_the_block_status_alone_could_not_be_saved()
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var user = Guid.NewGuid();
            var scope = Scope(user, EventX, CheckpointX, "rd-reader");
            var saved = queue.TryAppend(scope, "DISK", Now);
            Assert.True(saved.Created);
            var posts = new Dictionary<Guid, int>();
            using var api = new StaffApiClient("http://127.0.0.1:9", TimingHandler(posts, EventX, CheckpointX));
            var controller = Ready(api, queue, user, scope);
            queue.FailNextWrites = 30;
            queue.HoldWriteFault = new IOException("không ghi được block-holds");
            controller.ObserveRemote(StaffCallKind.Forbidden, "bất kỳ câu nào", true);
            Assert.NotNull(queue.HoldWriteFault);
            Assert.True(queue.FailNextWrites < 30);
            var lapFile = Path.Combine(queue.DirectoryFor(scope), saved.Lap!.ReadId.ToString("D") + ".json");
            var holdFile = Path.Combine(queue.DirectoryFor(scope), "block-holds.json");
            Assert.Contains("Pending", File.ReadAllText(lapFile), StringComparison.Ordinal);
            Assert.False(File.Exists(holdFile));
            string? warning = null;
            using var form = new StaffMainForm(
                new OrganizerApiClient(new QueueHandler(_ => Task.FromResult(Json(HttpStatusCode.OK, "{}")))),
                api,
                queue,
                new ManualTime { Utc = Now },
                (_, _, _) => Task.FromResult<IReadOnlyList<StaffObservedTag>>([]));
            form.ConfirmClose = message =>
            {
                warning = message;
                return false;
            };
            var closed = form.ShutdownForTests().GetAwaiter().GetResult();
            Assert.False(closed);
            Assert.NotNull(warning);
            Assert.Contains("mất điện", warning, StringComparison.OrdinalIgnoreCase);
            queue.FailNextWrites = 0;
            queue.HoldWriteFault = null;
            form.PersistLocalForTests();
            var reloaded = new StaffTimingQueue(root);
            Assert.Equal(StaffLapStatus.Blocked, reloaded.List(scope).Single().Status);
            var renewed = Ready(api, reloaded, user, scope);
            renewed.FlushAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.Equal(0, posts.GetValueOrDefault(saved.Lap.ReadId));
        });
    }

    [Fact]
    public void An_unreadable_block_file_is_not_deleted()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid(), EventX, CheckpointX, "rd-reader");
        queue.TryAppend(scope, "DISK", Now);
        var holdFile = Path.Combine(queue.DirectoryFor(scope), "block-holds.json");
        var body = "[\"" + Guid.NewGuid().ToString("D") + "\"]";
        File.WriteAllText(holdFile, body);
        using (new FileStream(holdFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            queue.List(scope);
        }

        queue.PersistRecoverable();
        Assert.Equal(body, File.ReadAllText(holdFile));
    }

    private static StaffMainForm FormFor(
        StaffTimingQueue queue,
        Guid user,
        StaffQueueScope? shown,
        Counts counts,
        ReadersOfX readersOfX)
    {
        var token = Token();
        var login = new OrganizerApiClient(new QueueHandler(_ =>
            Task.FromResult(Json(HttpStatusCode.OK, "{\"userId\":\"" + user.ToString("D") + "\",\"accessToken\":\"" + token + "\"}"))));
        var api = new StaffApiClient("http://127.0.0.1:9", new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("timing-reads", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref counts.Posts);
            }

            if (path.Contains("/sessions", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                Interlocked.Increment(ref counts.Sessions);
            }

            if (path.EndsWith("/assignments", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, shown is null ? "[]" : AssignmentJson(shown)));
            }

            if (path.Contains("/readers", StringComparison.Ordinal))
            {
                var query = request.RequestUri.Query;
                if (query.Contains(EventX.ToString("D"), StringComparison.OrdinalIgnoreCase))
                {
                    return ReadersResponse(readersOfX);
                }

                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson(EventY, CheckpointY, "rd-y", "Trạm Y")));
            }

            return Task.FromResult(Json(HttpStatusCode.NotFound, """{"error":"không"}"""));
        }));
        var form = new StaffMainForm(
            login,
            api,
            queue,
            new ManualTime { Utc = Now },
            (_, _, _) =>
            {
                Interlocked.Increment(ref counts.Inventory);
                return Task.FromResult<IReadOnlyList<StaffObservedTag>>([]);
            });
        form.SetCredentialsForTests("staff-a", "local-test");
        return form;
    }

    private static Task<HttpResponseMessage> ReadersResponse(ReadersOfX kind)
        => kind switch
        {
            ReadersOfX.StaffForbidden => Task.FromResult(Json(
                HttpStatusCode.Forbidden,
                """{"error":"văn bản này không được dùng để quyết định","code":"staff-forbidden"}""")),
            ReadersOfX.ForbiddenWithoutCode => Task.FromResult(Json(
                HttpStatusCode.Forbidden,
                """{"error":"Không có đúng một phân công checkpoint cho giải này."}""")),
            ReadersOfX.ForbiddenOtherCode => Task.FromResult(Json(
                HttpStatusCode.Forbidden,
                """{"error":"Không có đúng một phân công checkpoint cho giải này.","code":"other"}""")),
            ReadersOfX.Unauthorized => Task.FromResult(Json(HttpStatusCode.Unauthorized, """{"error":"hết phiên"}""")),
            ReadersOfX.Timeout => Task.FromResult(Json(HttpStatusCode.RequestTimeout, """{"error":"chậm"}""")),
            ReadersOfX.TooMany => Task.FromResult(Json(HttpStatusCode.TooManyRequests, """{"error":"nhiều"}""")),
            ReadersOfX.Unavailable => Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, """{"error":"tạm"}""")),
            ReadersOfX.Transport => throw new TaskCanceledException("mất phản hồi"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

    private static QueueHandler TimingHandler(Dictionary<Guid, int> posts, Guid eventId, Guid checkpointId)
        => new(request =>
        {
            if (!request.RequestUri!.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
            }

            using var document = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            var readId = document.RootElement.GetProperty("readId").GetGuid();
            posts[readId] = posts.GetValueOrDefault(readId) + 1;
            return Task.FromResult(Json(HttpStatusCode.OK, Accepted(readId, eventId, checkpointId)));
        });

    private static string Accepted(Guid readId, Guid eventId, Guid checkpointId)
        => "{\"outcome\":\"Accepted\",\"readId\":\"" + readId.ToString("D") + "\",\"eventId\":\"" + eventId.ToString("D") + "\",\"checkpointId\":\"" + checkpointId.ToString("D") + "\"}";

    private static string AssignmentJson(StaffQueueScope scope)
        => "[{"
           + "\"memberId\":\"" + Guid.NewGuid().ToString("D") + "\","
           + "\"eventId\":\"" + scope.EventId.ToString("D") + "\","
           + "\"distanceId\":\"" + scope.DistanceId.ToString("D") + "\","
           + "\"checkpointId\":\"" + scope.CheckpointId.ToString("D") + "\","
           + "\"externalId\":null,\"stationId\":\"Y\","
           + "\"eventName\":\"Giải Y\",\"checkpointName\":\"Trạm Y\""
           + "}]";

    private static string ReaderJson(Guid eventId, Guid checkpointId, string readerId, string checkpointName)
        => "[{\"readerId\":\"" + readerId + "\",\"eventId\":\"" + eventId.ToString("D")
           + "\",\"distanceId\":\"" + DistanceId.ToString("D") + "\",\"checkpointId\":\"" + checkpointId.ToString("D")
           + "\",\"stationId\":\"Y\",\"eventName\":\"Giải Y\",\"checkpointName\":\"" + checkpointName + "\"}]";

    private static void WriteLegacyGrant(string root, StaffQueueScope scope)
    {
        File.WriteAllText(
            Path.Combine(root, "staff-grant.json"),
            JsonSerializer.Serialize(scope, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    private static IEnumerable<string> LapFiles(StaffTimingQueue queue, StaffQueueScope scope)
        => Directory.Exists(queue.DirectoryFor(scope))
            ? Directory.EnumerateFiles(queue.DirectoryFor(scope), "*.json")
                .Where(path => Guid.TryParse(Path.GetFileNameWithoutExtension(path), out _))
            : [];

    private static string Token()
    {
        var json = "{\"exp\":" + new DateTimeOffset(Now.AddHours(2)).ToUnixTimeSeconds().ToString() + "}";
        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return "e30." + payload + ".x";
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            throw error;
        }
    }

    private static StaffWorkstationController Ready(StaffApiClient api, StaffTimingQueue queue, Guid user, StaffQueueScope scope)
    {
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.SessionOpen = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.CollectUntilUtc = Now.AddMinutes(10);
        controller.State.BoundScope = scope;
        return controller;
    }

    private static StaffQueueScope Scope(Guid user, Guid eventId, Guid checkpointId, string readerId)
        => new("http://127.0.0.1:9", user, eventId, DistanceId, checkpointId, readerId);

    private static string Temp()
    {
        var path = Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public enum ReadersOfX
    {
        StaffForbidden,
        ForbiddenWithoutCode,
        ForbiddenOtherCode,
        Unauthorized,
        Timeout,
        TooMany,
        Unavailable,
        Transport
    }

    private sealed class Counts
    {
        public int Posts;
        public int Sessions;
        public int Inventory;
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class QueueHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public QueueHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
            : this((request, _) => send(request))
        {
        }

        public QueueHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _send(request, cancellationToken);
    }
}
