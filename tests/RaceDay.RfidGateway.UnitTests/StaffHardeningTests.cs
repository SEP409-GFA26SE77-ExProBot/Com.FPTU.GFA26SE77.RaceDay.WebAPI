using System.Net;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.WinForms;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffHardeningTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid DistanceId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CheckpointId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public void Failed_write_keeps_the_read_id_and_retries_without_a_new_epc()
    {
        var queue = new StaffTimingQueue(Temp());
        var scope = Scope(Guid.NewGuid());
        queue.FailNextWrites = 2;
        var failed = queue.TryAppend(scope, "EPC1", Now.AddMinutes(-5));
        Assert.False(failed.Created);
        Assert.NotNull(failed.Problem);
        Assert.Equal(1, queue.UnpersistedCount);
        Assert.Empty(queue.List(scope));

        var again = queue.TryAppend(scope, "EPC1", Now);
        Assert.Equal(failed.Lap!.ReadId, again.Lap!.ReadId);
        Assert.Equal(failed.Lap.ObservedAtUtc, again.Lap.ObservedAtUtc);
        Assert.False(again.Created);

        queue.FailNextWrites = 0;
        Assert.Equal(1, queue.RetryUnpersisted());
        var stored = Assert.Single(queue.List(scope));
        Assert.Equal(failed.Lap.ReadId, stored.ReadId);
        Assert.Equal(failed.Lap.ObservedAtUtc, stored.ObservedAtUtc);
        Assert.Equal(0, queue.UnpersistedCount);
    }

    [Fact]
    public async Task Blocked_status_that_cannot_be_written_is_not_sent_again()
    {
        var queue = new StaffTimingQueue(Temp());
        var requests = 0;
        var handler = new QueueHandler(_ =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(Json(HttpStatusCode.Forbidden, """{"error":"Phân công checkpoint không còn hiệu lực."}"""));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var clock = new ManualTime { Utc = Now };
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user, clock);
        var scope = controller.State.BoundScope!;
        queue.TryAppend(scope, "EPC1", Now.AddDays(-1));
        queue.FailNextWrites = 100;
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(1, requests);
        Assert.Equal(StaffLapStatus.Pending, queue.List(scope).Single().Status);
        Assert.True(queue.IsSendSuppressed(queue.List(scope).Single().ReadId));
        clock.Utc = Now.AddMinutes(2);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(1, requests);
        Assert.Contains("chưa ghi", controller.State.StorageWarning, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Revocation_before_bind_blocks_only_the_previously_granted_queue()
    {
        var root = Temp();
        var queue = new StaffTimingQueue(root);
        var user = Guid.NewGuid();
        var oldScope = Scope(user);
        var other = oldScope with { CheckpointId = Guid.NewGuid(), ReaderId = "other-reader" };
        queue.TryAppend(oldScope, "OLD", Now);
        queue.TryAppend(other, "OTHER", Now);
        queue.RememberGrant(oldScope);

        var handler = new QueueHandler(_ => Task.FromResult(Json(HttpStatusCode.Forbidden, """{"error":"Phân công checkpoint không còn hiệu lực."}""")));
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.Profile = Profile();
        Assert.Null(controller.State.BoundScope);

        var opened = await controller.OpenAsync(CancellationToken.None);
        Assert.False(opened.Succeeded);
        Assert.Null(controller.State.BoundScope);
        Assert.False(controller.State.SessionOpen);
        Assert.Equal(0, controller.InventoryCalls);
        Assert.Equal(StaffLapStatus.Blocked, queue.List(oldScope).Single().Status);
        Assert.Equal(StaffLapStatus.Pending, queue.List(other).Single().Status);
    }

    [Fact]
    public async Task A_local_file_for_another_station_does_not_authorize_or_block_that_queue()
    {
        var queue = new StaffTimingQueue(Temp());
        var user = Guid.NewGuid();
        var granted = Scope(user);
        var other = granted with { CheckpointId = Guid.NewGuid(), ReaderId = "other-reader" };
        queue.TryAppend(granted, "OLD", Now);
        queue.TryAppend(other, "OTHER", Now);
        queue.RememberGrant(granted);
        var handler = new QueueHandler(_ => Task.FromResult(Json(HttpStatusCode.Forbidden, """{"error":"Phân công checkpoint không còn hiệu lực."}""")));
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.Profile = Profile() with { CheckpointId = other.CheckpointId, ReaderId = other.ReaderId };
        await controller.OpenAsync(CancellationToken.None);
        Assert.Null(controller.State.BoundScope);
        Assert.Equal(StaffLapStatus.Pending, queue.List(other).Single().Status);
        Assert.Equal(StaffLapStatus.Pending, queue.List(granted).Single().Status);
    }

    [Fact]
    public async Task Delete_forbidden_blocks_the_open_scope_before_it_is_cleared_and_unauthorized_does_not()
    {
        var queue = new StaffTimingQueue(Temp());
        var status = HttpStatusCode.Forbidden;
        var handler = new QueueHandler(_ => Task.FromResult(Json(status, """{"error":"Phân công checkpoint không còn hiệu lực."}""")));
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user, new ManualTime { Utc = Now });
        var scope = controller.State.BoundScope!;
        var other = scope with { ReaderId = "other-reader" };
        queue.TryAppend(scope, "EPC1", Now);
        queue.TryAppend(other, "EPC2", Now);
        await controller.DisconnectAsync(TimeSpan.FromSeconds(1));
        Assert.Null(controller.State.BoundScope);
        Assert.Equal(StaffLapStatus.Blocked, queue.List(scope).Single().Status);
        Assert.Equal(StaffLapStatus.Pending, queue.List(other).Single().Status);

        status = HttpStatusCode.Unauthorized;
        var second = Ready(api, queue, user, new ManualTime { Utc = Now });
        var pending = second.State.BoundScope!;
        queue.TryAppend(pending, "EPC3", Now);
        await second.DisconnectAsync(TimeSpan.FromSeconds(1));
        Assert.Equal("EPC3", queue.List(pending, StaffLapStatus.Pending).Single().TagId);
    }

    [Fact]
    public async Task Overlapping_403_then_401_does_not_restore_pending_laps()
    {
        var queue = new StaffTimingQueue(Temp());
        var first = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = 0;
        var firstSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler(_ =>
        {
            var n = Interlocked.Increment(ref started);
            if (n == 1)
            {
                firstSeen.TrySetResult();
                return first.Task;
            }

            secondSeen.TrySetResult();
            return second.Task;
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var user = Guid.NewGuid();
        var controller = Ready(api, queue, user, new ManualTime { Utc = Now });
        var scope = controller.State.BoundScope!;
        queue.TryAppend(scope, "EPC1", Now.AddMinutes(-2));
        queue.TryAppend(scope, "EPC2", Now.AddMinutes(-1));
        var left = controller.FlushAsync(CancellationToken.None);
        await firstSeen.Task;
        var right = controller.FlushAsync(CancellationToken.None);
        await secondSeen.Task;
        first.TrySetResult(Json(HttpStatusCode.Forbidden, """{"error":"Phân công checkpoint không còn hiệu lực."}"""));
        await left;
        second.TrySetResult(Json(HttpStatusCode.Unauthorized, """{"error":"Phiên Staff không còn trên máy chủ."}"""));
        await right;
        Assert.Equal(2, started);
        Assert.True(controller.State.Blocked);
        Assert.Equal(2, queue.List(scope, StaffLapStatus.Blocked).Count);
        Assert.Empty(queue.List(scope, StaffLapStatus.Pending));
    }

    [Fact]
    public async Task Retry_schedule_uses_the_last_attempt_for_an_old_observation()
    {
        var queue = new StaffTimingQueue(Temp());
        var requests = 0;
        var handler = new QueueHandler(_ =>
        {
            Interlocked.Increment(ref requests);
            return Task.FromResult(Json(HttpStatusCode.ServiceUnavailable, """{"error":"tam"}"""));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var clock = new ManualTime { Utc = Now };
        var controller = Ready(api, queue, Guid.NewGuid(), clock);
        queue.TryAppend(controller.State.BoundScope!, "OLD", Now.AddDays(-1));

        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(1, requests);
        clock.Utc = Now.AddSeconds(29);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(1, requests);
        clock.Utc = Now.AddSeconds(30);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(2, requests);
        clock.Utc = Now.AddSeconds(31);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(2, requests);
        clock.Utc = Now.AddSeconds(60);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(3, requests);
        Assert.Equal(Now.AddDays(-1), queue.List(controller.State.BoundScope!).Single().ObservedAtUtc);
    }

    [Fact]
    public async Task Successful_renew_subtracts_latency_and_does_not_pass_the_jwt()
    {
        var clock = new ManualTime { Utc = Now };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/readers/", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson()));
            }

            if (path.EndsWith("/sessions", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("idle", "2026-12-15T02:10:00Z")));
            }

            if (path.EndsWith("/renew", StringComparison.Ordinal))
            {
                started.TrySetResult();
                return release.Task.ContinueWith(_ => Json(HttpStatusCode.OK, SessionJson("idle", "2026-12-15T02:25:00Z")));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("idle", "2026-12-15T02:10:00Z")));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, new StaffTimingQueue(Temp()), clock);
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = Now.AddMinutes(20);
        controller.State.Profile = Profile();
        Assert.True((await controller.OpenAsync(CancellationToken.None)).Succeeded);
        clock.Elapsed = TimeSpan.FromMinutes(8);
        var maintain = controller.MaintainOnceAsync(CancellationToken.None);
        await started.Task;
        clock.Elapsed = TimeSpan.FromMinutes(8).Add(TimeSpan.FromSeconds(3));
        release.TrySetResult();
        await maintain;
        Assert.Equal(Now.AddMinutes(20), controller.State.CollectUntilUtc);
    }

    [Fact]
    public async Task Open_session_uses_the_captured_endpoint_and_rejects_a_second_open()
    {
        string? host = null;
        var handler = new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/readers/", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson()));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("idle", "2026-12-15T02:10:00Z")));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = new StaffWorkstationController(api, new StaffTimingQueue(Temp()), new ManualTime { Utc = Now }, (seen, _, _) =>
        {
            host = seen;
            return Task.FromResult<IReadOnlyList<StaffObservedTag>>([new StaffObservedTag("EPC", Now)]);
        });
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.Profile = Profile();
        Assert.True((await controller.OpenAsync(CancellationToken.None)).Succeeded);
        Assert.True(controller.ConfigurationLocked);
        controller.State.Profile = Profile() with { Host = "10.9.9.9" };
        Assert.False((await controller.OpenAsync(CancellationToken.None)).Succeeded);
        Assert.True((await controller.ArmAsync(CancellationToken.None)).Succeeded);
        await controller.CaptureOnceAsync(CancellationToken.None);
        Assert.Equal("10.0.0.8", host);
        Assert.Equal(Profile().CheckpointId, controller.State.BoundScope!.CheckpointId);
    }

    [Fact]
    public async Task Granted_scope_that_differs_from_the_file_is_released_and_does_not_move_the_queue()
    {
        var deletes = 0;
        var handler = new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.Contains("/readers/", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, ReaderJson()));
            }

            if (request.Method == HttpMethod.Delete)
            {
                Interlocked.Increment(ref deletes);
                return Task.FromResult(Json(HttpStatusCode.OK, """{"released":true}"""));
            }

            var moved = SessionJson("idle", "2026-12-15T02:10:00Z")
                .Replace(CheckpointId.ToString(), "eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee", StringComparison.Ordinal);
            return Task.FromResult(Json(HttpStatusCode.OK, moved));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        var controller = new StaffWorkstationController(api, queue, new ManualTime { Utc = Now });
        controller.State.AccessToken = "token";
        controller.State.UserId = Guid.NewGuid();
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.Profile = Profile();
        var opened = await controller.OpenAsync(CancellationToken.None);
        Assert.False(opened.Succeeded);
        Assert.Null(controller.State.BoundScope);
        Assert.False(controller.State.SessionOpen);
        Assert.Equal(1, deletes);
        Assert.Equal(0, controller.InventoryCalls);
        Assert.Empty(queue.List(Scope(controller.State.UserId)));
    }

    [Fact]
    public async Task A_later_arm_is_not_stopped_by_the_previous_arm()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var arms = 0;
        var stops = 0;
        var firstArm = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondArm = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new QueueHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/scan/stop", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref stops);
                return Task.FromResult(Json(HttpStatusCode.OK, """{"state":"idle"}"""));
            }

            if (path.EndsWith("/scan", StringComparison.Ordinal))
            {
                var n = Interlocked.Increment(ref arms);
                (n == 1 ? firstArm : secondArm).TrySetResult();
                return release.Task.ContinueWith(_ => Json(HttpStatusCode.OK, """{"state":"scanning"}"""));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, """{"state":"idle"}"""));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = Ready(api, new StaffTimingQueue(Temp()), Guid.NewGuid(), new ManualTime { Utc = Now });
        var first = controller.ArmAsync(CancellationToken.None);
        await firstArm.Task;
        var stopping = controller.StopScanAsync(CancellationToken.None);
        var second = controller.ArmAsync(CancellationToken.None);
        await secondArm.Task;
        release.TrySetResult();
        await first;
        await stopping;
        await second;
        Assert.True(controller.State.Scanning);
        Assert.Equal(1, stops);
    }

    [Fact]
    public async Task Close_timeout_is_awaited_inside_the_cancellation_scope()
    {
        var handler = new QueueHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Json(HttpStatusCode.OK, """{"released":true}""");
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var controller = Ready(api, new StaffTimingQueue(Temp()), Guid.NewGuid(), new ManualTime { Utc = Now });
        var finished = controller.DisconnectAsync(TimeSpan.FromMilliseconds(200));
        await finished.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(controller.State.SessionOpen);
    }

    [Fact]
    public async Task Idle_session_flushes_without_inventory()
    {
        var timing = 0;
        var handler = new QueueHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.Contains("/timing-reads", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref timing);
                return Task.FromResult(Json(HttpStatusCode.OK, Accepted(request)));
            }

            return Task.FromResult(Json(HttpStatusCode.OK, SessionJson("idle", "2026-12-15T02:10:00Z")));
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", handler);
        var queue = new StaffTimingQueue(Temp());
        var controller = Ready(api, queue, Guid.NewGuid(), new ManualTime { Utc = Now });
        controller.State.Scanning = false;
        controller.State.LastStatusUtc = Now;
        queue.TryAppend(controller.State.BoundScope!, "EPC1", Now);
        await controller.MaintainOnceAsync(CancellationToken.None);
        Assert.Equal(0, controller.InventoryCalls);
        Assert.Equal(1, timing);
        Assert.Equal(StaffLapStatus.Sent, queue.List(controller.State.BoundScope!).Single().Status);
    }

    [Fact]
    public void Late_login_does_not_replace_the_current_user()
    {
        var controller = new StaffWorkstationController(
            new StaffApiClient("http://127.0.0.1:9", new QueueHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)))),
            new StaffTimingQueue(Temp()),
            new ManualTime { Utc = Now });
        var first = controller.BeginLogin();
        var second = controller.BeginLogin();
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        Assert.False(controller.TryApplyLogin(first, "token-a", userA, Now.AddHours(1)));
        Assert.True(controller.TryApplyLogin(second, "token-b", userB, Now.AddHours(1)));
        Assert.Equal("token-b", controller.State.AccessToken);
        Assert.Equal(userB, controller.State.UserId);
        Assert.False(controller.TryApplyLogin(first, "token-a", userA, Now.AddHours(1)));
        Assert.Equal(userB, controller.State.UserId);
    }

    [Fact]
    public void Timeline_pages_append_without_duplicates_and_label_simulation()
    {
        var cursor = new StaffTimelineCursor();
        var session = Guid.NewGuid();
        var checkpoint = CheckpointId;
        var other = Guid.NewGuid();
        cursor.Reset(session, checkpoint);
        cursor.Accept(Page(checkpoint, 1, 50));
        cursor.Accept(Page(checkpoint, 51, 5).Concat(Page(other, 1, 3)));
        cursor.Accept(Page(checkpoint, 51, 5));
        Assert.Equal(55, cursor.Rows.Count);
        cursor.Accept(Page(checkpoint, 56, 1));
        Assert.Equal(56, cursor.Rows.Count);
        Assert.Equal(56, cursor.AfterSequence);
        Assert.DoesNotContain(cursor.Rows, row => row.CheckpointId == other);
        cursor.ResetIfMoved(Guid.NewGuid(), checkpoint);
        Assert.Empty(cursor.Rows);

        RunSta(() =>
        {
            var view = new ListView();
            view.Columns.Add("Thời điểm");
            view.Columns.Add("BIB");
            view.Columns.Add("Nguồn");
            StaffTimelinePresenter.Fill(view, [
                new StaffTimelineRow(Guid.NewGuid(), 1, Now, "12", checkpoint, "CheckpointScan", false),
                new StaffTimelineRow(Guid.NewGuid(), 2, Now, "13", checkpoint, "Simulation", true)
            ]);
            Assert.Equal("CheckpointScan", view.Items[0].SubItems[2].Text);
            Assert.Equal("Mô phỏng", view.Items[1].SubItems[2].Text);
        });
    }

    [Fact]
    public void Organizer_switch_requires_sign_out_for_online_and_offline_sessions()
    {
        Assert.True(OrganizerMainForm.StaffSwitchRequiresSignOut("token", Guid.Empty));
        Assert.True(OrganizerMainForm.StaffSwitchRequiresSignOut(null, Guid.NewGuid()));
        Assert.False(OrganizerMainForm.StaffSwitchRequiresSignOut(null, Guid.Empty));
        RunSta(() =>
        {
            var directory = Temp();
            using var form = new OrganizerMainForm(
                new RaceDay.RfidGateway.Organizer.OrganizerApiClient(),
                Path.Combine(directory, "ui.json"),
                directory,
                directory,
                gatewayHandler: null);
            form.UseSessionForTests("token", Guid.Empty);
            form.OpenStaffMode();
            Assert.Contains("Đăng xuất", form.StatusTextForTests(), StringComparison.Ordinal);
            Assert.False(form.StaffCoveringForTests());
            form.UseSessionForTests(null, Guid.NewGuid());
            form.OpenStaffMode();
            Assert.Contains("Đăng xuất", form.StatusTextForTests(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Closing_warns_while_a_lap_exists_only_in_memory()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var scope = Scope(Guid.NewGuid());
            queue.FailNextWrites = 1;
            queue.TryAppend(scope, "EPC1", Now);
            using var api = new StaffApiClient("http://127.0.0.1:9", new QueueHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK))));
            using var form = new StaffMainForm(
                new RaceDay.RfidGateway.Organizer.OrganizerApiClient(),
                api,
                queue,
                new ManualTime { Utc = Now },
                (_, _, _) => Task.FromResult<IReadOnlyList<StaffObservedTag>>([]));
            string? warning = null;
            form.ConfirmClose = message =>
            {
                warning = message;
                return false;
            };
            var closed = form.ShutdownForTests();
            closed.GetAwaiter().GetResult();
            Assert.Equal(StaffStorageWarning.Close, warning);
            Assert.Equal(1, queue.UnpersistedCount);
            Assert.False(form.CloseFinished);
        });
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

    private static IEnumerable<StaffTimelineRow> Page(Guid checkpoint, int start, int count)
        => Enumerable.Range(start, count).Select(sequence => new StaffTimelineRow(
            Guid.NewGuid(),
            sequence,
            Now,
            sequence.ToString(),
            checkpoint,
            "CheckpointScan",
            false));

    private static string Accepted(HttpRequestMessage request)
    {
        var text = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
        using var document = JsonDocument.Parse(text);
        var readId = document.RootElement.GetProperty("readId").GetString();
        return "{\"outcome\":\"Accepted\",\"readId\":\"" + readId + "\",\"eventId\":\"" + EventId + "\",\"checkpointId\":\"" + CheckpointId + "\"}";
    }

    private static StaffWorkstationController Ready(StaffApiClient api, StaffTimingQueue queue, Guid user, ManualTime clock)
    {
        var controller = new StaffWorkstationController(api, queue, clock);
        var profile = Profile();
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.SessionOpen = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.JwtExpiresAtUtc = Now.AddHours(1);
        controller.State.CollectUntilUtc = Now.AddMinutes(10);
        controller.State.Profile = profile;
        var scope = new StaffQueueScope(api.BaseUrl, user, profile.EventId, profile.DistanceId, profile.CheckpointId, profile.ReaderId);
        controller.State.BoundScope = scope;
        return controller;
    }

    private static StaffProfile Profile()
        => new(EventId, DistanceId, CheckpointId, "Race", "CP1", "map", "rd-reader", "10.0.0.8", 8899, 1, 15);

    private static StaffQueueScope Scope(Guid user)
        => new("http://127.0.0.1:9", user, EventId, DistanceId, CheckpointId, "rd-reader");

    private static string ReaderJson()
        => """{"readerId":"rd-reader","eventId":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","distanceId":"cccccccc-cccc-cccc-cccc-cccccccccccc","checkpointId":"dddddddd-dddd-dddd-dddd-dddddddddddd"}""";

    private static string SessionJson(string state, string expires)
        => "{\"sessionId\":\"11111111-1111-1111-1111-111111111111\",\"secret\":\"once\",\"expiresAtUtc\":\"" + expires + "\",\"serverNowUtc\":\"2026-12-15T02:00:00Z\",\"state\":\"" + state + "\",\"eventId\":\"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\",\"distanceId\":\"cccccccc-cccc-cccc-cccc-cccccccccccc\",\"checkpointId\":\"dddddddd-dddd-dddd-dddd-dddddddddddd\",\"readerId\":\"rd-reader\"}";

    private static string Temp()
    {
        var path = Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public TimeSpan Elapsed { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Elapsed.Ticks;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class QueueHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;

        public QueueHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send)
            : this((request, _) => send(request))
        {
        }

        public QueueHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            _send = send;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _send(request, cancellationToken);
    }
}
