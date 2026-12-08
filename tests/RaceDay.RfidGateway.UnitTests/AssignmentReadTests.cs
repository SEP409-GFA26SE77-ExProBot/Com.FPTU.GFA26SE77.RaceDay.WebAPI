using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public class AssignmentReadTests
{
    private const string Epc = "E200470833106026A8490109";
    private const string OtherEpc = "E200470833106026A8490110";
    private const string ReaderId = "ypd-202-192.168.1.1";
    private static readonly Guid RequestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid NextRequestId = Guid.Parse("55555555-5555-4555-8555-555555555555");
    private static readonly Guid NextRegistrationId = Guid.Parse("66666666-6666-4666-8666-666666666666");
    private static readonly DateTime Observed = new(2026, 12, 7, 1, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Cadence = Ypd202ReaderControlLoop.PollCadence;

    [Fact]
    public async Task One_Epc_Stops_Inventory_After_The_Tag_Is_Removed_And_The_Request_Is_Polled_Again()
    {
        var clock = new FakeClock();
        // Sau lượt đầu, thẻ đã bị lấy ra: lệnh inventory nào nữa cũng làm test hỏng.
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(100), Epc));
        var commands = new ScriptedCommands(Assign(RequestId))
        {
            WhenEmpty = Assign(RequestId, status: "Observed")
        };
        var reports = new List<AssignmentReadReport>();

        var result = await RunAsync(reader, commands, clock, maxPolls: 12, reports: reports);

        Assert.Equal(1, reader.InventoryCommands);
        Assert.Single(commands.Posted);
        Assert.Equal(Epc, Assert.Single(commands.Posted[0]).TagId);
        Assert.Equal(RequestId, commands.PostedRequestIds[0]);
        Assert.Equal(0, result.TimingSent);
        Assert.Equal(12, result.AssignmentPolls);
        Assert.True(clock.Elapsed > TimeSpan.FromSeconds(3));
        var held = reports[^1];
        Assert.Equal(AssignmentReadState.Held, held.State);
        Assert.Equal(1, held.EpcCount);
        Assert.True(held.Posted);
        Assert.Equal(RegistrationId, held.RegistrationId);
        Assert.True(RfidReadRequestRules.CanConfirm("Observed", [commands.Posted[0][0].TagId]));
    }

    [Fact]
    public async Task Empty_Round_Rests_500_Ms_Then_Reads_Again_Inside_The_Time_Left()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Empty(TimeSpan.FromSeconds(1)),
            Round.Tags(Observed.AddSeconds(1), TimeSpan.FromSeconds(1), Epc));
        var commands = new ScriptedCommands(Assign(RequestId), Assign(RequestId));
        var logs = new List<string>();

        await RunAsync(reader, commands, clock, maxPolls: 2, log: logs.Add);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal([Cadence], clock.Delays);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), reader.Budgets[0]);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), reader.Budgets[1]);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), reader.StartedAt[1]);
        Assert.Single(commands.Posted);
        Assert.Equal(Epc, commands.Posted[0][0].TagId);
        Assert.Contains(logs, line => line.Contains("Đang chờ thẻ", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("không thấy", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task One_Press_Waits_Ten_Seconds_Empty_Then_Holds_The_Single_Epc()
    {
        var clock = new FakeClock();
        var rounds = Enumerable.Range(0, 17).Select(_ => Round.Empty(Ms(100))).ToList();
        rounds.Add(Round.Tags(Observed, Ms(100), Epc));
        var reader = new FakeReader(clock, rounds.ToArray());
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var timing = new RecordingSender();
        var reports = new List<AssignmentReadReport>();

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 24,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            assignmentReport: reports.Add);

        // 17 lượt rỗng × (100 ms + nghỉ 500 ms) = 10,2 giây, rồi mới có thẻ.
        Assert.True(reader.StartedAt[^1] >= TimeSpan.FromSeconds(10));
        Assert.Equal(18, reader.InventoryCommands);
        Assert.Equal(1, reader.MaxInFlight);
        Assert.All(reader.Budgets, budget => Assert.Equal(TimeSpan.FromMilliseconds(2500), budget));
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Equal(RequestId, Assert.Single(commands.PostedRequestIds));
        Assert.Equal(0, result.TimingSent);
        Assert.Empty(timing.Reads);
        Assert.Equal(AssignmentReadState.Held, reports[^1].State);
        Assert.True(RfidReadRequestRules.CanConfirm("Observed", [Epc]));
        Assert.Contains(reports, report => report.State == AssignmentReadState.Reading
            && report.LastRound == AssignmentRoundKind.Empty);
        Assert.Equal("Đang chờ thẻ…", RfidReadRequestRules.Describe("Reading", reports[0]));
    }

    [Fact]
    public async Task One_Press_Still_Reads_After_Sixty_Seconds_On_The_Same_Request()
    {
        var clock = new FakeClock();
        var rounds = Enumerable.Range(0, 101).Select(_ => Round.Empty(Ms(100))).ToList();
        rounds.Add(Round.Tags(Observed, Ms(80), Epc));
        var reader = new FakeReader(clock, rounds.ToArray());
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId, status: "Reading") };
        var timing = new RecordingSender();

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 110,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock);

        Assert.True(reader.StartedAt[^1] > TimeSpan.FromSeconds(60));
        Assert.Equal(102, reader.InventoryCommands);
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Equal(0, result.TimingSent);
        Assert.Empty(timing.Reads);
        Assert.Equal(1, reader.MaxInFlight);
    }

    [Fact]
    public async Task Cancel_While_Waiting_Stops_Inventory_And_Does_Not_Send_Timing()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock) { WhenEmpty = Round.Empty(Ms(40)) };
        var cancelled = new RfidCommandPoll(
            "checkpoint", RequestId, "Cancelled", null, RegistrationId, ReaderId, []);
        var commands = new ScriptedCommands(Assign(RequestId), Assign(RequestId))
        {
            WhenEmpty = cancelled
        };
        var timing = new RecordingSender();

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 5,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(0, result.TimingSent);
        Assert.Empty(timing.Reads);
        Assert.Empty(commands.Posted);
        Assert.True(result.CheckpointSkipped >= 1);
    }

    [Fact]
    public async Task A_Corrupt_Frame_Is_Not_A_Tag_And_Is_Not_A_Tcp_Drop()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Fails(new IOException("Khung RFID sai checksum hoặc footer."), Ms(30)));
        var commands = new ScriptedCommands(Assign(RequestId));
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 1, log: logs.Add, reports: reports);

        Assert.Empty(commands.Posted);
        Assert.Contains(logs, line => line.Contains("kếtThúc=corrupt", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Frame đầu đọc hỏng", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("Lỗi kết nối TCP", StringComparison.Ordinal));
        Assert.Equal(AssignmentReadState.Reading, reports[^1].State);
        Assert.Equal(AssignmentRoundKind.Corrupt, reports[^1].LastRound);
        Assert.Contains("hỏng", RfidReadRequestRules.Describe("Reading", reports[^1]));
    }

    [Fact]
    public async Task Unconfirmed_With_Two_Epcs_Is_Not_Treated_As_One_Tag()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock)
        {
            WhenEmpty = Round.Unconfirmed(Observed, Ms(40), Epc, OtherEpc)
        };
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 2, reports: reports);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Empty(commands.Posted);
        Assert.Equal(AssignmentRoundKind.UnconfirmedWithEpc, reports[^1].LastRound);
        Assert.Equal(2, reports[^1].EpcCount);
        Assert.NotEqual(AssignmentReadState.Held, reports[^1].State);
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", [Epc]));
    }

    [Fact]
    public async Task Two_Epcs_Then_One_Keeps_Reading_And_Holds_The_Single_Epc()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Tags(Observed, Ms(200), Epc, OtherEpc),
            Round.Tags(Observed.AddSeconds(1), Ms(100), Epc));
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var timing = new RecordingSender();
        var reports = new List<AssignmentReadReport>();

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 6,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            assignmentReport: reports.Add);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Equal(0, result.TimingSent);
        var many = reports.First(report => report.LastRound == AssignmentRoundKind.Multiple);
        Assert.Equal(AssignmentReadState.Reading, many.State);
        Assert.Equal(2, many.EpcCount);
        Assert.False(many.Posted);
        Assert.Equal("Có nhiều thẻ. Hãy giữ lại một thẻ trước anten.", RfidReadRequestRules.Describe("Reading", many));
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", [Epc, OtherEpc]));
        Assert.False(RfidReadRequestRules.CanRetry("Reading", many));
        Assert.True(RfidReadRequestRules.CanCancel("Reading"));
        Assert.Equal(AssignmentReadState.Held, reports[^1].State);
        Assert.Equal(1, reports[^1].EpcCount);
        Assert.True(RfidReadRequestRules.CanConfirm("Observed", [Epc]));
    }

    [Fact]
    public async Task Duplicate_Epc_In_One_Round_Counts_As_One()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(50), Epc, Epc.ToLowerInvariant()));
        var commands = new ScriptedCommands(Assign(RequestId));

        await RunAsync(reader, commands, clock, maxPolls: 1);

        Assert.Equal(1, reader.InventoryCommands);
        Assert.Single(commands.Posted[0]);
        Assert.True(RfidReadRequestRules.CanConfirm("Observed", [commands.Posted[0][0].TagId]));
    }

    [Fact]
    public async Task Unconfirmed_Epc_Is_Never_Posted_And_Is_Shown_As_Incomplete_Not_As_No_Tag()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock) { WhenEmpty = Round.Unconfirmed(Observed, Ms(700), Epc) };
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 4, log: logs.Add, reports: reports);

        Assert.Equal(4, reader.InventoryCommands);
        Assert.All(reader.Budgets, budget => Assert.Equal(TimeSpan.FromMilliseconds(2500), budget));
        Assert.Empty(commands.Posted);
        Assert.Contains(logs, line => line.Contains("chẩn đoán", StringComparison.Ordinal)
            && line.Contains("kếtThúc=Unconfirmed", StringComparison.Ordinal)
            && line.Contains("epc=1", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("chưa có frame kết thúc", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("không thấy", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(reports, report => report.State == AssignmentReadState.Held);

        var waiting = reports[^1];
        Assert.Equal(AssignmentReadState.Reading, waiting.State);
        Assert.Equal(AssignmentRoundKind.UnconfirmedWithEpc, waiting.LastRound);
        Assert.Equal(1, waiting.EpcCount);
        Assert.False(waiting.Posted);
        Assert.False(waiting.ClosedWithoutResult);
        Assert.Contains("chưa có frame kết thúc", RfidReadRequestRules.Describe("Reading", waiting));
        Assert.DoesNotContain("Thử lại", RfidReadRequestRules.Describe("Reading", waiting));
        Assert.Equal("Reading · có frame EPC, chưa kết thúc lượt", RfidReadRequestRules.StatusLabel("Reading", waiting));
        Assert.False(RfidReadRequestRules.CanRetry("Reading", waiting));
        Assert.False(RfidReadRequestRules.CanConfirm("Reading", [Epc]));
        Assert.True(RfidReadRequestRules.CanCancel("Reading"));
    }

    [Fact]
    public async Task An_Unconfirmed_Round_Followed_By_A_Complete_Round_Holds_The_Epc()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Unconfirmed(Observed, Ms(700), Epc),
            Round.Tags(Observed.AddSeconds(1), Ms(100), Epc));
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };

        await RunAsync(reader, commands, clock, maxPolls: 6);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
    }

    [Fact]
    public async Task A_Silent_Reader_Is_Reported_As_Timeout_Not_As_An_Empty_Round()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock)
        {
            WhenEmpty = Round.Fails(new TimeoutException("im"), TimeSpan.FromSeconds(2.5))
        };
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 3, log: logs.Add, reports: reports);

        Assert.Equal(3, reader.InventoryCommands);
        Assert.Empty(commands.Posted);
        Assert.Contains(logs, line => line.Contains("kếtThúc=timeout", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Hết thời gian chờ", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("không thấy", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AssignmentReadState.Reading, reports[^1].State);
        Assert.Equal(AssignmentRoundKind.Timeout, reports[^1].LastRound);
        Assert.Contains("timeout", RfidReadRequestRules.Describe("Reading", reports[^1]));
        Assert.Contains("Hủy", RfidReadRequestRules.Describe("Reading", reports[^1]));
        Assert.False(RfidReadRequestRules.CanRetry("Reading", reports[^1]));
        Assert.True(RfidReadRequestRules.CanCancel("Reading"));
    }

    [Fact]
    public async Task A_Tcp_Failure_Is_Reported_As_A_Link_Error_Not_As_An_Empty_Round()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Fails(new IOException("Đầu đọc đã đóng kết nối TCP."), Ms(50)),
            Round.Fails(new IOException("Đầu đọc đã đóng kết nối TCP."), Ms(50)));
        var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId) };
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();
        var connects = 0;

        await Ypd202ReaderControlLoop.RunAsync(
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
            maxPolls: 2,
            CancellationToken.None,
            logs.Add,
            clock: clock,
            assignmentReport: reports.Add);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(2, connects);
        Assert.Equal(Ypd202ReaderControlLoop.ReconnectDelay, clock.Delays[0]);
        Assert.Empty(commands.Posted);
        Assert.Contains(logs, line => line.Contains("kếtThúc=tcp", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("Lỗi kết nối TCP", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("không thấy", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AssignmentReadState.Connecting, reports[^1].State);
        Assert.Contains("TCP", RfidReadRequestRules.Describe("Reading", reports[^1]));
        Assert.Contains("Hủy", RfidReadRequestRules.Describe("Reading", reports[^1]));
        Assert.False(RfidReadRequestRules.CanRetry("Reading", reports[^1]));
    }

    [Fact]
    public async Task A_Fast_Link_Failure_Retries_Inside_The_Time_Still_Left()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Fails(new IOException("reset"), Ms(50)),
            Round.Tags(Observed.AddSeconds(1), Ms(100), Epc));
        var commands = new ScriptedCommands(Assign(RequestId), Assign(RequestId));

        await RunAsync(reader, commands, clock, maxPolls: 2);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal([Ypd202ReaderControlLoop.ReconnectDelay], clock.Delays);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), reader.Budgets[0]);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), reader.Budgets[1]);
        Assert.Single(commands.Posted);
        Assert.Equal(Epc, commands.Posted[0][0].TagId);
    }

    [Fact]
    public async Task A_Failed_Observation_Post_Is_Retried_For_The_Same_Request_Without_Another_Inventory()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(80), Epc));
        var commands = new ScriptedCommands
        {
            WhenEmpty = Assign(RequestId),
            PostFailure = (_, attempt) => attempt <= 2 ? new InvalidOperationException("tạm thời") : null
        };
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 5, log: logs.Add, reports: reports);

        Assert.Equal(1, reader.InventoryCommands);
        Assert.Equal(3, commands.PostAttempts);
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Equal(RequestId, Assert.Single(commands.PostedRequestIds));
        Assert.Contains(logs, line => line.Contains("Không nộp được EPC", StringComparison.Ordinal));
        Assert.Contains(reports, report => report.State == AssignmentReadState.Held && !report.Posted);
        Assert.True(reports[^1].Posted);
        // Khi chưa gửi được, tab báo đang giữ kết quả chứ không báo mất thẻ.
        var pending = reports.First(report => report.State == AssignmentReadState.Held && !report.Posted);
        Assert.Contains("đang giữ kết quả", RfidReadRequestRules.Describe("Reading", pending));
    }

    [Fact]
    public async Task A_Result_That_Never_Reached_RaceDay_Is_Not_Posted_To_The_Next_Request()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Tags(Observed, Ms(30), Epc),
            Round.Tags(Observed.AddSeconds(5), Ms(30), OtherEpc));
        var commands = new ScriptedCommands(
            Assign(RequestId),
            Assign(RequestId),
            Assign(NextRequestId, NextRegistrationId),
            Assign(NextRequestId, NextRegistrationId))
        {
            PostFailure = (request, _) => request == RequestId ? new InvalidOperationException("tạm thời") : null
        };
        var reports = new List<AssignmentReadReport>();

        await RunAsync(reader, commands, clock, maxPolls: 4, reports: reports);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(NextRequestId, Assert.Single(commands.PostedRequestIds));
        Assert.Equal(OtherEpc, Assert.Single(Assert.Single(commands.Posted)).TagId);
        Assert.Equal(NextRegistrationId, reports[^1].RegistrationId);
        Assert.DoesNotContain(reports, report => report.RequestId == NextRequestId && report.RegistrationId == RegistrationId);
    }

    [Fact]
    public async Task Expiry_And_Cancel_Do_Not_Reuse_The_Previous_Epc()
    {
        await AssertFreshRequestAsync("Expired");
        await AssertFreshRequestAsync("Cancelled");
    }

    [Fact]
    public async Task A_Restarted_Gateway_Does_Not_Reread_A_Request_RaceDay_Already_Holds()
    {
        foreach (var status in new[] { "Observed" })
        {
            var clock = new FakeClock();
            var reader = new FakeReader(clock);
            var commands = new ScriptedCommands { WhenEmpty = Assign(RequestId, status: status) };
            var reports = new List<AssignmentReadReport>();
            var connects = 0;

            await Ypd202ReaderControlLoop.RunAsync(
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
                maxPolls: 4,
                CancellationToken.None,
                _ => { },
                clock: clock,
                assignmentReport: reports.Add);

            Assert.Equal(0, connects);
            Assert.Equal(0, reader.InventoryCommands);
            Assert.Empty(commands.Posted);
            Assert.Equal(AssignmentReadState.ServerHasResult, Assert.Single(reports).State);
        }
    }

    [Fact]
    public async Task An_Ambiguous_Status_On_RaceDay_Does_Not_Stop_Inventory()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(40), Epc));
        var commands = new ScriptedCommands(Assign(RequestId, status: "Ambiguous"));

        await RunAsync(reader, commands, clock, maxPolls: 1);

        Assert.Equal(1, reader.InventoryCommands);
        Assert.Equal(Epc, Assert.Single(Assert.Single(commands.Posted)).TagId);
    }

    [Fact]
    public async Task Connect_Failure_Waits_The_Reconnect_Delay_And_Does_Not_Say_The_Tag_Is_Missing()
    {
        var clock = new FakeClock();
        var logs = new List<string>();
        var reports = new List<AssignmentReadReport>();
        var commands = new ScriptedCommands(Assign(RequestId), Assign(RequestId));
        var connects = 0;

        await Ypd202ReaderControlLoop.RunAsync(
            _ =>
            {
                connects++;
                return Task.FromException<IYpd202Session>(new IOException("reset"));
            },
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 2,
            CancellationToken.None,
            logs.Add,
            clock: clock,
            assignmentReport: reports.Add);

        Assert.Equal(2, connects);
        Assert.Equal([Ypd202ReaderControlLoop.ReconnectDelay], clock.Delays);
        Assert.Empty(commands.Posted);
        Assert.Contains(logs, line => line.Contains("Lỗi kết nối TCP", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("không thấy", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AssignmentReadState.Connecting, reports[^1].State);
        Assert.False(reports[^1].ClosedWithoutResult);
        Assert.Contains("Lỗi kết nối TCP", RfidReadRequestRules.Describe("Reading", reports[^1]));
        Assert.Contains("Hủy", RfidReadRequestRules.Describe("Reading", reports[^1]));
    }

    [Fact]
    public async Task Cli_Session_Still_Sends_Timing_For_A_Checkpoint_Poll()
    {
        var clock = new FakeClock();
        var reader = new FakeReader(clock, Round.Tags(Observed, Ms(10), Epc));
        var commands = new ScriptedCommands(Checkpoint());
        var timing = new RecordingSender();

        // CLI gọi GatewaySession không truyền allowCheckpointTiming.
        var ran = await GatewaySession.RunAsync(
            Options(),
            CancellationToken.None,
            _ => { },
            maxPolls: 1,
            connect: _ => Task.FromResult<IYpd202Session>(reader),
            commands: commands,
            timing: timing);

        Assert.Equal(0, ran.ExitCode);
        Assert.Equal(1, reader.InventoryCommands);
        Assert.Equal(Epc, Assert.Single(timing.Reads).TagId);
    }

    private static async Task AssertFreshRequestAsync(string terminalStatus)
    {
        var clock = new FakeClock();
        var reader = new FakeReader(
            clock,
            Round.Tags(Observed, Ms(30), Epc),
            Round.Tags(Observed.AddSeconds(1), Ms(30), OtherEpc));
        var commands = new ScriptedCommands(
            Assign(RequestId),
            new RfidCommandPoll("checkpoint", RequestId, terminalStatus, null, RegistrationId, ReaderId, [Epc]),
            Assign(NextRequestId, NextRegistrationId));
        var timing = new RecordingSender();
        var reports = new List<AssignmentReadReport>();

        var result = await Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            timing,
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls: 3,
            CancellationToken.None,
            _ => { },
            allowCheckpointTiming: () => false,
            clock: clock,
            assignmentReport: reports.Add);

        Assert.Equal(2, reader.InventoryCommands);
        Assert.Equal(0, result.TimingSent);
        Assert.Empty(timing.Reads);
        Assert.Equal(1, result.CheckpointSkipped);
        Assert.Equal(2, commands.Posted.Count);
        Assert.Equal(Epc, commands.Posted[0][0].TagId);
        Assert.Equal(OtherEpc, commands.Posted[1][0].TagId);
        Assert.Equal(NextRequestId, commands.PostedRequestIds[1]);
        Assert.Equal(NextRegistrationId, reports[^1].RegistrationId);
        Assert.Equal(1, reports[^1].EpcCount);
    }

    private static Task<ReaderControlRunResult> RunAsync(
        FakeReader reader,
        ScriptedCommands commands,
        FakeClock clock,
        int maxPolls,
        Action<string>? log = null,
        List<AssignmentReadReport>? reports = null) =>
        Ypd202ReaderControlLoop.RunAsync(
            _ => Task.FromResult<IYpd202Session>(reader),
            commands,
            new RecordingSender(),
            ReaderId,
            TimeSpan.FromSeconds(15),
            Cadence,
            maxPolls,
            CancellationToken.None,
            log ?? (_ => { }),
            clock: clock,
            assignmentReport: reports is null ? null : reports.Add);

    private static RfidCommandPoll Assign(Guid requestId, Guid? registrationId = null, string status = "Reading") =>
        new("assign", requestId, status, null, registrationId ?? RegistrationId, ReaderId, []);

    private static RfidCommandPoll Checkpoint() =>
        new("checkpoint", null, "checkpoint", null, null, ReaderId, []);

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

public class AssignmentSessionPolicyTests
{
    private static readonly Guid RegistrationId = Guid.Parse("44444444-4444-4444-8444-444444444444");
    private static readonly Guid OtherRegistration = Guid.Parse("77777777-7777-4777-8777-777777777777");

    [Fact]
    public void Read_Is_Rejected_For_A_Busy_Scanner_A_Second_Click_And_The_Wrong_Reader()
    {
        Assert.Null(AssignmentSessionPolicy.RejectRead(true, "rd-1", "rd-1", true, false, null));
        Assert.Contains("quét checkpoint", AssignmentSessionPolicy.RejectRead(true, "rd-1", "rd-1", true, true, null));
        Assert.Contains("chưa kết thúc", AssignmentSessionPolicy.RejectRead(true, "rd-1", "rd-1", true, false, "Pending"));
        Assert.Contains("chưa kết thúc", AssignmentSessionPolicy.RejectRead(true, "rd-1", "rd-1", true, false, "Reading"));
        Assert.Contains("chưa kết thúc", AssignmentSessionPolicy.RejectRead(true, "rd-1", "rd-1", true, false, "Observed"));
        Assert.Contains("không khớp", AssignmentSessionPolicy.RejectRead(true, "rd-a", "rd-b", true, false, null));
        Assert.Contains("BIB", AssignmentSessionPolicy.RejectRead(false, "rd-1", "rd-1", true, false, null));
        Assert.Contains("cấu hình local", AssignmentSessionPolicy.RejectRead(true, "rd-1", "", false, false, null));
    }

    [Fact]
    public void A_Second_Gateway_Loop_For_The_Same_Reader_Is_Refused()
    {
        using var folder = new TempFolder();
        var gate = new GatewayRunGate();
        var first = Path.Combine(folder.Path, "start.json");
        var second = Path.Combine(folder.Path, "finish.json");

        Assert.True(gate.TryEnter(first, "rd-1", out _));
        Assert.False(gate.TryEnter(first, "rd-1", out _));
        Assert.False(gate.TryEnter(second, "RD-1", out var reason));
        Assert.Contains("đang chạy", reason);

        gate.Exit(first);
        Assert.True(gate.TryEnter(second, "rd-1", out _));
    }

    [Fact]
    public void Confirm_Requires_The_Selected_Bib_And_Reader()
    {
        Assert.True(RfidReadRequestRules.CanConfirmSelection(
            "Observed", ["E200"], RegistrationId, "rd-1", RegistrationId, "rd-1"));
        Assert.False(RfidReadRequestRules.CanConfirmSelection(
            "Observed", ["E200"], RegistrationId, "rd-1", OtherRegistration, "rd-1"));
        Assert.False(RfidReadRequestRules.CanConfirmSelection(
            "Observed", ["E200"], RegistrationId, "rd-1", RegistrationId, "rd-2"));
        Assert.False(RfidReadRequestRules.CanConfirmSelection(
            "Expired", ["E200"], RegistrationId, "rd-1", RegistrationId, "rd-1"));
        Assert.False(RfidReadRequestRules.CanConfirmSelection(
            "Observed", ["E200", "E201"], RegistrationId, "rd-1", RegistrationId, "rd-1"));
    }

    [Fact]
    public void A_Late_Response_Of_An_Old_Request_Is_Not_Applied_To_The_Current_One()
    {
        var current = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var old = Guid.Parse("55555555-5555-4555-8555-555555555555");

        Assert.True(AssignmentSessionPolicy.IsCurrent(current, current));
        Assert.False(AssignmentSessionPolicy.IsCurrent(current, old));
        Assert.False(AssignmentSessionPolicy.IsCurrent(null, old));
        Assert.False(AssignmentSessionPolicy.IsCurrent(Guid.Empty, Guid.Empty));
    }

    [Fact]
    public void Changing_Tabs_Does_Not_Open_A_Connection_Or_Change_Mode()
    {
        var surface = new GatewaySurface(Running: true, CheckpointTiming: false, Connections: 1);
        Assert.Equal(surface, AssignmentSessionPolicy.AfterTabChange(surface));
    }

    [Fact]
    public void The_Form_Has_One_Gateway_Session_And_No_Tab_Change_Handler()
    {
        var folder = RepoFolder(Path.Combine("src", "Gateways", "RaceDay.RfidGateway.WinForms"));
        var source = string.Join(
            Environment.NewLine,
            Directory.EnumerateFiles(folder, "OrganizerMainForm*.cs").Select(File.ReadAllText));

        Assert.Equal(1, Count(source, "GatewaySession.RunAsync("));
        Assert.Equal(1, Count(source, "CheckpointScanSwitch"));
        Assert.Equal(1, Count(source, "GatewayRunGate"));
        Assert.Equal(1, Count(source, "new TabControl"));
        Assert.DoesNotContain("tabs.Selected", source);
        Assert.DoesNotContain("tabs.Selecting", source);
        Assert.DoesNotContain("tabs.Deselect", source);
        // Đọc thẻ và Thử lại đi qua RunAction, nên lần bấm thứ hai khi lần đầu chưa xong bị bỏ.
        Assert.Contains("_read.Click += async (_, _) => await RunAction(ReadTagAsync);", source);
        Assert.Contains("_retry.Click += async (_, _) => await RunAction(RetryReadAsync);", source);
        Assert.Contains("if (Interlocked.Exchange(ref _busy, 1) == 1)", source);
        // Quyền quét chỉ được bật ở một chỗ, sau khi RaceDay nhận lệnh Bật quét checkpoint.
        Assert.Equal(1, Count(source, "_scan.TryEnable("));
        Assert.True(
            source.IndexOf("StartCheckpointScanAsync(", StringComparison.Ordinal)
            < source.IndexOf("_scan.TryEnable(", StringComparison.Ordinal));
    }

    [Fact]
    public void Both_Tabs_Show_The_Same_Gateway_State()
    {
        Assert.Equal("Gateway: Đang dừng", AssignmentSessionPolicy.DescribeGateway(false, null, false, null));
        Assert.Equal(
            "Gateway: Đang chạy · rd-1 · chờ lệnh, chưa quét checkpoint",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", false, null));
        Assert.Equal(
            "Gateway: Đang chạy · rd-1 · phục vụ gán EPC, chưa quét checkpoint",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", false, "Observed"));
        Assert.Equal(
            "Gateway: Đang chạy · rd-1 · chờ lệnh, chưa quét checkpoint",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", false, "Confirmed"));
        Assert.Equal(
            "Gateway: Đang quét checkpoint · rd-1",
            AssignmentSessionPolicy.DescribeGateway(true, "rd-1", true, null));
    }

    [Fact]
    public async Task A_Failed_Gateway_Start_Cancels_The_Request_Just_Created()
    {
        var requestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var order = new List<string>();
        var result = await AssignmentSessionPolicy.LaunchAsync(
            _ =>
            {
                order.Add("create");
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
                {
                    RequestId = requestId,
                    RegistrationId = RegistrationId,
                    ReaderId = "rd-1",
                    Status = "Pending"
                }));
            },
            (id, _) =>
            {
                order.Add("cancel:" + id);
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
                {
                    RequestId = id,
                    Status = "Cancelled"
                }));
            },
            (_, _) =>
            {
                order.Add("attach");
                return Task.FromResult(new GatewayAttachResult(GatewayAttachKind.Failed, "Không mở được cổng đầu đọc."));
            },
            CancellationToken.None);

        Assert.Equal(["create", "attach", "cancel:" + requestId], order);
        Assert.Equal(AssignmentLaunchStatus.StartFailed, result.Status);
        Assert.False(result.GatewayReady);
        Assert.Equal("Cancelled", result.Request!.Status);
        Assert.Equal(requestId, result.Request.RequestId);
        Assert.Contains("Không mở được cổng", result.Message);
    }

    [Fact]
    public async Task Create_Failure_Does_Not_Open_The_Gateway_Or_Cancel()
    {
        var order = new List<string>();
        var result = await AssignmentSessionPolicy.LaunchAsync(
            _ =>
            {
                order.Add("create");
                return Task.FromResult(ApiCall<ReadRequestItem>.Fail(
                    new OrganizerFailure(OrganizerFailureKind.Conflict, "Đầu đọc đang có yêu cầu đọc chưa kết thúc.")));
            },
            (_, _) =>
            {
                order.Add("cancel");
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem()));
            },
            (_, _) =>
            {
                order.Add("attach");
                return Task.FromResult(new GatewayAttachResult(GatewayAttachKind.Start, ""));
            },
            CancellationToken.None);

        Assert.Equal(["create"], order);
        Assert.Equal(AssignmentLaunchStatus.CreateFailed, result.Status);
        Assert.Equal(OrganizerFailureKind.Conflict, result.Failure.Kind);
    }

    [Fact]
    public async Task An_Already_Running_Reader_Is_Reused()
    {
        var requestId = Guid.Parse("33333333-3333-4333-8333-333333333333");
        var cancelled = false;
        var result = await AssignmentSessionPolicy.LaunchAsync(
            _ => Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem
            {
                RequestId = requestId,
                Status = "Pending"
            })),
            (_, _) =>
            {
                cancelled = true;
                return Task.FromResult(ApiCall<ReadRequestItem>.Ok(new ReadRequestItem()));
            },
            (_, _) => Task.FromResult(new GatewayAttachResult(
                AssignmentSessionPolicy.Attach(true, "rd-1", "rd-1"),
                "Đã tạo yêu cầu đọc. Gateway đang chạy sẽ nộp EPC.")),
            CancellationToken.None);

        Assert.False(cancelled);
        Assert.Equal(AssignmentLaunchStatus.Reused, result.Status);
        Assert.True(result.GatewayReady);
        Assert.Equal(requestId, result.Request!.RequestId);
        Assert.Equal(GatewayAttachKind.Start, AssignmentSessionPolicy.Attach(false, null, "rd-1"));
        Assert.Equal(GatewayAttachKind.Failed, AssignmentSessionPolicy.Attach(true, "rd-1", "rd-2"));
    }

    private static int Count(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.Ordinal);
             index >= 0;
             index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private static string RepoFolder(string relative)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, relative);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException(relative);
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("raceday-gate-").FullName;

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

public class Ypd202LateFrameTests
{
    private const string Fresh = "E200470833106026A8490109";
    private const string Late = "E200470833106026A84901AA";

    [Fact]
    public async Task Bytes_Already_Buffered_Are_Dropped_Before_The_Next_Command()
    {
        var stream = new ScriptedReaderStream();
        stream.AddStale(ScriptedReaderStream.EpcFrame(Late));
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Fresh),
            ScriptedReaderStream.EndFrame()));
        using var reader = new Ypd202Reader(stream, () => stream.Ready);

        var result = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1));

        Assert.Equal("Confirmed", result.CompletionStatus);
        Assert.Equal(Fresh, Assert.Single(result.Observations).Epc);
        Assert.Single(stream.Commands);
        Assert.Equal(0x22, stream.Commands[0][2]);
    }

    [Fact]
    public async Task A_Trailing_Frame_Does_Not_Enter_The_Next_Assignment_Read()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Fresh),
            ScriptedReaderStream.EndFrame(),
            ScriptedReaderStream.EpcFrame(Late)));
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Fresh),
            ScriptedReaderStream.EndFrame()));
        using var reader = new Ypd202Reader(stream, () => stream.Ready);

        var first = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1));
        var second = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1));

        Assert.Equal(Fresh, Assert.Single(first.Observations).Epc);
        Assert.Equal(Fresh, Assert.Single(second.Observations).Epc);
        Assert.DoesNotContain(second.Observations, item => item.Epc == Late);
        Assert.Equal(2, stream.Commands.Count);
    }

    [Fact]
    public async Task A_Frame_That_Arrives_After_An_Unconfirmed_Round_Is_Dropped_Before_The_Next_Command()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(ScriptedReaderStream.EpcFrame(Late));
        stream.AddResponse(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Fresh),
            ScriptedReaderStream.EndFrame()));
        using var reader = new Ypd202Reader(stream, () => stream.Ready);

        var first = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromMilliseconds(200));
        // Frame kết thúc của lượt trước và một EPC nữa tới trong lúc Gateway nghỉ giữa hai lượt.
        stream.AddStale(ScriptedReaderStream.Concat(
            ScriptedReaderStream.EpcFrame(Late),
            ScriptedReaderStream.EndFrame()));
        var second = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(1));

        Assert.Equal("Unconfirmed", first.CompletionStatus);
        Assert.Equal(Late, Assert.Single(first.Observations).Epc);
        Assert.Equal("Confirmed", second.CompletionStatus);
        Assert.Equal(Fresh, Assert.Single(second.Observations).Epc);
    }

    [Fact]
    public async Task An_Unconfirmed_Round_Keeps_The_Epc_And_Honors_The_Budget()
    {
        var stream = new ScriptedReaderStream();
        stream.AddResponse(ScriptedReaderStream.EpcFrame(Fresh));
        using var reader = new Ypd202Reader(stream, () => stream.Ready);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromMilliseconds(200));
        watch.Stop();

        Assert.Equal("Unconfirmed", result.CompletionStatus);
        Assert.Equal("gap", result.EndReason);
        Assert.Equal(1, result.ValidEpcFrames);
        Assert.Equal(Fresh, Assert.Single(result.Observations).Epc);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(1.5), $"Lượt chờ {watch.Elapsed}.");
    }

    [Fact]
    public async Task A_Second_Epc_Inside_The_Frame_Gap_Is_Counted_Before_The_Round_Ends()
    {
        var stream = new LateSecondEpcStream(Fresh, Late);
        using var reader = new Ypd202Reader(stream, () => false);

        var result = await reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromSeconds(2));

        Assert.Equal("Unconfirmed", result.CompletionStatus);
        Assert.Equal("gap", result.EndReason);
        Assert.Equal(2, result.ValidEpcFrames);
        Assert.Equal([Fresh, Late], result.Observations.Select(item => item.Epc).ToArray());
    }

    [Fact]
    public async Task Silence_Corrupt_Checksum_And_Tcp_Close_Stay_Distinct()
    {
        using (var silent = new Ypd202Reader(new ScriptedReaderStream(), () => false))
        {
            var error = await Assert.ThrowsAsync<TimeoutException>(() =>
                silent.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromMilliseconds(120)));
            Assert.Contains("khung", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        var broken = ScriptedReaderStream.EpcFrame(Fresh);
        broken[^2] ^= 0xFF;
        var corrupt = new ScriptedReaderStream();
        corrupt.AddResponse(broken);
        using (var reader = new Ypd202Reader(corrupt, () => false))
        {
            var error = await Assert.ThrowsAsync<IOException>(() =>
                reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromMilliseconds(400)));
            Assert.Contains("checksum", error.Message, StringComparison.OrdinalIgnoreCase);
        }

        using (var reader = new Ypd202Reader(new ClosingReaderStream(), () => false))
        {
            var error = await Assert.ThrowsAsync<IOException>(() =>
                reader.InventoryOnceAsync(CancellationToken.None, TimeSpan.FromMilliseconds(400)));
            Assert.Contains("đóng kết nối", error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class LateSecondEpcStream(string first, string second) : Stream
    {
        private int _reads;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_reads == 0)
            {
                _reads++;
                return Copy(ScriptedReaderStream.EpcFrame(first), buffer);
            }

            if (_reads == 1)
            {
                _reads++;
                await Task.Delay(120, cancellationToken);
                return Copy(ScriptedReaderStream.EpcFrame(second), buffer);
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        private static int Copy(byte[] frame, Memory<byte> buffer)
        {
            frame.CopyTo(buffer.Span);
            return frame.Length;
        }
    }

    private sealed class ClosingReaderStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) { }
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.CompletedTask;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(0);
    }
}
