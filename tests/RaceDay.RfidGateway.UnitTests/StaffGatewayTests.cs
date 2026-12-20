using System.Net;
using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Staff;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffGatewayTests
{
    [Fact]
    public void Staff_profile_has_no_secrets_and_can_be_saved_before_an_ip()
    {
        var profile = Sample() with { Host = "", Port = 0 };
        var document = StaffProfileDocument.Create(profile);
        var json = document.ToJsonString();
        Assert.DoesNotContain("ServiceKey", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("jwt", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("192.168.1.1", json, StringComparison.OrdinalIgnoreCase);
        Assert.True(StaffProfileDocument.TryLoad(document, out var loaded, out var error), error);
        Assert.False(loaded.EndpointReady);

        var directory = NewDirectory();
        var path = Path.Combine(directory, "staff-reader.json");
        Assert.True(StaffProfileDocument.SaveNew(path, profile).Saved);
        var organizer = Path.Combine(directory, "organizer.json");
        File.WriteAllText(organizer, """{"Api":{"BaseUrl":"https://api.raceday.site","ServiceKey":"secret"}}""");
        Assert.False(StaffProfileDocument.SaveNew(organizer, profile).Saved);
        Assert.Contains("ServiceKey", File.ReadAllText(organizer), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cli_rejects_a_staff_profile_before_starting_the_reader()
    {
        var directory = NewDirectory();
        var path = Path.Combine(directory, "staff.json");
        File.WriteAllText(path, StaffProfileDocument.Create(Sample()).ToJsonString());
        var started = false;
        var error = new StringWriter();
        var code = await GatewayApplication.RunAsync(
            ["--config", path],
            new GatewayApplicationContext
            {
                BaseDirectory = directory,
                WorkingDirectory = directory,
                Error = error,
                RunOverride = (_, _, _) =>
                {
                    started = true;
                    return Task.FromResult(0);
                }
            });

        Assert.Equal(2, code);
        Assert.False(started);
        Assert.Contains("Race-staff", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Download_and_tcp_probe_do_not_inventory_or_open_a_session()
    {
        var handler = new ScriptHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"readerId":"rd-1","eventId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","distanceId":"cccccccc-cccc-cccc-cccc-cccccccccccc","checkpointId":"dddddddd-dddd-dddd-dddd-dddddddddddd","stationId":"map","eventName":"Race","checkpointName":"CP1"}""")
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, new StaffTimingQueue(NewDirectory()), new ManualTime { Utc = DateTime.UtcNow }, (_, _, _) =>
        {
            throw new InvalidOperationException("inventory");
        });
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var downloaded = await controller.DownloadAsync(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), "rd-1", CancellationToken.None);
        Assert.True(downloaded.Succeeded);
        Assert.Equal(0, controller.InventoryCalls);
        Assert.False(controller.State.SessionOpen);

        var probed = false;
        var probe = await ReaderConnectionProbe.ProbeAsync("10.0.0.8", 8899, CancellationToken.None, (_, _, _) =>
        {
            probed = true;
            return Task.FromResult<IDisposable>(new MemoryStream());
        }, TimeSpan.FromSeconds(1));
        Assert.True(probed);
        Assert.True(probe.Connected);
        Assert.Equal(0, controller.InventoryCalls);
    }

    [Fact]
    public async Task Offline_capture_keeps_the_original_deadline_and_read_id()
    {
        var now = new DateTime(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
        var clock = new ManualTime { Utc = now };
        var queue = new StaffTimingQueue(NewDirectory());
        var handler = new ScriptHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/readers/", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """{"readerId":"rd-reader","eventId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","distanceId":"cccccccc-cccc-cccc-cccc-cccccccccccc","checkpointId":"dddddddd-dddd-dddd-dddd-dddddddddddd","stationId":"map","eventName":"Race","checkpointName":"CP1"}""");
            }

            if (path.EndsWith("/sessions", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """{"sessionId":"11111111-1111-1111-1111-111111111111","secret":"once","expiresAtUtc":"2026-12-15T02:10:00Z","serverNowUtc":"2026-12-15T02:00:00Z","state":"idle","eventId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","distanceId":"cccccccc-cccc-cccc-cccc-cccccccccccc","checkpointId":"dddddddd-dddd-dddd-dddd-dddddddddddd","readerId":"rd-reader"}""");
            }

            if (path.EndsWith("/scan", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """{"sessionId":"11111111-1111-1111-1111-111111111111","expiresAtUtc":"2026-12-15T02:10:00Z","serverNowUtc":"2026-12-15T02:00:00Z","state":"scanning","boardMode":"checkpoint-scan"}""");
            }

            if (path.Contains("/timing-reads", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.ServiceUnavailable, """{"error":"Không kiểm được phân công checkpoint."}""");
            }

            return Json(HttpStatusCode.OK, """{"sessionId":"11111111-1111-1111-1111-111111111111","expiresAtUtc":"2026-12-15T02:10:00Z","serverNowUtc":"2026-12-15T02:00:00Z","state":"scanning","boardMode":"checkpoint-scan"}""");
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, queue, clock, (_, _, _) =>
            Task.FromResult<IReadOnlyList<StaffObservedTag>>([new StaffObservedTag("EPC1", now)]));
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = now.AddHours(1);
        controller.State.Profile = Sample();
        Assert.True((await controller.OpenAsync(CancellationToken.None)).Succeeded);
        Assert.True((await controller.ArmAsync(CancellationToken.None)).Succeeded);
        await controller.CaptureOnceAsync(CancellationToken.None);
        var scope = controller.State.BoundScope!;
        var lap = Assert.Single(queue.List(scope, "Pending"));

        clock.Elapsed = TimeSpan.FromMinutes(11);
        handler.FailTransport = true;
        await controller.CaptureOnceAsync(CancellationToken.None);
        Assert.False(controller.State.Scanning);
        Assert.Equal(lap.ReadId, Assert.Single(queue.List(scope)).ReadId);
        Assert.Equal(lap.ObservedAtUtc, queue.List(scope)[0].ObservedAtUtc);
        Assert.False(controller.State.Blocked);
    }

    [Fact]
    public async Task Forbidden_blocks_and_unauthorized_keeps_the_lap_pending()
    {
        var now = new DateTime(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
        var clock = new ManualTime { Utc = now };
        var queue = new StaffTimingQueue(NewDirectory());
        var status = HttpStatusCode.Unauthorized;
        var handler = new ScriptHandler(_ => Json(status, """{"error":"Phiên Staff không còn trên máy chủ."}"""));
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var controller = new StaffWorkstationController(api, queue, clock);
        controller.State.UserId = userA;
        controller.State.SessionOpen = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.AccessToken = "token";
        controller.State.JwtExpiresAtUtc = now.AddHours(1);
        controller.State.CollectUntilUtc = now.AddMinutes(10);
        controller.State.Profile = Sample();
        controller.State.BoundScope = new StaffQueueScope(api.BaseUrl, userA, Sample().EventId, Sample().DistanceId, Sample().CheckpointId, Sample().ReaderId);
        queue.TryAppend(controller.State.BoundScope, "EPC1", now);
        queue.TryAppend(controller.State.BoundScope with { UserId = userB }, "EPC2", now);

        await controller.FlushAsync(CancellationToken.None);
        var own = controller.State.BoundScope;
        var other = own with { UserId = userB };
        Assert.Equal("Pending", queue.List(own)[0].Status);
        Assert.Equal("Pending", queue.List(other)[0].Status);
        Assert.False(controller.State.Blocked);

        status = HttpStatusCode.Forbidden;
        clock.Utc = now.AddSeconds(30);
        controller.State.SessionOpen = true;
        controller.State.SessionSecret = "secret";
        await controller.FlushAsync(CancellationToken.None);
        Assert.True(controller.State.Blocked);
        Assert.Equal("Blocked", queue.List(own)[0].Status);
        Assert.Equal("Pending", queue.List(other)[0].Status);
    }

    [Fact]
    public async Task Stop_scan_and_sign_out_ignore_a_late_callback()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new ScriptHandler(async _ =>
        {
            started.TrySetResult();
            await release.Task;
            return Json(HttpStatusCode.OK, """{"state":"idle"}""");
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var now = DateTime.UtcNow;
        var controller = new StaffWorkstationController(api, new StaffTimingQueue(NewDirectory()), new ManualTime { Utc = now }, (_, _, _) =>
            Task.FromResult<IReadOnlyList<StaffObservedTag>>([new StaffObservedTag("EPC", now)]));
        controller.State.SessionOpen = true;
        controller.State.Scanning = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.Profile = Sample();
        controller.State.CollectUntilUtc = now.AddMinutes(5);
        var stopping = controller.StopScanAsync(CancellationToken.None);
        await started.Task;
        Assert.False(controller.State.Scanning);
        controller.StopLocal();
        release.TrySetResult();
        await stopping;
        await controller.TickAsync(CancellationToken.None);
        Assert.Equal(0, controller.InventoryCalls);
    }

    [Theory]
    [InlineData(400, "Thẻ chưa được gán cho vận động viên", StaffCallKind.UnassignedTag)]
    [InlineData(400, "Mã lượt đọc không hợp lệ.", StaffCallKind.BadRequest)]
    [InlineData(408, "", StaffCallKind.Retryable)]
    [InlineData(429, "", StaffCallKind.Retryable)]
    [InlineData(503, "Không kiểm được phân công checkpoint.", StaffCallKind.Unavailable)]
    [InlineData(401, "Phiên Staff không còn trên máy chủ.", StaffCallKind.Unauthorized)]
    [InlineData(403, "Đầu đọc đã bị thu hồi.", StaffCallKind.Forbidden)]
    public void Http_statuses_stay_distinct(int status, string error, StaffCallKind kind)
        => Assert.Equal(kind, StaffApiClient.Classify(status, error));

    private static StaffProfile Sample()
        => new(
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            "Race",
            "CP1",
            "map:cp1",
            "rd-reader",
            "10.0.0.8",
            8899,
            1,
            15);

    private static string NewDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public TimeSpan Elapsed { get; set; }
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Elapsed.Ticks;
    public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class ScriptHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public ScriptHandler(Func<HttpRequestMessage, HttpResponseMessage> send)
            : this(request => Task.FromResult(send(request)))
        {
        }

        public bool FailTransport { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (FailTransport)
            {
                throw new HttpRequestException("offline");
            }

            return send(request);
        }
    }
}
