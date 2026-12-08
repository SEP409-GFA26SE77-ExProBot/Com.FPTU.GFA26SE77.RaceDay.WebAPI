using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

/// <summary>
/// WinForms nối <see cref="CheckpointScanSwitch"/> vào <see cref="GatewaySession"/> qua allowCheckpointTiming.
/// Các test này chạy đúng tổ hợp đó, không qua giao diện.
/// </summary>
public class CheckpointScanSwitchTests
{
    private const string Epc = "E200470833106026A8490109";
    private const string OtherEpc = "E200470833106026A8490110";
    private const string ReaderId = "ypd-202-192.168.1.1";
    private static readonly Guid RequestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly DateTime Observed = new(2026, 12, 7, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_Session_Opens_With_Scanning_Off_And_Only_Its_Own_Reader_Can_Turn_It_On()
    {
        var scan = new CheckpointScanSwitch();
        Assert.False(scan.Enabled);
        Assert.False(scan.AllowsTiming());
        // Gateway chưa chạy thì không có gì để bật.
        Assert.False(scan.TryEnable(ReaderId));
        Assert.False(scan.Enabled);

        scan.Open(ReaderId);
        Assert.False(scan.Enabled);
        Assert.False(scan.TryEnable("ypd-202-192.168.1.2"));
        Assert.False(scan.TryEnable(null));
        Assert.False(scan.TryEnable(" "));
        Assert.False(scan.Enabled);

        Assert.True(scan.TryEnable(" " + ReaderId.ToUpperInvariant() + " "));
        Assert.True(scan.Enabled);
        Assert.True(scan.AllowsTiming());

        // Dừng Gateway rồi chạy lại: phiên mới lại ở trạng thái chờ.
        scan.Close();
        Assert.False(scan.Enabled);
        Assert.Null(scan.ReaderId);
        scan.Open(ReaderId);
        Assert.False(scan.Enabled);
        Assert.Equal(ReaderId, scan.ReaderId);

        // Mở phiên mới khi phiên cũ đang quét cũng tắt quyền quét.
        Assert.True(scan.TryEnable(ReaderId));
        scan.Open(ReaderId);
        Assert.False(scan.Enabled);
    }

    [Fact]
    public async Task No_Inventory_And_No_Timing_Before_The_Organizer_Turns_Scanning_On()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock) { WhenEmpty = Round.Tags(Observed, Ms(20), Epc) };
        // RaceDay trả checkpoint ngay khi Gateway vừa mở.
        var commands = new ScriptedCommands(clock, null) { WhenEmpty = Checkpoint() };
        var timing = new RecordingSender();
        var scan = new CheckpointScanSwitch();
        scan.Open(ReaderId);
        var connects = 0;
        var logs = new List<string>();

        var result = await GatewaySession.RunAsync(
            Options(),
            CancellationToken.None,
            logs.Add,
            maxPolls: 20,
            connect: _ =>
            {
                connects++;
                return Task.FromResult<IYpd202Session>(reader);
            },
            commands: commands,
            timing: timing,
            allowCheckpointTiming: scan.AllowsTiming,
            clock: clock);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(20, commands.Polls);
        Assert.Equal(0, connects);
        Assert.Equal(0, reader.InventoryCommands);
        Assert.Empty(timing.Reads);
        Assert.Contains(logs, line => line.Contains("Chưa bật quét checkpoint", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Checkpoint_Poll_After_Assign_Cancel_Or_Expiry_Does_Not_Start_Scanning()
    {
        foreach (var ended in new[] { "Cancelled", "Expired" })
        {
            var clock = new FakeClock();
            // Thẻ vẫn nằm trên đầu đọc sau khi yêu cầu kết thúc.
            var reader = new FakeReader(clock, Round.Tags(Observed, Ms(20), Epc));
            var commands = new ScriptedCommands(
                clock,
                null,
                Checkpoint(),
                Assign(),
                Assign(status: "Observed"),
                new RfidCommandPoll("checkpoint", RequestId, ended, null, RegistrationId, ReaderId, [Epc]))
            {
                WhenEmpty = Checkpoint()
            };
            var timing = new RecordingSender();
            var scan = new CheckpointScanSwitch();
            scan.Open(ReaderId);

            await GatewaySession.RunAsync(
                Options(),
                CancellationToken.None,
                _ => { },
                maxPolls: 12,
                connect: _ => Task.FromResult<IYpd202Session>(reader),
                commands: commands,
                timing: timing,
                allowCheckpointTiming: scan.AllowsTiming,
                clock: clock);

            // Chỉ có một lệnh inventory, là lượt đọc gán.
            Assert.Equal(1, reader.InventoryCommands);
            Assert.Empty(timing.Reads);
            Assert.False(scan.Enabled);
        }
    }

    [Fact]
    public async Task Hold_After_Confirm_Then_Checkpoint_Still_Waits_For_The_Organizer()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(20), Epc));
        var commands = new ScriptedCommands(
            clock,
            null,
            Assign(),
            Hold(),
            Hold())
        {
            // Ví dụ yêu cầu AwaitingCheckpoint bị xóa ở phía RaceDay mà Organizer chưa bấm bật quét tại máy này.
            WhenEmpty = Checkpoint()
        };
        var timing = new RecordingSender();
        var scan = new CheckpointScanSwitch();
        scan.Open(ReaderId);

        await GatewaySession.RunAsync(
            Options(),
            CancellationToken.None,
            _ => { },
            maxPolls: 10,
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: timing,
            allowCheckpointTiming: scan.AllowsTiming,
            clock: clock);

        Assert.Equal(1, reader.InventoryCommands);
        Assert.Empty(timing.Reads);
    }

    [Fact]
    public async Task After_Scanning_Is_On_Two_Bibs_Are_Recorded_And_One_Pass_Is_Not_Recorded_Twice()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            // BIB thứ nhất đứng trong vùng đọc ba lượt liền.
            Round.Tags(Observed, Ms(60), Epc),
            Round.Tags(Observed.AddMilliseconds(560), Ms(60), Epc),
            Round.Tags(Observed.AddMilliseconds(1120), Ms(60), Epc),
            Round.Empty(Ms(60)),
            // BIB thứ hai đi qua.
            Round.Tags(Observed.AddMilliseconds(2240), Ms(60), OtherEpc),
            Round.Tags(Observed.AddMilliseconds(2800), Ms(60), OtherEpc),
            Round.Empty(Ms(60)));
        var scan = new CheckpointScanSwitch();
        scan.Open(ReaderId);
        var commands = new ScriptedCommands(clock, null)
        {
            WhenEmpty = Checkpoint(),
            BeforePoll = poll =>
            {
                // Ba lần kéo lệnh đầu Gateway chỉ chờ. Sau đó Organizer bấm Bật quét checkpoint thành công.
                if (poll == 4)
                {
                    Assert.True(scan.TryEnable(ReaderId));
                }
            }
        };
        var timing = new RecordingSender(clock);
        var logs = new List<string>();

        var result = await GatewaySession.RunAsync(
            Options(),
            CancellationToken.None,
            logs.Add,
            maxPolls: 10,
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: timing,
            allowCheckpointTiming: scan.AllowsTiming,
            clock: clock);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(7, reader.InventoryCommands);
        // Lệnh inventory đầu tiên chỉ đi sau khi đã bật quét, ở lần kéo lệnh thứ tư.
        Assert.Equal(TimeSpan.FromMilliseconds(1500), reader.StartedAt[0]);
        Assert.Equal([Epc, OtherEpc], timing.Reads.Select(read => read.TagId).ToArray());
        Assert.All(timing.Reads, read => Assert.Equal(ReaderId, read.ReaderId));
        Assert.Equal(3, logs.Count(line => line.StartsWith("[suppress]", StringComparison.Ordinal)));
        Assert.Equal(1, reader.MaxInFlight);
    }

    [Fact]
    public async Task A_Bib_Assigned_In_This_Session_Is_Recorded_On_Its_First_Pass_After_Scanning_Starts()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Tags(Observed, Ms(40), Epc),
            Round.Tags(Observed.AddSeconds(5), Ms(40), Epc),
            Round.Tags(Observed.AddSeconds(6), Ms(40), Epc));
        var scan = new CheckpointScanSwitch();
        scan.Open(ReaderId);
        var commands = new ScriptedCommands(
            clock,
            null,
            Assign(),
            Assign(status: "Observed"),
            Hold(),
            Hold())
        {
            WhenEmpty = Checkpoint(),
            BeforePoll = poll =>
            {
                if (poll == 5)
                {
                    scan.TryEnable(ReaderId);
                }
            }
        };
        var timing = new RecordingSender();

        await GatewaySession.RunAsync(
            Options(),
            CancellationToken.None,
            _ => { },
            maxPolls: 6,
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: timing,
            allowCheckpointTiming: scan.AllowsTiming,
            clock: clock);

        // Lượt gán không tạo timing. Lần đi qua sau khi bật quét được ghi một lần, lượt kế tiếp bị chặn lặp.
        Assert.Equal(3, reader.InventoryCommands);
        var read = Assert.Single(timing.Reads);
        Assert.Equal(Epc, read.TagId);
        Assert.Equal(Observed.AddSeconds(5), read.ObservedAtUtc);
    }

    [Fact]
    public void Scan_Start_Targets_The_Running_Session_And_Is_Blocked_By_An_Open_Assignment()
    {
        var local = AssignmentSessionPolicy.PlanScanStart(true, "rd-1", "rd-2", null, null);
        Assert.Equal(ScanStartKind.LocalSession, local.Kind);
        Assert.Equal("rd-1", local.ReaderId);

        // Yêu cầu đã kết thúc không chặn.
        Assert.Equal(
            ScanStartKind.LocalSession,
            AssignmentSessionPolicy.PlanScanStart(true, "rd-1", "rd-1", "Confirmed", "rd-1").Kind);
        Assert.Equal(
            ScanStartKind.LocalSession,
            AssignmentSessionPolicy.PlanScanStart(true, "rd-1", "rd-1", "Cancelled", "rd-1").Kind);

        foreach (var open in new[] { "Pending", "Reading", "Observed", "Ambiguous", "NoTag" })
        {
            var blocked = AssignmentSessionPolicy.PlanScanStart(true, "rd-1", "rd-1", open, "RD-1");
            Assert.Equal(ScanStartKind.Rejected, blocked.Kind);
            Assert.Contains("yêu cầu gán chưa kết thúc", blocked.Message);
        }

        // Yêu cầu đang mở trên đầu đọc khác không chặn đầu đọc của phiên.
        Assert.Equal(
            ScanStartKind.LocalSession,
            AssignmentSessionPolicy.PlanScanStart(true, "rd-1", "rd-1", "Observed", "rd-2").Kind);

        // Gateway dừng: lệnh chỉ lên RaceDay, không cấp quyền quét tại máy.
        var remote = AssignmentSessionPolicy.PlanScanStart(false, null, "rd-2", null, null);
        Assert.Equal(ScanStartKind.ServerOnly, remote.Kind);
        Assert.Equal("rd-2", remote.ReaderId);
        Assert.Contains("đang dừng", remote.Message);

        Assert.Equal(ScanStartKind.Rejected, AssignmentSessionPolicy.PlanScanStart(false, null, " ", null, null).Kind);
    }

    [Fact]
    public void A_Scanning_Reader_Reports_Busy_In_The_Assign_Tab()
    {
        var scan = new CheckpointScanSwitch();
        scan.Open(ReaderId);
        Assert.False(AssignmentSessionPolicy.IsScanBusy(gatewayRunning: true, scan.Enabled));
        Assert.Null(AssignmentSessionPolicy.RejectRead(true, ReaderId, ReaderId, true, false, null));

        scan.TryEnable(ReaderId);
        var busy = AssignmentSessionPolicy.IsScanBusy(gatewayRunning: true, scan.Enabled);
        Assert.True(busy);
        Assert.Equal(
            AssignmentSessionPolicy.ScanBusyMessage,
            AssignmentSessionPolicy.RejectRead(true, ReaderId, ReaderId, true, busy, null));
    }

    private static RfidCommandPoll Checkpoint() =>
        new("checkpoint", null, "checkpoint", null, null, ReaderId, []);

    private static RfidCommandPoll Hold() =>
        new("hold", RequestId, "Confirmed", null, RegistrationId, ReaderId, [Epc]);

    private static RfidCommandPoll Assign(string status = "Reading") =>
        new("assign", RequestId, status, null, RegistrationId, ReaderId, []);

    private static GatewayRuntimeOptions Options() =>
        new(
            "http://localhost:5080",
            "dev-rfid-gateway-key",
            "/timing-reads",
            "/read-requests",
            ReaderId,
            "127.0.0.1",
            8899,
            TimeSpan.FromMilliseconds(1200),
            15);

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);
}
