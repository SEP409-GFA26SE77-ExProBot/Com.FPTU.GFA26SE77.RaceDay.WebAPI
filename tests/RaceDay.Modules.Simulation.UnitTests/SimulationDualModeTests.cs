using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationDualModeTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private readonly Guid _c = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");

    [Fact]
    public async Task Missing_mode_defaults_to_standard()
    {
        var (book, _, _) = NewBook();
        var preview = await book.PreviewAsync(_eventId, _distanceId);
        Assert.Equal("Standard", preview.Mode);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        Assert.Equal("Standard", created.Mode);
        Assert.Equal(2, created.Athletes.Count);
        Assert.All(created.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
    }

    [Fact]
    public async Task Creation_mode_freezes_attendance_through_start_and_reset_and_reloads_for_new_run()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        var field = WithParticipants(CheckInField(),
        [
            .. CheckInField().Participants,
            new SimulationParticipantSeed(_c, "C001", "Chi", true, false, "Đã có kết quả.", true)
        ]);
        var (book, _, gateway) = NewBook(attendance, field);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInAtCreation");
        Assert.Equal("Ready", created.Phase);
        Assert.Equal(1, created.AutomaticDnsCount);
        Assert.Equal("Chưa check-in khi tạo lượt.", created.Athletes.Single(a => a.RegistrationId == _b).ExclusionReason);
        Assert.True(Assert.Single(book.ListParticipants(created.RunId, 1, 10, excludedOnly: true).Items).ReadOnly);
        Assert.Equal(0, gateway.Calls);

        attendance.Set(_b, true);
        Assert.Equal(created.RunId, (await book.CreateAsync(_eventId, _distanceId, null, null)).RunId);
        var reset = await book.ResetAsync(created.RunId, confirmDiscard: true);
        Assert.Equal(1, reset.AutomaticDnsCount);
        var started = await book.StartAsync(reset.RunId);
        Assert.Equal("Dns", started.Athletes.Single(a => a.RegistrationId == _b).Motion);
        await book.AdvanceRunningAsync(60, CancellationToken.None);
        var finished = book.SnapshotOf(reset.RunId)!;
        Assert.Equal(_a, Assert.Single(finished.Ranking).RegistrationId);
        Assert.Empty(finished.Athletes.Single(a => a.RegistrationId == _b).Splits);

        var next = await book.NewRunAsync(reset.RunId, true, null, null);
        Assert.Equal(0, next.AutomaticDnsCount);
    }

    [Fact]
    public async Task Creation_mode_rejects_failed_or_missing_attendance_before_creating_a_run()
    {
        var attendance = new MutableAttendance { Fail = true };
        var (book, _, _) = NewBook(attendance, CheckInField());
        await Assert.ThrowsAsync<DomainException>(() =>
            book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInAtCreation"));
        attendance.Fail = false;
        attendance.Omit = _b;
        await Assert.ThrowsAsync<DomainException>(() =>
            book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInAtCreation"));
        Assert.Null((await book.PreviewAsync(_eventId, _distanceId)).ActiveRunId);

        attendance.Omit = null;
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInAtCreation");
        Assert.Equal(2, created.AutomaticDnsCount);
        var finished = await book.StartAsync(created.RunId);
        Assert.Equal("Finished", finished.Phase);
        Assert.Empty(finished.Ranking);
    }

    [Fact]
    public async Task Concurrent_creation_requests_return_the_same_frozen_run()
    {
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attendance = new MutableAttendance { WaitFor = ready.Task };
        attendance.Set(_a, true);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var first = book.CreateAsync(_eventId, _distanceId, null, 1, mode: "CheckInAtCreation");
        var second = book.CreateAsync(_eventId, _distanceId, null, 2, mode: "CheckInAtCreation");
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        ready.SetResult();

        var results = await Task.WhenAll(first, second);
        Assert.Equal(results[0].RunId, results[1].RunId);
        Assert.Equal(results[0].Seed, results[1].Seed);
        Assert.All(results, result => Assert.Equal(1, result.AutomaticDnsCount));
    }

    [Fact]
    public async Task Unsupported_mode_is_rejected()
    {
        var (book, _, _) = NewBook();
        var error = await Assert.ThrowsAsync<DomainException>(
            () => book.CreateAsync(_eventId, _distanceId, null, 1, mode: "Night"));
        Assert.Contains("không được hỗ trợ", error.Message);
    }

    [Fact]
    public async Task Standard_preserves_existing_start_and_finish_behavior()
    {
        var (book, _, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42, mode: "Standard");
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Running", started.Phase);
        Assert.Equal("Standard", started.Mode);
        Assert.All(started.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
        await book.AdvanceRunningAsync(60, CancellationToken.None);
        var finished = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Finished", finished.Phase);
        Assert.All(finished.Athletes, athlete => Assert.True(athlete.ValidFinish));
        Assert.Equal(0, finished.AutomaticDnsCount);
    }

    [Fact]
    public async Task CheckInOnly_checked_in_runner_races_and_absent_runner_is_dns()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, checkedIn: true);
        attendance.Set(_b, checkedIn: false);
        var (book, _, gateway) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 7, mode: "CheckInOnly");
        Assert.Equal("CheckInOnly", created.Mode);
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Racing", started.Athletes.Single(x => x.RegistrationId == _a).Motion);
        var dns = started.Athletes.Single(x => x.RegistrationId == _b);
        Assert.Equal("Dns", dns.Motion);
        Assert.True(dns.AutomaticDns);
        Assert.Empty(dns.Splits);
        Assert.Equal(0, dns.CourseKm);
        Assert.False(dns.ValidFinish);
        Assert.Equal(1, started.AutomaticDnsCount);
        Assert.Equal(1, started.EligibleRunnerCount);

        await book.AdvanceRunningAsync(60, CancellationToken.None);
        var finished = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Finished", finished.Phase);
        Assert.DoesNotContain(finished.Ranking, rank => rank.RegistrationId == _b);
        Assert.Contains(finished.Ranking, rank => rank.RegistrationId == _a);

        gateway.Handler = command =>
        {
            Assert.Contains(command.Drafts, draft =>
                draft.RegistrationId == _b
                && draft.Decision is { Status: "DNS", AutomaticCheckInDns: true }
                && (draft.Splits is null || draft.Splits.Count == 0));
            Assert.Contains(command.Drafts, draft => draft.RegistrationId == _a && draft.Decision is null);
            return Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 1)).ToList()));
        };
        var committed = await book.CommitAsync(created.RunId);
        Assert.True(committed.Accepted);
        Assert.Equal(2, gateway.LastDraftCount);
    }

    [Fact]
    public async Task Group_ticket_presence_and_kit_rules_are_classified_by_attendance_source()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, checkedIn: true);  // PresentAtUtc mapped as checked in
        attendance.Set(_b, checkedIn: false); // kit only
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "1");
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Racing", started.Athletes.Single(x => x.Bib == "A001").Motion);
        Assert.Equal("Dns", started.Athletes.Single(x => x.Bib == "A002").Motion);
    }

    [Fact]
    public async Task Check_in_between_ready_and_start_is_included()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, false);
        attendance.Set(_b, false);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        attendance.Set(_a, true);
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Racing", started.Athletes.Single(x => x.RegistrationId == _a).Motion);
        Assert.Equal("Dns", started.Athletes.Single(x => x.RegistrationId == _b).Motion);
    }

    [Fact]
    public async Task Late_check_in_does_not_join_a_running_simulation()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, false);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        await book.StartAsync(created.RunId);
        attendance.Set(_b, true);
        await book.AdvanceRunningAsync(1, CancellationToken.None);
        var live = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Dns", live.Athletes.Single(x => x.RegistrationId == _b).Motion);
        Assert.True(live.Athletes.Single(x => x.RegistrationId == _b).AutomaticDns);
    }

    [Fact]
    public async Task All_absent_finishes_immediately_with_automatic_dns()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, false);
        attendance.Set(_b, false);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        var started = await book.StartAsync(created.RunId);
        Assert.Equal("Finished", started.Phase);
        Assert.Equal(2, started.AutomaticDnsCount);
        Assert.All(started.Athletes, athlete => Assert.Equal("Dns", athlete.Motion));
        Assert.Empty(started.Ranking);
        Assert.True(started.DiscardRequired);
    }

    [Fact]
    public async Task Read_only_official_result_is_listed_but_not_in_the_engine()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, true);
        attendance.Set(_c, true);
        var field = CheckInField();
        field = WithParticipants(field,
        [
            new SimulationParticipantSeed(_a, "A001", "An", true, true, null, false),
            new SimulationParticipantSeed(_b, "A002", "Ba", true, true, null, false),
            new SimulationParticipantSeed(_c, "A003", "Chi", true, false, "Đã có kết quả chính thức.", true)
        ]);
        var (book, _, _) = NewBook(attendance, field);
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        Assert.Equal(2, created.Athletes.Count);
        Assert.DoesNotContain(created.Athletes, athlete => athlete.RegistrationId == _c);
        Assert.Equal(3, created.TotalParticipants);
        Assert.Equal(1, created.ExcludedCount);
        var page = book.ListParticipants(created.RunId, 1, 20);
        var readOnly = page.Items.Single(item => item.RegistrationId == _c);
        Assert.True(readOnly.ReadOnly);
        Assert.False(readOnly.SimulationEligible);
        Assert.False(book.IsProtected(_eventId, _distanceId, _c));
        Assert.True(book.IsProtected(_eventId, _distanceId, _a));
    }

    [Fact]
    public async Task Attendance_query_failure_does_not_start_or_mark_dns()
    {
        var attendance = new MutableAttendance { Fail = true };
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        var error = await Assert.ThrowsAsync<DomainException>(() => book.StartAsync(created.RunId));
        Assert.Equal(SimulationSessionBook.AttendanceRefreshFailedMessage, error.Message);
        var still = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Ready", still.Phase);
        Assert.All(still.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
        Assert.All(still.Athletes, athlete => Assert.False(athlete.AutomaticDns));
    }

    [Fact]
    public async Task Reset_preserves_mode_and_clears_automatic_dns_until_next_start()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, false);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInOnly");
        await book.StartAsync(created.RunId);
        var reset = await book.ResetAsync(created.RunId, confirmDiscard: true);
        Assert.Equal("CheckInOnly", reset.Mode);
        Assert.Equal(42, reset.Seed);
        Assert.Equal("Ready", reset.Phase);
        Assert.All(reset.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
        attendance.Set(_b, true);
        var started = await book.StartAsync(reset.RunId);
        Assert.All(started.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
        Assert.Equal(0, started.AutomaticDnsCount);
    }

    [Fact]
    public async Task New_run_reloads_roster_and_can_change_mode()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, true);
        var (book, fields, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42, mode: "CheckInOnly");
        fields.Next = FieldWith(new SimulationAthleteSeed(_c, "C100", "Chi", "chip-c"));
        attendance.Set(_c, true);
        var next = await book.NewRunAsync(created.RunId, true, 9, null, mode: "Standard");
        Assert.Equal("Standard", next.Mode);
        Assert.Equal(["C100"], next.Athletes.Select(athlete => athlete.Bib));
        Assert.Equal(9, next.Seed);
    }

    [Fact]
    public async Task End_session_does_not_commit_uncommitted_automatic_dns()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, false);
        attendance.Set(_b, false);
        var (book, _, gateway) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        await book.StartAsync(created.RunId);
        var ended = await book.EndAsync(created.RunId, confirmDiscard: true);
        Assert.True(ended.Ended);
        Assert.Equal(0, gateway.Calls);
        Assert.Null(book.SnapshotOf(created.RunId));
    }

    [Fact]
    public async Task Automatic_dns_is_protected_and_excluded_from_fraud_controls()
    {
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, false);
        var (book, _, _) = NewBook(attendance, CheckInField());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3, mode: "CheckInOnly");
        await book.StartAsync(created.RunId);
        Assert.True(book.IsProtected(_eventId, _distanceId, _a));
        Assert.True(book.IsProtected(_eventId, _distanceId, _b));
        var error = await Assert.ThrowsAsync<DomainException>(
            () => book.AssignChipAsync(created.RunId, _b, "dup"));
        Assert.Contains("DNS tự động", error.Message);
    }

    [Fact]
    public async Task Standard_and_check_in_only_sessions_stay_isolated_by_distance()
    {
        var other = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var attendance = new MutableAttendance();
        attendance.Set(_a, true);
        attendance.Set(_b, false);
        var fields = new DistanceFields(CheckInField(), FieldFor(other));
        var book = new SimulationSessionBook(fields, new RecordingGateway(), new NoopSimulationBroadcaster(),
            new TestSimulationJournal(), attendance: attendance);
        var standard = await book.CreateAsync(_eventId, other, null, 1, mode: "Standard");
        var checkIn = await book.CreateAsync(_eventId, _distanceId, null, 2, mode: "CheckInOnly");
        await book.StartAsync(standard.RunId);
        await book.StartAsync(checkIn.RunId);
        Assert.Equal("Standard", book.SnapshotOf(standard.RunId)!.Mode);
        Assert.All(book.SnapshotOf(standard.RunId)!.Athletes, athlete => Assert.Equal("Racing", athlete.Motion));
        Assert.Equal("Dns", book.SnapshotOf(checkIn.RunId)!.Athletes.Single(x => x.RegistrationId == _b).Motion);
    }

    [Fact]
    public void Attendance_predicate_uses_present_at_for_group_tickets()
    {
        var individual = new SimulationAttendanceState(_a, false, DateTime.UtcNow, null);
        var groupPresent = new SimulationAttendanceState(_b, true, DateTime.UtcNow, DateTime.UtcNow);
        var groupKitOnly = new SimulationAttendanceState(_c, true, DateTime.UtcNow, null);
        Assert.True(individual.IsCheckedIn);
        Assert.True(groupPresent.IsCheckedIn);
        Assert.False(groupKitOnly.IsCheckedIn);
        Assert.False(new SimulationAttendanceState(_a, false, null, DateTime.UtcNow).IsCheckedIn);
    }

    private (SimulationSessionBook Book, MutableFields Fields, RecordingGateway Gateway) NewBook(
        MutableAttendance? attendance = null,
        SimulationField? field = null)
    {
        var fields = new MutableFields(field ?? ValidField());
        var gateway = new RecordingGateway();
        var book = new SimulationSessionBook(
            fields, gateway, new NoopSimulationBroadcaster(), new TestSimulationJournal(),
            attendance: attendance);
        return (book, fields, gateway);
    }

    private SimulationField CheckInField()
        => WithParticipants(ValidField(),
        [
            new SimulationParticipantSeed(_a, "A001", "An", false, true, null, false),
            new SimulationParticipantSeed(_b, "A002", "Ba", false, true, null, false)
        ]);

    private SimulationField ValidField()
        => FieldFor(_distanceId);

    private SimulationField FieldFor(Guid distanceId)
        => new()
        {
            EventId = _eventId,
            DistanceId = distanceId,
            Title = "Demo",
            DistanceKm = 0.05,
            CourseError = null,
            Polyline = [new SimulationCoursePoint(10, 106), new SimulationCoursePoint(10.1, 106.1)],
            Checkpoints =
            [
                new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                new SimulationCourseCheckpoint("finish", "Finish", 0.05, 10.1, 106.1, "finish")
            ],
            Eligible =
            [
                new SimulationAthleteSeed(_a, "A001", "An", "chip-a"),
                new SimulationAthleteSeed(_b, "A002", "Ba", "chip-b")
            ]
        };

    private SimulationField FieldWith(params SimulationAthleteSeed[] athletes)
    {
        var field = ValidField();
        return new SimulationField
        {
            EventId = field.EventId,
            DistanceId = field.DistanceId,
            Title = field.Title,
            DistanceKm = field.DistanceKm,
            CourseError = field.CourseError,
            Polyline = field.Polyline,
            Checkpoints = field.Checkpoints,
            Eligible = athletes
        };
    }

    private static SimulationField WithParticipants(SimulationField field, IReadOnlyList<SimulationParticipantSeed> participants)
        => new()
        {
            EventId = field.EventId,
            DistanceId = field.DistanceId,
            Title = field.Title,
            DistanceKm = field.DistanceKm,
            CourseError = field.CourseError,
            Polyline = field.Polyline,
            Checkpoints = field.Checkpoints,
            Eligible = field.Eligible,
            Participants = participants
        };

    private sealed class MutableFields(SimulationField next) : ISimulationFieldSource
    {
        public SimulationField Next { get; set; } = next;
        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(Next.DistanceId == distanceId ? Next : Next);
    }

    private sealed class DistanceFields(SimulationField checkIn, SimulationField standard) : ISimulationFieldSource
    {
        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(distanceId == standard.DistanceId ? standard : checkIn);
    }

    private sealed class MutableAttendance : ISimulationAttendanceSource
    {
        private readonly Dictionary<Guid, bool> _rows = [];
        public bool Fail { get; set; }
        public Guid? Omit { get; set; }
        public Task WaitFor { get; set; } = Task.CompletedTask;

        public void Set(Guid id, bool checkedIn) => _rows[id] = checkedIn;

        public async Task<IReadOnlyList<SimulationAttendanceState>> LoadAttendanceAsync(
            IReadOnlyCollection<Guid> registrationIds,
            CancellationToken cancellationToken = default)
        {
            if (Fail)
            {
                throw new InvalidOperationException("db");
            }

            await WaitFor.WaitAsync(cancellationToken);
            return registrationIds.Where(id => id != Omit).Select(id => new SimulationAttendanceState(
                id, false, _rows.TryGetValue(id, out var present) && present ? DateTime.UtcNow : null, null)).ToList();
        }
    }

    private sealed class RecordingGateway : ISimulationCommitGateway
    {
        public int Calls { get; private set; }
        public int LastDraftCount { get; private set; }
        public Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? Handler { get; set; }

        public Task<SimulationCommitBatch> CommitAsync(
            SimulationCommitCommand command,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastDraftCount = command.Drafts.Count;
            if (Handler is not null)
            {
                return Handler(command);
            }

            return Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(
                    draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, 1)).ToList()));
        }
    }
}
