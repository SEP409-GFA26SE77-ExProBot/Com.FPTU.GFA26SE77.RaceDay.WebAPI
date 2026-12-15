using System.Net;
using System.Text;
using RaceDay.RfidGateway.Staff;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffCaptureTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Capture_continues_while_renew_is_slow_and_stops_on_elapsed_time()
    {
        var clock = new SplitClock { Utc = Now };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var renewStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/readers/", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson()));
            }

            if (path.EndsWith("/sessions", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("idle")));
            }

            if (path.EndsWith("/renew", StringComparison.Ordinal))
            {
                renewStarted.TrySetResult();
                return release.Task.ContinueWith(_ => Json(HttpStatusCode.ServiceUnavailable, """{"error":"tam"}"""));
            }

            if (path.EndsWith("/scan", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("scanning")));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("scanning")));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        var seen = new List<string>();
        var controller = new StaffWorkstationController(api, queue, clock, (_, _, _) =>
        {
            var tag = seen.Count == 0 ? "EPC-A" : "EPC-B";
            seen.Add(tag);
            return Task.FromResult<IReadOnlyList<StaffObservedTag>>([new StaffObservedTag(tag, Now)]);
        });
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = Now.AddHours(2);
        controller.State.Profile = Profile();
        Assert.True((await controller.OpenAsync(CancellationToken.None)).Succeeded);
        Assert.True((await controller.ArmAsync(CancellationToken.None)).Succeeded);

        clock.Elapsed = TimeSpan.FromMinutes(8);
        var maintain = controller.MaintainOnceAsync(CancellationToken.None);
        await renewStarted.Task;
        await controller.CaptureOnceAsync(CancellationToken.None);
        clock.Elapsed = TimeSpan.FromMinutes(8).Add(TimeSpan.FromMilliseconds(5));
        await controller.CaptureOnceAsync(CancellationToken.None);
        Assert.Equal(2, queue.List(controller.State.BoundScope!).Count);
        Assert.True(controller.State.Scanning);

        clock.Utc = Now.AddDays(-1);
        clock.Elapsed = TimeSpan.FromMinutes(11);
        await controller.CaptureOnceAsync(CancellationToken.None);
        Assert.False(controller.State.Scanning);
        Assert.Equal(2, queue.List(controller.State.BoundScope!).Count);
        release.TrySetResult();
        await maintain;
        Assert.False(controller.State.Blocked);
    }

    [Fact]
    public async Task Same_epc_is_held_after_the_window_and_across_a_new_queue()
    {
        var root = Temp();
        var scope = Scope(Guid.NewGuid());
        var first = new StaffTimingQueue(root);
        var saved = first.TryAppend(scope, "EPC1", Now);
        Assert.True(saved.Created);
        var again = first.TryAppend(scope, "EPC1", Now.AddSeconds(20));
        Assert.False(again.Created);
        Assert.Equal(saved.Lap!.ReadId, again.Lap!.ReadId);

        var restarted = new StaffTimingQueue(root);
        var afterRestart = restarted.TryAppend(scope, "epc1", Now.AddMinutes(5));
        Assert.Equal(saved.Lap.ReadId, afterRestart.Lap!.ReadId);
        Assert.Equal(saved.Lap.ObservedAtUtc, afterRestart.Lap.ObservedAtUtc);

        var otherCheckpoint = restarted.TryAppend(scope with { CheckpointId = Guid.NewGuid() }, "EPC1", Now);
        Assert.True(otherCheckpoint.Created);
        Assert.NotEqual(saved.Lap.ReadId, otherCheckpoint.Lap!.ReadId);
    }

    [Fact]
    public void A_corrupt_file_is_kept_and_does_not_drop_other_laps()
    {
        var root = Temp();
        var scope = Scope(Guid.NewGuid());
        var queue = new StaffTimingQueue(root);
        var saved = queue.TryAppend(scope, "EPC1", Now);
        File.WriteAllText(Path.Combine(queue.DirectoryFor(scope), "broken.json"), "{");
        var reloaded = new StaffTimingQueue(root);
        var held = reloaded.TryAppend(scope, "EPC1", Now.AddMinutes(1));
        Assert.Equal(saved.Lap!.ReadId, held.Lap!.ReadId);
        Assert.NotEmpty(reloaded.CorruptFiles);
        Assert.True(File.Exists(reloaded.CorruptFiles[0]));
    }

    [Fact]
    public async Task Unassigned_waits_and_a_bad_request_is_not_retried()
    {
        var queue = new StaffTimingQueue(Temp());
        var handler = new QueueHandler(async request =>
        {
            var text = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
            if (text.Contains("WAIT", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.BadRequest, """{"error":"Thẻ chưa được gán cho vận động viên trong phạm vi giải này."}""");
            }

            return Json(HttpStatusCode.BadRequest, """{"error":"Mã lượt đọc không hợp lệ."}""");
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user);
        var scope = controller.State.BoundScope!;
        queue.TryAppend(scope, "WAIT", Now);
        queue.TryAppend(scope, "BAD", Now);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal("WAIT", queue.List(scope, StaffLapStatus.WaitingForMap).Single().TagId);
        Assert.Equal("BAD", queue.List(scope, StaffLapStatus.Rejected).Single().TagId);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal("WAIT", queue.List(scope, StaffLapStatus.WaitingForMap).Single().TagId);
    }

    [Fact]
    public async Task Late_arm_does_not_resume_a_stopped_scan()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler(async request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/scan", StringComparison.Ordinal))
            {
                started.TrySetResult();
                await release.Task;
                return Json(HttpStatusCode.OK, """{"state":"scanning"}""");
            }

            return Json(HttpStatusCode.OK, """{"state":"idle"}""");
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = Ready(api, new StaffTimingQueue(Temp()), Guid.NewGuid());
        var arming = controller.ArmAsync(CancellationToken.None);
        await started.Task;
        var stopping = controller.StopScanAsync(CancellationToken.None);
        release.TrySetResult();
        await arming;
        await stopping;
        Assert.False(controller.State.Scanning);
    }

    [Fact]
    public async Task Station_denial_blocks_pending_laps_and_a_late_401_does_not_clear_them()
    {
        var queue = new StaffTimingQueue(Temp());
        var status = HttpStatusCode.Forbidden;
        var handler = new QueueHandler(_ => Task.FromResult(Json(status, """{"error":"Phân công checkpoint không còn hiệu lực."}""")));
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user);
        var scope = controller.State.BoundScope!;
        queue.TryAppend(scope, "EPC1", Now);
        queue.TryAppend(scope, "EPC2", Now);
        await controller.FlushAsync(CancellationToken.None);
        Assert.True(controller.State.Blocked);
        Assert.Equal(2, queue.List(scope, StaffLapStatus.Blocked).Count);
        Assert.Empty(queue.List(scope, StaffLapStatus.Pending));
    }

    private static StaffWorkstationController Ready(StaffApiClient api, StaffTimingQueue queue, Guid user)
    {
        var controller = new StaffWorkstationController(api, queue, new SplitClock { Utc = Now });
        var profile = Profile();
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

    private static StaffProfile Profile()
        => new(
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            "Race",
            "CP1",
            "map",
            "rd-reader",
            "10.0.0.8",
            8899,
            1,
            15);

    private static StaffQueueScope Scope(Guid user)
        => new("http://127.0.0.1:9", user, Profile().EventId, Profile().DistanceId, Profile().CheckpointId, Profile().ReaderId);

    private static string ReaderJson()
        => """{"readerId":"rd-reader","eventId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","distanceId":"cccccccc-cccc-cccc-cccc-cccccccccccc","checkpointId":"dddddddd-dddd-dddd-dddd-dddddddddddd"}""";

    private static string SessionJson(string state)
        => "{\"sessionId\":\"11111111-1111-1111-1111-111111111111\",\"secret\":\"once\",\"expiresAtUtc\":\"2026-12-15T02:10:00Z\",\"serverNowUtc\":\"2026-12-15T02:00:00Z\",\"state\":\"" + state + "\",\"eventId\":\"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\",\"distanceId\":\"cccccccc-cccc-cccc-cccc-cccccccccccc\",\"checkpointId\":\"dddddddd-dddd-dddd-dddd-dddddddddddd\",\"readerId\":\"rd-reader\"}";

    private static string Temp()
    {
        var path = Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class SplitClock : TimeProvider
    {
        public DateTime Utc { get; set; }
        public TimeSpan Elapsed { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class QueueHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request);
    }
}
