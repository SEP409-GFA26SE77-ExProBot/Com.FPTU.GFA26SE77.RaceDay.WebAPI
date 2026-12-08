using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class CheckpointPowerTests
{
    private const string Epc = "E200470833106026A8490109";
    private const string ReaderId = "ypd-202-192.168.1.1";
    private static readonly DateTime Observed = new(2026, 12, 7, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_Demo_Reader_Does_Not_Claim_A_Verified_Power_Command()
    {
        Assert.False(typeof(IRfPowerSession).IsAssignableFrom(typeof(Ypd202Reader)));
    }

    [Fact]
    public async Task Checkpoint_Scan_Sets_23_Dbm_Then_Reads_It_Back_And_Assignment_Does_Not()
    {
        var clock = new FakeClock();
        var session = new PowerSession(clock) { Dbm = 20 };
        var reports = new List<CheckpointPowerReport>();
        var timing = new RecordingSender();

        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(session),
            new ScriptedCommands { WhenEmpty = Checkpoint() },
            timing,
            ReaderId,
            TimeSpan.Zero,
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 2,
            CancellationToken.None,
            _ => { },
            clock: clock,
            powerReport: reports.Add);

        Assert.Equal(23, session.Dbm);
        Assert.Equal(1, session.Sets);
        Assert.Equal(2, session.Reads);
        Assert.Equal(2, session.Inventories);
        Assert.Equal(["read-power", "set-power", "read-power", "inventory", "inventory"], session.Calls);
        Assert.True(Assert.Single(reports).Verified);
        Assert.Equal("23 dBm", reports[0].Display);
        Assert.Equal(2, timing.Reads.Count);

        session.Calls.Clear();
        var assignTiming = new RecordingSender();
        var assign = new ScriptedCommands
        {
            WhenEmpty = new RfidCommandPoll("assign", Guid.NewGuid(), "Reading", null, Guid.NewGuid(), ReaderId, [])
        };
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(session),
            assign,
            assignTiming,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 2,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            powerReport: _ => throw new InvalidOperationException("Gán không được đổi công suất."));

        Assert.DoesNotContain(session.Calls, call => call.Contains("power", StringComparison.Ordinal));
        Assert.Empty(assignTiming.Reads);
    }

    [Fact]
    public async Task Reconnect_While_Scanning_Reads_Power_Again()
    {
        var clock = new FakeClock();
        var first = new PowerSession(clock) { Dbm = 20, FailInventoryAfter = 1 };
        var second = new PowerSession(clock) { Dbm = 30 };
        var sessions = new Queue<PowerSession>([first, second]);
        var reports = new List<CheckpointPowerReport>();
        using var stop = new CancellationTokenSource();
        var commands = new ScriptedCommands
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

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(sessions.Dequeue()),
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: null,
            stop.Token,
            _ => { },
            clock: clock,
            powerReport: reports.Add));

        Assert.Equal(2, reports.Count);
        Assert.All(reports, report => Assert.True(report.Verified));
        Assert.Equal(23, second.Dbm);
        Assert.Equal(1, second.Sets);
        Assert.Contains(Ypd202ReaderControlLoop.ReconnectDelay, clock.Delays);
    }

    [Fact]
    public async Task A_Reader_Already_At_23_Dbm_Is_Not_Written()
    {
        var session = new PowerSession(new FakeClock()) { Dbm = 23 };
        var report = await Apply(session);

        Assert.True(report.Verified);
        Assert.Equal("23 dBm", report.Display);
        Assert.Equal(0, session.Sets);
        Assert.Equal(1, session.Reads);
    }

    [Fact]
    public async Task A_Failed_Set_Or_A_Different_Read_Back_Is_Not_Shown_As_23_Dbm()
    {
        var failed = await Apply(new PowerSession(new FakeClock()) { Dbm = 18, FailSet = true });
        Assert.False(failed.Verified);
        Assert.Equal(18, failed.Dbm);
        Assert.Contains("đặt lỗi", failed.Display);
        Assert.DoesNotContain("23 dBm", failed.Display);

        var mismatch = await Apply(new PowerSession(new FakeClock()) { Dbm = 18, SetLeaves = 21 });
        Assert.False(mismatch.Verified);
        Assert.Equal(21, mismatch.Dbm);
        Assert.Equal("21 dBm", mismatch.Display);
    }

    private static async Task<CheckpointPowerReport> Apply(PowerSession session)
    {
        CheckpointPowerReport? report = null;
        await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(session),
            new ScriptedCommands(Checkpoint()),
            new RecordingSender(),
            ReaderId,
            TimeSpan.Zero,
            Ypd202ReaderControlLoop.PollCadence,
            maxPolls: 1,
            CancellationToken.None,
            _ => { },
            clock: new FakeClock(),
            powerReport: item => report = item);
        return report ?? throw new InvalidOperationException("Không có báo cáo công suất.");
    }

    private static RfidCommandPoll Checkpoint() =>
        new("checkpoint", null, "checkpoint", null, null, ReaderId, []);

    private sealed class PowerSession(FakeClock clock) : IYpd202Session, IRfPowerSession
    {
        public int Dbm { get; set; }
        public int FailInventoryAfter { get; init; } = int.MaxValue;
        public bool FailSet { get; init; }
        public int? SetLeaves { get; init; }
        public int Reads { get; private set; }
        public int Sets { get; private set; }
        public int Inventories { get; private set; }
        public List<string> Calls { get; } = [];

        public Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken) =>
            InventoryOnceAsync(cancellationToken, Ypd202InventoryExchange.DefaultBudget);

        public Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken, TimeSpan budget)
        {
            Inventories++;
            Calls.Add("inventory");
            clock.Advance(TimeSpan.FromMilliseconds(20));
            if (Inventories > FailInventoryAfter)
            {
                throw new IOException("Đầu đọc đã đóng kết nối TCP.");
            }

            return Task.FromResult(new Ypd202InventoryResult(
                [new Ypd202TagObservation(Epc, 0xC2, new DateTimeOffset(Observed))],
                "Confirmed",
                1,
                "end-frame"));
        }

        public Task<int?> ReadPowerDbmAsync(CancellationToken cancellationToken)
        {
            Reads++;
            Calls.Add("read-power");
            return Task.FromResult<int?>(Dbm);
        }

        public Task SetPowerDbmAsync(int dbm, CancellationToken cancellationToken)
        {
            Sets++;
            Calls.Add("set-power");
            if (FailSet)
            {
                throw new IOException("đặt lỗi");
            }

            Dbm = SetLeaves ?? dbm;
            return Task.CompletedTask;
        }

        public void Dispose()
        {
        }
    }
}
