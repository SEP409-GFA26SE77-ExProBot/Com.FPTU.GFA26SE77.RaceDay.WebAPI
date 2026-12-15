using System.Net;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.WinForms;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffQueueRevocationTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid DistanceId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CheckpointId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public async Task Timeline_denial_blocks_ram_laps_and_a_new_session_posts_nothing()
    {
        await AssertRevocationPersists(denyByDelete: false);
    }

    [Fact]
    public async Task Delete_denial_blocks_ram_laps_and_a_new_session_posts_nothing()
    {
        await AssertRevocationPersists(denyByDelete: true);
    }

    [Fact]
    public async Task Unauthorized_or_transport_failure_does_not_block_a_ram_lap()
    {
        var root = Temp();
        var queue = new StaffTimingQueue(root);
        var posts = 0;
        var handler = new QueueHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref posts);
            }

            return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user);
        var scope = controller.State.BoundScope!;
        queue.FailNextWrites = 1;
        var ram = queue.TryAppend(scope, "RAM", Now.AddMinutes(-3));
        controller.ObserveRemote(StaffCallKind.Unauthorized, "Phiên Staff không còn trên máy chủ.", true);
        controller.ObserveRemote(StaffCallKind.Offline, "Mất kết nối tới RaceDay.", true);
        queue.FailNextWrites = 0;
        await controller.MaintainOnceAsync(CancellationToken.None);
        var stored = Assert.Single(queue.List(scope));
        Assert.Equal(ram.Lap!.ReadId, stored.ReadId);
        Assert.Equal(ram.Lap.ObservedAtUtc, stored.ObservedAtUtc);
        Assert.Equal(StaffLapStatus.Pending, stored.Status);
        Assert.False(queue.IsSendSuppressed(stored.ReadId));
        var again = Ready(api, new StaffTimingQueue(root), user);
        Assert.False(again.State.Blocked);
        await again.FlushAsync(CancellationToken.None);
        Assert.Equal(1, posts);
    }

    [Fact]
    public void A_second_grant_keeps_the_legacy_file_and_writes_its_own_marker()
    {
        var root = Temp();
        var queue = new StaffTimingQueue(root);
        var user = Guid.NewGuid();
        var start = Scope(user);
        var cp = start with { CheckpointId = Guid.NewGuid(), ReaderId = "cp-reader" };
        WriteLegacyGrant(root, start);
        queue.RememberGrant(cp);
        var legacy = File.ReadAllText(Path.Combine(root, "staff-grant.json"));
        Assert.Contains(start.CheckpointId.ToString(), legacy, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(cp.CheckpointId.ToString(), legacy, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(queue.DirectoryFor(cp), "staff-grant.json")));
    }

    [Fact]
    public void Login_blocks_a_missing_checkpoint_from_the_legacy_marker_without_opening_a_session()
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var user = Guid.NewGuid();
            var start = Scope(user);
            var otherUser = start with { UserId = Guid.NewGuid(), CheckpointId = Guid.NewGuid(), ReaderId = "other-reader" };
            var ram = RememberRam(queue, start, "START");
            queue.TryAppend(otherUser, "OTHER", Now);
            WriteLegacyGrant(root, start);
            var moved = start with { CheckpointId = Guid.NewGuid(), ReaderId = "new-reader" };
            var counts = new Counts();
            using var form = FormFor(queue, user, moved, moved.ReaderId, counts, HttpStatusCode.OK);
            form.LoginForTests().GetAwaiter().GetResult();
            queue.FailNextWrites = 0;
            queue.RetryUnpersisted();
            var stored = Assert.Single(queue.List(start));
            Assert.Equal(StaffLapStatus.Blocked, stored.Status);
            Assert.Equal(ram.ReadId, stored.ReadId);
            Assert.Equal(ram.ObservedAtUtc, stored.ObservedAtUtc);
            Assert.Equal(StaffLapStatus.Pending, queue.List(otherUser).Single().Status);
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
            Assert.Equal(0, counts.Inventory);
            Assert.True(File.Exists(Path.Combine(root, "staff-grant.json")));
        });
    }

    [Fact]
    public void Login_blocks_a_replaced_reader_without_moving_the_backlog()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var start = Scope(user);
            var lap = queue.TryAppend(start, "START", Now);
            queue.RememberGrant(start);
            var counts = new Counts();
            using var form = FormFor(queue, user, start, "replacement-reader", counts, HttpStatusCode.OK);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Blocked, queue.List(start).Single().Status);
            Assert.Equal(lap.Lap!.ReadId, queue.List(start).Single().ReadId);
            Assert.False(Directory.Exists(queue.DirectoryFor(start with { ReaderId = "replacement-reader" })));
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
            Assert.Equal(0, counts.Inventory);
        });
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public void Login_does_not_block_when_the_reader_list_cannot_be_verified(HttpStatusCode status)
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var start = Scope(user);
            queue.TryAppend(start, "START", Now);
            queue.RememberGrant(start);
            var counts = new Counts();
            using var form = FormFor(queue, user, start, "replacement-reader", counts, status);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Pending, queue.List(start).Single().Status);
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
        });
    }

    [Fact]
    public void An_incomplete_legacy_marker_is_kept_and_does_not_block()
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var user = Guid.NewGuid();
            var start = Scope(user);
            queue.TryAppend(start, "START", Now);
            File.WriteAllText(
                Path.Combine(root, "staff-grant.json"),
                "{\"baseUrl\":\"http://127.0.0.1:9\",\"userId\":\"" + user.ToString("D") + "\",\"readerId\":\"\"}");
            var counts = new Counts();
            var moved = start with { CheckpointId = Guid.NewGuid(), ReaderId = "new-reader" };
            using var form = FormFor(queue, user, moved, moved.ReaderId, counts, HttpStatusCode.OK);
            form.LoginForTests().GetAwaiter().GetResult();
            Assert.Equal(StaffLapStatus.Pending, queue.List(start).Single().Status);
            Assert.True(File.Exists(Path.Combine(root, "staff-grant.json")));
            Assert.Equal(0, counts.Posts);
        });
    }

    [Fact]
    public async Task Grant_write_failure_releases_the_session_and_does_not_scan()
    {
        var releases = 0;
        var handler = new QueueHandler(request =>
        {
            if (request.Method == HttpMethod.Delete)
            {
                Interlocked.Increment(ref releases);
                return Task.FromResult(Json(HttpStatusCode.NoContent, ""));
            }

            if (request.Method == HttpMethod.Post)
            {
                return Task.FromResult(Json(HttpStatusCode.OK, SessionJson()));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, OneReaderJson()));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        queue.GrantWriteFault = new IOException("đĩa đầy");
        var controller = LoggedIn(api, queue);
        var opened = await controller.OpenAsync(CancellationToken.None);
        Assert.False(opened.Succeeded);
        Assert.Contains("đã được nhả", opened.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, releases);
        Assert.False(controller.State.SessionOpen);
        Assert.Null(controller.State.BoundScope);
        Assert.Equal(0, controller.InventoryCalls);
    }

    [Fact]
    public async Task Grant_write_failure_warns_when_the_session_cannot_be_released()
    {
        var handler = new QueueHandler(request =>
        {
            if (request.Method == HttpMethod.Delete)
            {
                return Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, """{"error":"tạm"}"""));
            }

            if (request.Method == HttpMethod.Post)
            {
                return Task.FromResult(Json(HttpStatusCode.OK, SessionJson()));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, OneReaderJson()));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        queue.GrantWriteFault = new UnauthorizedAccessException("không có quyền ghi");
        var controller = LoggedIn(api, queue);
        var opened = await controller.OpenAsync(CancellationToken.None);
        Assert.Contains("chưa nhả", opened.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(controller.State.SessionOpen);
        Assert.Equal(0, controller.InventoryCalls);
    }

    [Fact]
    public async Task Close_uses_the_three_second_limit_and_a_late_denial_keeps_the_new_session()
    {
        var seen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler((request, token) =>
        {
            if (request.Method != HttpMethod.Delete)
            {
                return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
            }

            seen.TrySetResult();
            return release.Task.WaitAsync(token);
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user);
        var oldScope = controller.State.BoundScope!;
        queue.TryAppend(oldScope, "OLD", Now);
        var closing = controller.CloseAsync(StaffWorkstationController.CloseTimeout);
        await seen.Task;
        var armed = await controller.ArmAsync(CancellationToken.None);
        Assert.False(armed.Succeeded);
        var opened = await controller.OpenAsync(CancellationToken.None);
        Assert.False(opened.Succeeded);
        var fresh = oldScope with { ReaderId = "fresh-reader" };
        var newId = Guid.NewGuid();
        controller.State.SessionId = newId;
        controller.State.SessionOpen = true;
        controller.State.SessionSecret = "next";
        controller.State.BoundScope = fresh;
        queue.TryAppend(fresh, "NEW", Now);
        release.TrySetResult(Json(HttpStatusCode.Forbidden, """{"error":"Phân công checkpoint không còn hiệu lực."}"""));
        var closed = await closing.WaitAsync(TimeSpan.FromSeconds(4));
        Assert.Equal(newId, controller.State.SessionId);
        Assert.True(controller.State.SessionOpen);
        Assert.Equal(fresh.ReaderId, controller.State.BoundScope!.ReaderId);
        Assert.Equal(StaffLapStatus.Blocked, queue.List(oldScope).Single().Status);
        Assert.Equal(StaffLapStatus.Pending, queue.List(fresh).Single().Status);
        Assert.Contains("không còn hiệu lực", closed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Logout_keeps_retrying_ram_laps_without_http_and_clears_the_previous_log()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var scope = Scope(user);
            queue.FailNextWrites = 5;
            queue.TryAppend(scope, "RAM", Now);
            var counts = new Counts();
            using var form = FormFor(queue, user, scope, scope.ReaderId, counts, HttpStatusCode.OK);
            form.LoginForTests().GetAwaiter().GetResult();
            form.LogoutForTests().GetAwaiter().GetResult();
            Assert.Contains("bộ nhớ", form.StorageWarning(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(1, queue.UnpersistedCount);
            Assert.Equal(0, counts.Posts);
            Assert.Equal(0, counts.Sessions);
            Assert.Equal(0, counts.Inventory);
            Assert.DoesNotContain("Đã đăng nhập", form.LogText(), StringComparison.Ordinal);
            Assert.Contains("Đã đăng xuất", form.LogText(), StringComparison.Ordinal);
            queue.FailNextWrites = 0;
            form.PersistLocalForTests();
            Assert.Equal(0, queue.UnpersistedCount);
            Assert.Equal(StaffLapStatus.Pending, queue.List(scope).Single().Status);
            Assert.Equal(0, counts.Posts);
            Assert.Equal("", form.StorageWarning());
        });
    }

    [Fact]
    public void Closing_the_gateway_stops_the_live_timers_before_the_local_retry()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var counts = new Counts();
            using var form = FormFor(queue, Guid.NewGuid(), Scope(Guid.NewGuid()), "rd-reader", counts, HttpStatusCode.OK);
            form.StartLoopsForTests();
            Assert.True(form.CaptureTimerEnabled());
            Assert.True(form.ServiceTimerEnabled());
            Assert.True(form.TimelineTimerEnabled());
            form.CloseGatewayForTests().GetAwaiter().GetResult();
            Assert.False(form.CaptureTimerEnabled());
            Assert.False(form.ServiceTimerEnabled());
            Assert.False(form.TimelineTimerEnabled());
            Assert.Equal(0, counts.Inventory);
        });
    }

    [Fact]
    public void A_directory_fault_keeps_the_lap_in_memory_and_the_warning()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid());
        queue.DirectoryFault = new UnauthorizedAccessException("không ghi được thư mục");
        var saved = queue.TryAppend(scope, "RAM", Now);
        Assert.False(saved.Created);
        Assert.Equal(1, queue.UnpersistedCount);
        Assert.NotNull(queue.StorageProblem);
        Assert.Empty(queue.List(scope));
        queue.FailNextWrites = 0;
        Assert.Equal(1, queue.PersistRecoverable());
        Assert.Equal(StaffLapStatus.Pending, queue.List(scope).Single().Status);
        Assert.Null(queue.StorageProblem);
    }

    private static async Task AssertRevocationPersists(bool denyByDelete)
    {
        var root = Temp();
        var queue = new StaffTimingQueue(root);
        var posts = 0;
        var handler = new QueueHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref posts);
            }

            var status = request.Method == HttpMethod.Delete ? HttpStatusCode.Forbidden : HttpStatusCode.OK;
            return Task.FromResult(Json(status, """{"error":"Phân công checkpoint không còn hiệu lực."}"""));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user);
        var scope = controller.State.BoundScope!;
        var other = scope with { UserId = Guid.NewGuid(), CheckpointId = Guid.NewGuid(), ReaderId = "cp-reader" };
        var disk = queue.TryAppend(scope, "DISK", Now.AddMinutes(-9));
        var waiting = queue.TryAppend(scope, "MAP", Now.AddMinutes(-8));
        Assert.True(queue.Mark(scope, waiting.Lap!.ReadId, StaffLapStatus.WaitingForMap));
        queue.FailNextWrites = 1;
        var ram = queue.TryAppend(scope, "RAM", Now.AddMinutes(-7));
        Assert.False(ram.Created);
        queue.TryAppend(other, "OTHER", Now.AddMinutes(-6));
        queue.FailNextWrites = 100;
        if (denyByDelete)
        {
            await controller.DisconnectAsync(TimeSpan.FromSeconds(1));
        }
        else
        {
            controller.ObserveRemote(StaffCallKind.Forbidden, "Phân công checkpoint không còn hiệu lực.", true);
        }

        queue.FailNextWrites = 0;
        await controller.MaintainOnceAsync(CancellationToken.None);
        var reloaded = new StaffTimingQueue(root);
        foreach (var expected in new[] { disk.Lap!, waiting.Lap!, ram.Lap! })
        {
            var stored = reloaded.List(scope).Single(item => item.ReadId == expected.ReadId);
            Assert.Equal(StaffLapStatus.Blocked, stored.Status);
            Assert.Equal(expected.ObservedAtUtc, stored.ObservedAtUtc);
            Assert.Equal(scope.ReaderId, stored.ReaderId);
        }

        Assert.Equal(StaffLapStatus.Pending, reloaded.List(other).Single().Status);
        var renewed = Ready(api, reloaded, user);
        Assert.False(renewed.State.Blocked);
        await renewed.FlushAsync(CancellationToken.None);
        Assert.Equal(0, posts);
    }

    private static StaffTimingLap RememberRam(StaffTimingQueue queue, StaffQueueScope scope, string tag)
    {
        queue.FailNextWrites = 1;
        var saved = queue.TryAppend(scope, tag, Now.AddMinutes(-4));
        queue.FailNextWrites = 0;
        return saved.Lap!;
    }

    private static StaffMainForm FormFor(
        StaffTimingQueue queue,
        Guid user,
        StaffQueueScope shown,
        string readerId,
        Counts counts,
        HttpStatusCode readersStatus)
    {
        var token = Token();
        var login = new OrganizerApiClient(new QueueHandler(_ =>
        {
            var body = "{\"userId\":\"" + user.ToString("D") + "\",\"accessToken\":\"" + token + "\"}";
            return Task.FromResult(Json(HttpStatusCode.OK, body));
        }));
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
                return Task.FromResult(Json(HttpStatusCode.OK, AssignmentJson(shown)));
            }

            if (path.Contains("/readers", StringComparison.Ordinal))
            {
                if (readersStatus != HttpStatusCode.OK)
                {
                    return Task.FromResult(Json(readersStatus, """{"error":"không xác minh được"}"""));
                }

                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson(shown, readerId)));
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

    private static void WriteLegacyGrant(string root, StaffQueueScope scope)
    {
        var json = JsonSerializer.Serialize(scope, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        File.WriteAllText(Path.Combine(root, "staff-grant.json"), json);
    }

    private static string AssignmentJson(StaffQueueScope scope)
        => "[{"
           + "\"memberId\":\"" + Guid.NewGuid().ToString("D") + "\","
           + "\"eventId\":\"" + scope.EventId.ToString("D") + "\","
           + "\"distanceId\":\"" + scope.DistanceId.ToString("D") + "\","
           + "\"checkpointId\":\"" + scope.CheckpointId.ToString("D") + "\","
           + "\"externalId\":null,\"stationId\":\"CP\","
           + "\"eventName\":\"Race\",\"checkpointName\":\"Trạm mới\""
           + "}]";

    private static string OneReaderJson()
        => "{\"readerId\":\"rd-reader\",\"eventId\":\"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\",\"distanceId\":\"cccccccc-cccc-cccc-cccc-cccccccccccc\",\"checkpointId\":\"dddddddd-dddd-dddd-dddd-dddddddddddd\",\"stationId\":\"CP\",\"eventName\":\"Race\",\"checkpointName\":\"CP1\"}";

    private static string ReaderJson(StaffQueueScope scope, string readerId)
        => "[{"
           + "\"readerId\":\"" + readerId + "\","
           + "\"eventId\":\"" + scope.EventId.ToString("D") + "\","
           + "\"distanceId\":\"" + scope.DistanceId.ToString("D") + "\","
           + "\"checkpointId\":\"" + scope.CheckpointId.ToString("D") + "\","
           + "\"stationId\":\"CP\",\"eventName\":\"Race\",\"checkpointName\":\"Trạm mới\""
           + "}]";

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

    private static string SessionJson()
        => "{\"sessionId\":\"11111111-1111-1111-1111-111111111111\",\"secret\":\"once\",\"expiresAtUtc\":\"2026-12-15T02:20:00Z\",\"serverNowUtc\":\"2026-12-15T02:00:00Z\",\"state\":\"idle\",\"eventId\":\"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\",\"distanceId\":\"cccccccc-cccc-cccc-cccc-cccccccccccc\",\"checkpointId\":\"dddddddd-dddd-dddd-dddd-dddddddddddd\",\"readerId\":\"rd-reader\"}";

    private static StaffWorkstationController LoggedIn(StaffApiClient api, StaffTimingQueue queue)
    {
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.Profile = new StaffProfile(EventId, DistanceId, CheckpointId, "Race", "CP1", "map", "rd-reader", "10.0.0.8", 8899, 1, 15);
        return controller;
    }

    private static StaffWorkstationController Ready(StaffApiClient api, StaffTimingQueue queue, Guid user)
    {
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        var profile = new StaffProfile(EventId, DistanceId, CheckpointId, "Race", "CP1", "map", "rd-reader", "10.0.0.8", 8899, 1, 15);
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.SessionOpen = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.CollectUntilUtc = Now.AddMinutes(10);
        controller.State.Profile = profile;
        controller.State.BoundScope = new StaffQueueScope(api.BaseUrl, user, profile.EventId, profile.DistanceId, profile.CheckpointId, profile.ReaderId);
        return controller;
    }

    private static StaffQueueScope Scope(Guid user)
        => new("http://127.0.0.1:9", user, EventId, DistanceId, CheckpointId, "rd-reader");

    private static string Temp()
    {
        var path = Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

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
