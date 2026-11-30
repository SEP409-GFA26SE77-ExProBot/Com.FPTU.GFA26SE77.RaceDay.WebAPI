using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class OrganizerWorkflowTests
{
    private const string Code = "pairing-code-sample";
    private const string OldKey = "old-service-key-value";
    private const string NewKey = "new-service-key-value";
    private const string ReaderId = "rd-00112233445566778899aabbccddeeff";

    [Fact]
    public void Read_request_rules_follow_the_api_statuses()
    {
        Assert.True(RfidReadRequestRules.CanConfirm("Observed", ["E20000112233445566778899"]));
        Assert.False(RfidReadRequestRules.CanConfirm("Observed", ["E200", "E201"]));
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", ["E20000112233445566778899"]));
        Assert.True(RfidReadRequestRules.CanCancel("NoTag"));
        Assert.False(RfidReadRequestRules.CanCancel("Confirmed"));
        Assert.False(RfidReadRequestRules.CanCancel("Expired"));
        Assert.True(RfidReadRequestRules.CanRetry("Expired"));
        Assert.True(RfidReadRequestRules.CanRetry("Ambiguous"));
        Assert.False(RfidReadRequestRules.CanRetry("Pending"));
        Assert.Contains("hết hạn", RfidReadRequestRules.Describe("Expired"));
    }

    [Fact]
    public void Failure_messages_match_session_permission_and_reader_states()
    {
        Assert.Equal(OrganizerFailureKind.SessionExpired, OrganizerFailures.FromHttp(401, null).Kind);
        Assert.Equal(OrganizerFailureKind.SessionExpired, OrganizerFailures.FromHttp(400, "Cần đăng nhập.").Kind);
        Assert.Equal(OrganizerFailureKind.Forbidden, OrganizerFailures.FromHttp(400, "Bạn không phải chủ giải này.").Kind);
        Assert.Equal(OrganizerFailureKind.Forbidden, OrganizerFailures.FromHttp(400, "Chỉ chủ giải hoặc Race-staff Active mới xem timeline.").Kind);
        Assert.Equal(OrganizerFailureKind.ReadExpired, OrganizerFailures.FromHttp(400, "Yêu cầu đọc đã hết hạn.").Kind);
        Assert.Equal(OrganizerFailureKind.ReaderNotReady, OrganizerFailures.FromHttp(400, "Đầu đọc chưa được ghép.").Kind);
        Assert.Equal(OrganizerFailureKind.ReaderNotReady, OrganizerFailures.FromHttp(400, "Đầu đọc đã bị thu hồi.").Kind);
        Assert.Equal(OrganizerFailureKind.Conflict, OrganizerFailures.FromHttp(409, "Đầu đọc đang có yêu cầu đọc chưa kết thúc.").Kind);
        Assert.Equal(OrganizerFailureKind.Offline, OrganizerFailures.FromTransport(new HttpRequestException("down"), CancellationToken.None).Kind);
        Assert.Equal(
            OrganizerFailureKind.Cancelled,
            OrganizerFailures.FromTransport(new TaskCanceledException(), new CancellationToken(canceled: true)).Kind);
        Assert.Equal(
            OrganizerFailureKind.Other,
            OrganizerFailures.FromHttp(400, "Mã ghép không hợp lệ hoặc đã hết hạn.").Kind);
    }

    [Fact]
    public void Changing_the_selection_drops_the_previous_generation()
    {
        var generation = new SelectionGeneration();
        var first = generation.Current;
        var second = generation.Invalidate();
        Assert.False(generation.IsCurrent(first));
        Assert.True(generation.IsCurrent(second));
        var third = generation.Current;
        generation.Invalidate();
        Assert.False(generation.IsCurrent(third));
    }

    [Fact]
    public void The_same_config_cannot_start_twice()
    {
        var gate = new GatewayRunGate();
        var path = Path.Combine(Path.GetTempPath(), "race-day-gate", "start.json");
        Assert.True(gate.TryEnter(path, ReaderId, out _));
        Assert.False(gate.TryEnter(path, "rd-ffffffffffffffffffffffffffffffff", out var sameFile));
        Assert.Contains("đang chạy", sameFile);
        var other = Path.Combine(Path.GetTempPath(), "race-day-gate", "finish.json");
        Assert.False(gate.TryEnter(other, ReaderId, out var sameReader));
        Assert.Contains(ReaderId, sameReader);
        gate.Exit(path);
        Assert.True(gate.TryEnter(other, ReaderId, out _));
    }

    [Fact]
    public async Task Redeem_then_save_is_readable_by_the_cli_loader_and_hides_the_key()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "start.json");
        var draft = ValidDraft(OldKey, "ypd-202-start");
        var result = await GatewayPairingWorkflow.CompleteAsync(
            draft,
            path,
            Code,
            (_, _) => Task.FromResult(new GatewayPairingRedeemResult(true, ReaderId, NewKey, null)),
            GatewayConfigStore.TrySave,
            CancellationToken.None);

        Assert.True(result.Saved);
        Assert.Equal(ReaderId, result.ReaderId);
        Assert.DoesNotContain(Code, result.Message);
        Assert.DoesNotContain(NewKey, result.Message);
        var loaded = GatewayConfigLoader.Load(path, dir.Path, dir.Path);
        Assert.Equal(ReaderId, loaded.Options.ReaderId);
        Assert.Equal(NewKey, loaded.Options.ServiceKey);
        Assert.Equal("10.0.0.10", loaded.Options.Host);
        Assert.Equal(8899, loaded.Options.Port);
        Assert.DoesNotContain(NewKey, string.Join(Environment.NewLine, loaded.DescribeStartup()));
    }

    [Fact]
    public async Task A_failed_save_keeps_the_old_file_and_asks_for_reissue()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "finish.json");
        GatewayConfigStore.Save(path, ValidDraft(OldKey, "ypd-202-finish"));
        var before = File.ReadAllText(path);
        var draft = GatewayConfigLoader.ReadObject(path);

        var result = await GatewayPairingWorkflow.CompleteAsync(
            draft,
            path,
            Code,
            (_, _) => Task.FromResult(new GatewayPairingRedeemResult(true, ReaderId, NewKey, null)),
            (_, _) => new IOException("disk full " + NewKey),
            CancellationToken.None);

        Assert.False(result.Saved);
        Assert.True(result.NeedsReissue);
        Assert.Equal(ReaderId, result.ReaderId);
        Assert.Contains("cấp lại", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(ReaderId, result.Message);
        Assert.DoesNotContain(Code, result.Message);
        Assert.DoesNotContain(NewKey, result.Message);
        Assert.DoesNotContain(OldKey, result.Message);
        Assert.Equal(before, File.ReadAllText(path));
        Assert.Equal("ypd-202-finish", GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId"));
        Assert.Equal(OldKey, GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey"));
    }

    [Fact]
    public void Ui_preferences_do_not_store_secrets()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "organizer-ui.json");
        var prefs = new OrganizerUiPreferences
        {
            BaseUrl = "http://localhost:5080",
            Username = "cuong.le",
            ConfigPath = Path.Combine(dir.Path, "start.json")
        };
        prefs.Save(path);
        var text = File.ReadAllText(path);
        Assert.Contains("cuong.le", text);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("accessToken", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("serviceKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pairingCode", text, StringComparison.OrdinalIgnoreCase);
        var loaded = OrganizerUiPreferences.Load(path);
        Assert.Equal("cuong.le", loaded.Username);
        Assert.Equal(prefs.ConfigPath, loaded.ConfigPath);
    }

    [Fact]
    public async Task Stopping_the_session_cancels_io_and_disposes_the_reader()
    {
        using var cts = new CancellationTokenSource();
        var session = new CancelSession(cts);
        var links = new List<bool>();
        var options = new GatewayRuntimeOptions(
            "http://localhost:5080",
            NewKey,
            "/api/v1/race-monitoring/timing-reads",
            "/api/v1/race-monitoring/rfid/read-requests",
            ReaderId,
            "127.0.0.1",
            8899,
            TimeSpan.FromMilliseconds(50),
            15);
        var result = await GatewaySession.RunAsync(
            options,
            cts.Token,
            log: _ => { },
            connect: _ => Task.FromResult<IYpd202Session>(session),
            commands: new CheckpointCommands(),
            timing: new IdleTiming(),
            readerConnected: links.Add);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("Đã dừng RFID Gateway.", result.Message);
        Assert.DoesNotContain(NewKey, result.Message);
        Assert.True(session.Disposed);
        Assert.Contains(false, links);
    }

    private static JsonObject ValidDraft(string serviceKey, string readerId)
    {
        var draft = new JsonObject();
        GatewayPairingWorkflow.PrepareDraft(draft, "http://localhost:5080", "10.0.0.10", 8899);
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", serviceKey);
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", readerId);
        return draft;
    }

    private sealed class CancelSession(CancellationTokenSource cancellation) : IYpd202Session
    {
        public bool Disposed { get; private set; }

        public async Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new Ypd202InventoryResult([], "Confirmed");
        }

        public void Dispose() => Disposed = true;
    }

    private sealed class CheckpointCommands : IRfidCommandClient
    {
        public Task<RfidCommandPoll> PollAsync(string readerId, Guid? requestId, CancellationToken cancellationToken) =>
            Task.FromResult(new RfidCommandPoll("checkpoint", null, null, null, null, readerId, []));

        public Task PostObservationsAsync(
            Guid requestId,
            string readerId,
            IReadOnlyList<RfidObservedTag> tags,
            CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class IdleTiming : ITimingReadSender
    {
        public Task<TimingReadAck> SendAsync(TimingRead read, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Test hủy không gửi timing-reads.");
    }

    private sealed class TempDir : IDisposable
    {
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-organizer-" + Guid.NewGuid().ToString("N"));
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
