using System.Net;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.WinForms;

namespace RaceDay.RfidGateway.UnitTests;

[Collection("StaffGatewayHttp")]
public sealed class StaffPreflightTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 2, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid DistanceId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid CheckpointId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");

    [Fact]
    public void Close_dialog_uses_no_as_the_default_and_yes_closes()
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var scope = Scope(Guid.NewGuid());
            queue.FailNextWrites = 1;
            queue.TryAppend(scope, "RAM", Now);
            using var stay = Form(queue);
            string? question = null;
            stay.ConfirmClose = message =>
            {
                question = message;
                return false;
            };
            Assert.False(stay.ShutdownForTests().GetAwaiter().GetResult());
            Assert.Contains("Bạn vẫn muốn đóng ứng dụng?", question, StringComparison.Ordinal);
            Assert.Equal(MessageBoxDefaultButton.Button2, StaffMainForm.CloseDefaultButton);
            Assert.False(StaffMainForm.CloseMeansYes(DialogResult.No));
            Assert.True(StaffMainForm.CloseMeansYes(DialogResult.Yes));
            Assert.False(stay.CloseFinished);

            using var leave = Form(queue);
            leave.ConfirmClose = _ => true;
            Assert.True(leave.ShutdownForTests().GetAwaiter().GetResult());
        });
    }

    [Fact]
    public void Staying_open_with_only_a_ram_block_does_not_post_timing()
    {
        RunSta(() =>
        {
            var root = Temp();
            var queue = new StaffTimingQueue(root);
            var user = Guid.NewGuid();
            var scope = Scope(user);
            var saved = queue.TryAppend(scope, "DISK", Now.AddMinutes(-2));
            var posts = new Dictionary<Guid, int>();
            using var api = new StaffApiClient("http://127.0.0.1:9", TimingHandler(posts));
            var controller = Ready(api, queue, user, scope);
            queue.FailNextWrites = 20;
            queue.HoldWriteFault = new IOException("block-holds");
            controller.ObserveRemote(StaffCallKind.Forbidden, "thu hồi", true);
            using var form = Form(queue, api);
            string? question = null;
            form.ConfirmClose = message =>
            {
                question = message;
                return false;
            };
            Assert.False(form.ShutdownForTests().GetAwaiter().GetResult());
            Assert.Contains("Bạn vẫn muốn đóng ứng dụng?", question, StringComparison.Ordinal);
            Assert.Contains("gửi lại", question, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(0, posts.GetValueOrDefault(saved.Lap!.ReadId));
            queue.FailNextWrites = 0;
            queue.HoldWriteFault = null;
            form.PersistLocalForTests();
            Assert.Equal(0, posts.GetValueOrDefault(saved.Lap.ReadId));
        });
    }

    [Fact]
    public void Yes_closes_and_both_risks_are_named_together()
    {
        RunSta(() =>
        {
            var queue = new StaffTimingQueue(Temp());
            var user = Guid.NewGuid();
            var scope = Scope(user);
            queue.TryAppend(scope, "DISK", Now);
            queue.FailNextWrites = 1;
            queue.TryAppend(scope, "RAM", Now.AddMinutes(-1));
            queue.FailNextWrites = 20;
            queue.HoldWriteFault = new IOException("block-holds");
            var posts = new Dictionary<Guid, int>();
            using var api = new StaffApiClient("http://127.0.0.1:9", TimingHandler(posts));
            Ready(api, queue, user, scope).ObserveRemote(StaffCallKind.Forbidden, "thu hồi", true);
            using var form = Form(queue, api);
            string? question = null;
            form.ConfirmClose = message =>
            {
                question = message;
                return true;
            };
            Assert.True(form.ShutdownForTests().GetAwaiter().GetResult());
            Assert.Contains("Bạn vẫn muốn đóng ứng dụng?", question, StringComparison.Ordinal);
            Assert.Contains("bộ nhớ", question, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("gửi lại", question, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(posts);
        });
    }

    [Fact]
    public async Task An_unreadable_block_file_suppresses_only_that_queue()
    {
        var root = Temp();
        var setup = new StaffTimingQueue(root);
        var user = Guid.NewGuid();
        var blocked = Scope(user);
        var open = blocked with { CheckpointId = Guid.NewGuid(), ReaderId = "other-reader" };
        var first = setup.TryAppend(blocked, "OLD1", Now.AddMinutes(-9));
        var second = setup.TryAppend(blocked, "OLD2", Now.AddMinutes(-8));
        var control = setup.TryAppend(open, "OTHER", Now.AddMinutes(-7));
        var holdFile = Path.Combine(setup.DirectoryFor(blocked), "block-holds.json");
        var original = "[\"" + first.Lap!.ReadId.ToString("D") + "\",\"" + second.Lap!.ReadId.ToString("D") + "\"]";
        File.WriteAllText(holdFile, original);
        var posts = new Dictionary<Guid, int>();
        using var api = new StaffApiClient("http://127.0.0.1:9", TimingHandler(posts));
        var queue = new StaffTimingQueue(root);
        var controller = Ready(api, queue, user, blocked);
        using (new FileStream(holdFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var fresh = queue.TryAppend(blocked, "NEW", Now);
            Assert.True(fresh.Created);
            await controller.FlushAsync(CancellationToken.None);
            controller.State.BoundScope = open;
            await controller.FlushAsync(CancellationToken.None);
            queue.PersistRecoverable();
            Assert.Equal(0, posts.GetValueOrDefault(first.Lap.ReadId));
            Assert.Equal(0, posts.GetValueOrDefault(second.Lap.ReadId));
            Assert.Equal(0, posts.GetValueOrDefault(fresh.Lap!.ReadId));
            Assert.Equal(1, posts.GetValueOrDefault(control.Lap!.ReadId));
            Assert.Equal(StaffLapStatus.Pending, queue.List(blocked, StaffLapStatus.Pending).Single(item => item.ReadId == first.Lap.ReadId).Status);
        }

        Assert.Equal(original, File.ReadAllText(holdFile));
        var recovered = new StaffTimingQueue(root);
        var again = new Dictionary<Guid, int>();
        using var secondApi = new StaffApiClient("http://127.0.0.1:9", TimingHandler(again));
        var renewed = Ready(secondApi, recovered, user, blocked);
        await renewed.FlushAsync(CancellationToken.None);
        var added = recovered.TryAppend(blocked, "AFTER", Now.AddMinutes(1));
        await renewed.FlushAsync(CancellationToken.None);
        Assert.Equal(0, again.GetValueOrDefault(first.Lap.ReadId));
        Assert.Equal(0, again.GetValueOrDefault(second.Lap.ReadId));
        Assert.Equal(1, again.GetValueOrDefault(added.Lap!.ReadId));
        Assert.Equal(first.Lap.ObservedAtUtc, recovered.List(blocked).Single(item => item.ReadId == first.Lap.ReadId).ObservedAtUtc);
        Assert.Equal(second.Lap.ObservedAtUtc, recovered.List(blocked).Single(item => item.ReadId == second.Lap.ReadId).ObservedAtUtc);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{\"no\":1}")]
    public async Task A_damaged_block_file_is_kept_and_blocks_only_that_queue(string body)
    {
        var root = Temp();
        var setup = new StaffTimingQueue(root);
        var user = Guid.NewGuid();
        var blocked = Scope(user);
        var open = blocked with { ReaderId = "open-reader" };
        var lap = setup.TryAppend(blocked, "OLD", Now.AddMinutes(-3));
        setup.TryAppend(open, "FREE", Now.AddMinutes(-2));
        var holdFile = Path.Combine(setup.DirectoryFor(blocked), "block-holds.json");
        File.WriteAllText(holdFile, body);
        var posts = new Dictionary<Guid, int>();
        using var api = new StaffApiClient("http://127.0.0.1:9", TimingHandler(posts));
        var queue = new StaffTimingQueue(root);
        var controller = Ready(api, queue, user, blocked);
        await controller.FlushAsync(CancellationToken.None);
        queue.BlockPending(blocked);
        queue.PersistRecoverable();
        controller.State.BoundScope = open;
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(body, File.ReadAllText(holdFile));
        Assert.Equal(0, posts.GetValueOrDefault(lap.Lap!.ReadId));
        Assert.Equal(1, posts.Values.Sum());
        Assert.Contains("chưa được gửi", controller.State.StorageWarning, StringComparison.OrdinalIgnoreCase);
    }

    private static StaffMainForm Form(StaffTimingQueue queue, StaffApiClient? api = null)
    {
        api ??= new StaffApiClient("http://127.0.0.1:9", new QueueHandler(_ => Task.FromResult(Json(HttpStatusCode.OK, "{}"))));
        var form = new StaffMainForm(
            new OrganizerApiClient(new QueueHandler(_ => Task.FromResult(Json(HttpStatusCode.OK, "{}")))),
            api,
            queue,
            new ManualTime { Utc = Now },
            (_, _, _) => Task.FromResult<IReadOnlyList<StaffObservedTag>>([]));
        return form;
    }

    private static QueueHandler TimingHandler(Dictionary<Guid, int> posts)
        => new(request =>
        {
            if (!request.RequestUri!.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, "{}"));
            }

            using var document = JsonDocument.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
            var readId = document.RootElement.GetProperty("readId").GetGuid();
            posts[readId] = posts.GetValueOrDefault(readId) + 1;
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"outcome\":\"Accepted\",\"readId\":\"" + readId.ToString("D") + "\",\"eventId\":\"" + EventId.ToString("D") + "\",\"checkpointId\":\"" + CheckpointId.ToString("D") + "\"}"));
        });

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

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => 0;
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class QueueHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _send;

        public QueueHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) => _send = send;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _send(request);
    }
}
