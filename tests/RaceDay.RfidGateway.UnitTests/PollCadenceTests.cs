using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

/// <summary>
/// Nhịp 500 ms của vòng đọc đầu đọc thật, dùng chung cho WinForms và CLI.
/// Đồng hồ giả ghi từng lần nghỉ; đầu đọc giả đếm lệnh inventory.
/// </summary>
public class PollCadenceTests
{
    private const string Epc = "E200470833106026A8490109";
    private const string OtherEpc = "E200470833106026A8490110";
    private const string ReaderId = "ypd-202-192.168.1.1";
    private static readonly Guid RequestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly DateTime Observed = new(2026, 12, 7, 1, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Cadence = TimeSpan.FromMilliseconds(500);

    [Fact]
    public void The_Cadence_Is_500_Ms_And_The_Other_Waits_Keep_Their_Own_Values()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(500), Ypd202ReaderControlLoop.PollCadence);
        Assert.Equal(TimeSpan.FromSeconds(3), Ypd202ReaderControlLoop.AssignmentWindow);
        Assert.Equal(TimeSpan.FromSeconds(2), Ypd202ReaderControlLoop.ReconnectDelay);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), Ypd202InventoryExchange.DefaultBudget);
        Assert.Equal(TimeSpan.FromMilliseconds(600), Ypd202InventoryExchange.FrameGap);
        Assert.Equal(TimeSpan.FromSeconds(4), Ypd202Reader.ConnectTimeout);
    }

    [Fact]
    public async Task Checkpoint_Scan_Starts_At_Once_And_Rests_500_Ms_After_Each_Completed_Round()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(clock, trace) { WhenEmpty = Round.Empty(Ms(120)) };
        var commands = new ScriptedCommands(clock, trace) { WhenEmpty = Checkpoint() };

        await RunAsync(reader, commands, clock, maxPolls: 4);

        // Chu kỳ đầu không chờ: kéo lệnh và gửi inventory ở mốc 0.
        Assert.Equal(TimeSpan.Zero, commands.PollTimes[0]);
        Assert.Equal(TimeSpan.Zero, reader.StartedAt[0]);
        Assert.Equal(
            [
                "poll", "inventory", "rest:500",
                "poll", "inventory", "rest:500",
                "poll", "inventory", "rest:500",
                "poll", "inventory"
            ],
            trace);
        // Khoảng nghỉ tính từ lúc lượt trước hoàn tất, không tính từ lúc lượt trước bắt đầu.
        for (var i = 1; i < reader.StartedAt.Count; i++)
        {
            Assert.Equal(reader.EndedAt[i - 1] + Cadence, reader.StartedAt[i]);
        }

        Assert.Equal(1, reader.MaxInFlight);
    }

    [Fact]
    public async Task A_Round_With_Epc_Is_Processed_Before_The_Rest_And_Still_Rests_500_Ms()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(
            clock,
            trace,
            Round.Tags(Observed, Ms(90), Epc),
            Round.Tags(Observed.AddSeconds(1), Ms(90), OtherEpc),
            Round.Empty(Ms(90)));
        var commands = new ScriptedCommands(clock, trace) { WhenEmpty = Checkpoint() };
        var timing = new RecordingSender(clock, trace);

        await RunAsync(reader, commands, clock, maxPolls: 3, timing: timing);

        Assert.Equal(
            [
                "poll", "inventory", "timing:" + Epc, "rest:500",
                "poll", "inventory", "timing:" + OtherEpc, "rest:500",
                "poll", "inventory"
            ],
            trace);
        // Timing đi ngay khi lượt đọc xong, không chờ thêm 500 ms.
        Assert.Equal(reader.EndedAt[0], timing.SentAt[0]);
        Assert.Equal(reader.EndedAt[1], timing.SentAt[1]);
        Assert.Equal([Cadence, Cadence], clock.Delays);
    }

    [Fact]
    public async Task Waiting_For_A_Command_Polls_RaceDay_Every_500_Ms_And_Leaves_The_Antenna_Idle()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(clock, trace);
        var commands = new ScriptedCommands(clock, trace) { WhenEmpty = Checkpoint() };
        var connects = 0;

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ =>
            {
                connects++;
                return Task.FromResult<IYpd202Session>(reader);
            },
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 5,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock);

        Assert.Equal(0, connects);
        Assert.Equal(0, reader.InventoryCommands);
        Assert.Equal(5, result.CheckpointSkipped);
        Assert.Equal(
            ["poll", "rest:500", "poll", "rest:500", "poll", "rest:500", "poll", "rest:500", "poll"],
            trace);
        Assert.Equal([Ms(0), Ms(500), Ms(1000), Ms(1500), Ms(2000)], commands.PollTimes);
    }

    [Fact]
    public async Task Hold_After_Confirm_Polls_Every_500_Ms_Without_Inventory()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(clock, trace);
        var commands = new ScriptedCommands(clock, trace) { WhenEmpty = Hold() };

        var result = await RunAsync(reader, commands, clock, maxPolls: 4);

        Assert.Equal(0, reader.InventoryCommands);
        Assert.Equal(4, result.HeldPolls);
        Assert.Equal(["poll", "rest:500", "poll", "rest:500", "poll", "rest:500", "poll"], trace);
    }

    [Fact]
    public async Task Assignment_Reads_At_Once_Rests_500_Ms_Between_Rounds_And_While_Waiting_For_Confirm()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(
            clock,
            trace,
            Round.Empty(Ms(100)),
            Round.Tags(Observed, Ms(100), Epc));
        var commands = new ScriptedCommands(clock, trace) { WhenEmpty = Assign() };

        await RunAsync(reader, commands, clock, maxPolls: 5);

        Assert.Equal(
            [
                "poll", "inventory", "rest:500",
                "poll", "inventory", "post:1", "rest:500",
                // Đã giữ EPC: chỉ còn kéo lệnh RaceDay mỗi 500 ms, anten nghỉ.
                "poll", "rest:500",
                "poll", "rest:500",
                "poll"
            ],
            trace);
        Assert.Equal(TimeSpan.Zero, reader.StartedAt[0]);
        Assert.Equal(Ms(600), reader.StartedAt[1]);
        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(1, reader.MaxInFlight);
    }

    [Fact]
    public async Task Every_Cycle_Rests_Exactly_Once_Across_All_Modes()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(clock, trace) { WhenEmpty = Round.Tags(Observed, Ms(70), Epc) };
        var scanning = false;
        var commands = new ScriptedCommands(
            clock,
            trace,
            Checkpoint(),   // chờ lệnh
            Assign(),       // đọc gán, có EPC
            Assign(),       // chờ Organizer xác nhận
            Hold(),         // đã xác nhận
            Checkpoint(),   // Organizer đã bật quét
            Checkpoint())
        {
            BeforePoll = poll => scanning = poll >= 5
        };

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            new RecordingSender(clock, trace),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 6,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => scanning,
            clock: clock);

        // Một chu kỳ có cả kéo lệnh và đọc đầu đọc vẫn chỉ nghỉ một lần.
        var cycles = Cycles(trace);
        Assert.Equal(6, cycles.Count);
        for (var i = 0; i < cycles.Count - 1; i++)
        {
            Assert.Equal(1, cycles[i].Count(item => item.StartsWith("rest:", StringComparison.Ordinal)));
            Assert.Equal("rest:500", cycles[i][^1]);
        }

        Assert.All(cycles, cycle => Assert.True(cycle.Count(item => item == "inventory") <= 1));
        Assert.All(clock.Delays, delay => Assert.Equal(Cadence, delay));
        Assert.Equal(5, clock.Delays.Count);
        Assert.Equal(3, reader.InventoryCommands);
    }

    [Fact]
    public async Task Stop_During_The_Rest_Ends_The_Loop_And_Closes_The_Reader()
    {
        var clock = new BlockingClock();
        var reader = new FakeReader(new FakeClock(), Round.Empty(Ms(10)));
        var commands = new ScriptedCommands { WhenEmpty = Checkpoint() };
        using var stop = new CancellationTokenSource();

        var run = Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: null,
            stop.Token,
            _ => { },
            clock: clock);

        await clock.Resting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(run.IsCompleted);
        stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal([Cadence], clock.Delays);
        Assert.Equal(1, reader.InventoryCommands);
        Assert.Equal(1, commands.Polls);
        Assert.True(reader.Disposed);
    }

    [Fact]
    public async Task Stop_During_The_Rest_Is_A_Clean_Stop_For_The_Gateway_Session()
    {
        var clock = new BlockingClock();
        var reader = new FakeReader(new FakeClock());
        var commands = new ScriptedCommands { WhenEmpty = Hold() };
        using var stop = new CancellationTokenSource();

        var run = GatewaySession.RunAsync(
            Options(),
            stop.Token,
            _ => { },
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: new RecordingSender(),
            clock: clock);

        await clock.Resting.WaitAsync(TimeSpan.FromSeconds(5));
        stop.Cancel();
        var result = await run.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(0, result.ExitCode);
        Assert.Equal("Đã dừng RFID Gateway.", result.Message);
    }

    [Fact]
    public async Task The_Real_Clock_Rest_Is_Cancelled_Without_Waiting_It_Out()
    {
        var clock = new StopwatchControlClock();
        using var stop = new CancellationTokenSource();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var rest = clock.Delay(TimeSpan.FromSeconds(30), stop.Token);
        stop.CancelAfter(TimeSpan.FromMilliseconds(20));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rest);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Nghỉ {watch.Elapsed}.");
    }

    [Fact]
    public async Task The_Real_Reader_Refuses_A_Second_Inventory_While_One_Is_Pending()
    {
        var stream = new ScriptedReaderStream();
        using var reader = new Ypd202Reader(stream, () => stream.Ready);
        using var stop = new CancellationTokenSource();

        // Đầu đọc chưa trả lời lệnh thứ nhất.
        var first = reader.InventoryOnceAsync(stop.Token, TimeSpan.FromSeconds(30));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1)));

        Assert.Single(stream.Commands);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);

        // Lệnh trước đã kết thúc thì lệnh sau được gửi.
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Epc),
            ScriptedReaderStream.EndFrame()));
        var next = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1));
        Assert.Equal(Epc, Assert.Single(next.Observations).Epc);
        Assert.Equal(2, stream.Commands.Count);
    }

    [Fact]
    public async Task A_Lost_Reader_Waits_The_Reconnect_Delay_Not_The_500_Ms_Cadence()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock) { WhenEmpty = Round.Empty(Ms(40)) };
        using var stop = new CancellationTokenSource();
        var commands = new ScriptedCommands(clock, null)
        {
            WhenEmpty = Checkpoint(),
            BeforePoll = poll =>
            {
                if (poll == 4)
                {
                    stop.Cancel();
                }
            }
        };
        var logs = new List<string>();
        var connects = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ypd202ReaderControlLoop.RunAsync(
            _ =>
            {
                connects++;
                return connects == 1
                    ? Task.FromException<IYpd202Session>(new IOException("reset"))
                    : Task.FromResult<IYpd202Session>(reader);
            },
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: null,
            stop.Token,
            logs.Add,
            clock: clock));

        Assert.Equal([Ypd202ReaderControlLoop.ReconnectDelay, Cadence, Cadence], clock.Delays);
        Assert.Equal(2, connects);
        Assert.Equal(2, reader.InventoryCommands);
        Assert.Contains(logs, line => line.Contains("Mất kết nối đầu đọc", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Failed_RaceDay_Poll_Rests_500_Ms_And_Retries_Without_Touching_The_Reader()
    {
        var trace = new List<string>();
        var clock = new FakeClock(trace);
        var reader = new FakeReader(clock, trace) { WhenEmpty = Round.Empty(Ms(30)) };
        var commands = new ScriptedCommands(clock, trace)
        {
            WhenEmpty = Checkpoint(),
            PollFailure = poll => poll switch
            {
                1 => new HttpRequestException("RaceDay không phản hồi"),
                // HttpClient hết giờ ném TaskCanceledException dù Gateway chưa bị dừng.
                2 => new TaskCanceledException("HTTP timeout"),
                _ => null
            }
        };
        var logs = new List<string>();

        await RunAsync(reader, commands, clock, maxPolls: 1, log: logs.Add);

        Assert.Equal(["poll", "rest:500", "poll", "rest:500", "poll", "inventory"], trace);
        Assert.Equal(1, reader.InventoryCommands);
        Assert.Equal(2, logs.Count(line => line.Contains("Không kéo được lệnh đọc", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_Session_Uses_500_Ms_Whatever_PollIntervalMs_Says()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock) { WhenEmpty = Round.Empty(Ms(25)) };
        var commands = new ScriptedCommands(clock, null) { WhenEmpty = Checkpoint() };
        var logs = new List<string>();

        // File cấu hình cũ còn 1200 ms. CLI và WinForms cùng đi qua GatewaySession.
        var result = await GatewaySession.RunAsync(
            Options(pollIntervalMs: 1200),
            CancellationToken.None,
            logs.Add,
            maxPolls: 4,
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: new RecordingSender(),
            clock: clock);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal([Cadence, Cadence, Cadence], clock.Delays);
        Assert.Equal(4, reader.InventoryCommands);
        Assert.Contains(logs, line => line.Contains("nghỉ 500 ms", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Reader:PollIntervalMs = 1200", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cli_Path_Over_A_Real_Socket_And_The_Real_Clock_Rests_About_500_Ms_Between_Commands()
    {
        // Đường CLI: GatewaySession không truyền allowCheckpointTiming, không truyền đồng hồ, nối TCP thật.
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var commandLength = Ypd202Protocol.BuildFrame(Ypd202Protocol.HostType, Ypd202Protocol.InventoryCommand, []).Length;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var received = new List<TimeSpan>();
        var answered = new List<TimeSpan>();
        using var serverStop = new CancellationTokenSource();
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync(serverStop.Token);
            var stream = client.GetStream();
            var buffer = new byte[commandLength];
            while (true)
            {
                var filled = 0;
                while (filled < buffer.Length)
                {
                    var count = await stream.ReadAsync(buffer.AsMemory(filled), serverStop.Token);
                    if (count == 0)
                    {
                        return;
                    }

                    filled += count;
                }

                lock (received)
                {
                    received.Add(watch.Elapsed);
                }

                await stream.WriteAsync(
                    ScriptedReaderStream.Concat(ScriptedReaderStream.EpcFrame(Epc), ScriptedReaderStream.EndFrame()),
                    serverStop.Token);
                lock (received)
                {
                    answered.Add(watch.Elapsed);
                }
            }
        });
        var commands = new ScriptedCommands { WhenEmpty = Checkpoint() };
        var timing = new RecordingSender();

        var result = await GatewaySession.RunAsync(
            Options(port: port),
            CancellationToken.None,
            _ => { },
            maxPolls: 3,
            commands: commands,
            timing: timing);
        serverStop.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            await server;
        }
        catch (OperationCanceledException)
        {
        }

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(3, received.Count);
        // Một BIB đứng yên ba lượt chỉ tạo một timing.
        Assert.Equal(Epc, Assert.Single(timing.Reads).TagId);
        for (var i = 1; i < received.Count; i++)
        {
            var rest = received[i] - answered[i - 1];
            Assert.True(rest >= TimeSpan.FromMilliseconds(450), $"Nghỉ {rest.TotalMilliseconds:0} ms trước lệnh {i + 1}.");
            Assert.True(rest < TimeSpan.FromSeconds(3), $"Nghỉ {rest.TotalMilliseconds:0} ms trước lệnh {i + 1}.");
        }
    }

    [Fact]
    public async Task A_Repeating_State_Line_Is_Logged_Once_At_The_500_Ms_Cadence()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock);
        var commands = new ScriptedCommands(clock, null) { WhenEmpty = Checkpoint() };
        var logs = new List<string>();

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 40,
            CancellationToken.None,
            logs.Add,
            allowCheckpointTiming: () => false,
            clock: clock);

        Assert.Single(logs);
        Assert.Contains("Chưa bật quét checkpoint", logs[0]);
    }

    private static Task<ReaderControlRunResult> RunAsync(
        FakeReader reader,
        ScriptedCommands commands,
        FakeClock clock,
        int maxPolls,
        RecordingSender? timing = null,
        Action<string>? log = null) =>
        Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing ?? new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls,
            CancellationToken.None,
            log ?? (_ => { }),
            clock: clock);

    private static List<List<string>> Cycles(List<string> trace)
    {
        var cycles = new List<List<string>>();
        foreach (var item in trace)
        {
            if (item == "poll")
            {
                cycles.Add([]);
            }

            cycles[^1].Add(item);
        }

        return cycles;
    }

    private static RfidCommandPoll Checkpoint() =>
        new("checkpoint", null, "checkpoint", null, null, ReaderId, []);

    private static RfidCommandPoll Hold() =>
        new("hold", RequestId, "Confirmed", null, RegistrationId, ReaderId, []);

    private static RfidCommandPoll Assign() =>
        new("assign", RequestId, "Reading", null, RegistrationId, ReaderId, []);

    private static GatewayRuntimeOptions Options(int pollIntervalMs = 1200, int port = 8899) =>
        new(
            "http://localhost:5080",
            "dev-rfid-gateway-key",
            "/timing-reads",
            "/read-requests",
            ReaderId,
            "127.0.0.1",
            port,
            TimeSpan.FromMilliseconds(pollIntervalMs),
            15);

    private static TimeSpan Ms(int value) => TimeSpan.FromMilliseconds(value);
}
