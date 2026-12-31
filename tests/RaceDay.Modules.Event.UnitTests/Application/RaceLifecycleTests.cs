using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Trạng thái giải theo các nút giả lập và công bố kết quả.</summary>
public sealed class RaceLifecycleTests
{
    /// <summary>10:00 ngày 05/01/2027 giờ Việt Nam.</summary>
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);

    private readonly Guid _organizerId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventDistance _first;
    private readonly EventDistance _second;
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly ISimulationDemoGate _gate = Substitute.For<ISimulationDemoGate>();

    public RaceLifecycleTests()
    {
        _race = RaceEvent.CreateDraft(_organizerId, "Run", "Hà Nội", new DateOnly(2027, 6, 1),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 200);
        _first = EventDistance.Create(_race.Id, "5K", 5, 100, 0);
        _first.SetBibConfig("5", 1, 100);
        _second = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _second.SetBibConfig("10", 1, 100);
        _race.ReplaceDistances([_first, _second]);
        _race.ReplaceDocuments([
            EventDocument.Create(_race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(_race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        _race.SetRegistrationOpensAt(Now.AddDays(-2));
        _race.SubmitForApproval();
        _race.Approve();
        Assert.True(_race.TryAutoOpenRegistration(Now.AddDays(-1)));

        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _user.UserId.Returns(_organizerId);
        _gate.Enabled.Returns(true);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private EventRegistration Runner(EventDistance distance, bool finished)
    {
        var reg = EventRegistration.Create(_race.Id, distance.Id, Guid.NewGuid(), "A", "a@test.vn", "0900000000",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm("1001");
        if (finished) reg.SetLeaderboardResult(Now, Now.AddSeconds(1800), 1800);
        return reg;
    }

    private Task PublishAsync(EventDistance distance)
    {
        var prizes = Substitute.For<IEventPrizeRepository>();
        prizes.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventPrize>());
        var awards = Substitute.For<IEventPrizeAwardRepository>();
        awards.ListByDistanceAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<EventPrizeAward>());
        return new SetDistanceResultsPublishedCommandHandler(
                _events, _registrations, prizes, awards, _uow, _user, Substitute.For<IEventBus>(), CloseOut())
            .Handle(new SetDistanceResultsPublishedCommand(_race.Id, distance.Id, true), default);
    }

    [Fact]
    public async Task Opening_check_in_closes_registration_and_leaves_the_other_distance_alone()
    {
        await OpenCheckInAsync(_first);

        Assert.Equal(RaceEventStatus.Closed, _race.Status);
        Assert.Equal(new DateOnly(2027, 6, 1), _race.EventDate);
        Assert.Equal((new DateTime(2027, 1, 5, 10, 0, 0), new DateTime(2027, 1, 5, 11, 0, 0)),
            (_first.CheckInOpensAt, _first.CheckInClosesAt));
        Assert.Null(_second.CheckInOpensAt);
        Assert.Null(_race.KitPickupOpensAt);
    }

    private Task<KitPickupInfoDto> OpenCheckInAsync(EventDistance distance)
        => new OpenSimulationRunnerCheckInCommandHandler(_events, _uow, _user, _gate, new FixedClock())
            .Handle(new OpenSimulationRunnerCheckInCommand(_race.Id, distance.Id), default);

    [Fact]
    public async Task Opening_check_in_again_lets_a_started_distance_take_new_runners()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());
        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);
        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _second.Id), default);
        Assert.Throws<DomainException>(() => _first.EnsureCheckInOpen(Now));

        await OpenCheckInAsync(_first);

        _first.EnsureCheckInOpen(Now);
        Assert.Throws<DomainException>(() => _second.EnsureCheckInOpen(Now));
    }

    [Fact]
    public async Task Starting_a_run_closes_registration_and_waits_for_the_official_start()
    {
        await new SimulationRaceLifecycle(_events, _uow, new FixedClock()).OnRunStartedAsync(_race.Id);
        Assert.Equal(RaceEventStatus.Closed, _race.Status);
    }

    [Fact]
    public async Task Start_now_moves_the_race_to_in_progress_and_is_refused_once_completed()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());
        var handler = StartNowHandler();
        var result = await handler.Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);
        Assert.Equal(RaceEventStatus.InProgress, _race.Status);
        Assert.Equal(("2027-01-05", "10:00", "12:00", "2027-01-05"),
            (result.EventDate, result.StartAt, result.EndAt, result.EndDate));
        Assert.Equal(new DateOnly(2027, 1, 5), _race.EndDate);

        _race.FinishDistance(_first.Id, new HashSet<Guid> { _first.Id }, Now);
        Assert.Equal(RaceEventStatus.Completed, _race.Status);
        await Assert.ThrowsAsync<DomainException>(
            () => handler.Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default));
    }

    private readonly IRaceStatusChangeRepository _changes = Substitute.For<IRaceStatusChangeRepository>();
    private readonly IStartScanExistsQuery _scans = Substitute.For<IStartScanExistsQuery>();

    private SimulationStartNowCommandHandler StartNowHandler()
        => new(_events, _user, _gate, _uow, new FixedClock(), _registrations, _changes);

    private DistanceCloseOut CloseOut() => new(_changes, _scans);

    private DistanceCompletion Completion() => new(_events, _registrations, _uow, new FixedClock(), CloseOut());

    [Fact]
    public async Task Start_now_turns_runners_without_check_in_into_dns_and_blocks_their_check_in()
    {
        var staff = Guid.NewGuid();
        var absent = Runner(_first, finished: false);
        var present = Runner(_first, finished: false);
        present.CheckIn(staff, Now.AddMinutes(-5));
        var started = Runner(_first, finished: false);
        started.RecordChipStart(Now.AddMinutes(-1));
        var otherDistance = Runner(_second, finished: false);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([absent, present, started, otherDistance]);
        // Khung giờ check-in còn mở thêm 1 giờ.
        _race.SetKitPickup(new DateTime(2027, 1, 5, 9, 0, 0), new DateTime(2027, 1, 5, 11, 0, 0), null);

        var result = await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);

        Assert.Equal(1, result.DnsCount);
        Assert.Equal((RaceStatus.DNS, RegistrationStatus.Confirmed), (absent.RaceStatus, absent.Status));
        Assert.Equal(RaceStatus.NotStarted, present.RaceStatus);
        Assert.Equal(RaceStatus.Running, started.RaceStatus);
        Assert.Equal(RaceStatus.NotStarted, otherDistance.RaceStatus);
        await _changes.Received(1).AddAsync(Arg.Is<RaceStatusChange>(c =>
            c.RegistrationId == absent.Id && c.ChangedByUserId == _organizerId), Arg.Any<CancellationToken>());
        Assert.Throws<DomainException>(() => absent.CheckIn(staff, Now));
        Assert.True(otherDistance.CheckIn(staff, Now));
        Assert.Equal(new DateTime(2027, 1, 5, 11, 0, 0), _race.KitPickupClosesAt);

        Assert.Equal(0, (await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default)).DnsCount);
    }

    [Fact]
    public async Task Opening_staff_check_in_one_hour_before_the_start_does_not_mark_dns()
    {
        var absent = Runner(_first, finished: false);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns([absent]);

        var result = await StartNowHandler().Handle(new SimulationStartNowCommand(
            _race.Id, _first.Id, SimulationStartNowCommand.OpenCheckInLeadMinutes), default);

        Assert.Equal(0, result.DnsCount);
        Assert.Equal(RaceStatus.NotStarted, absent.RaceStatus);
    }

    [Fact]
    public async Task Start_now_marks_only_that_distance_as_started_and_a_later_start_time_clears_it()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());

        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);
        Assert.Equal(Now, _first.StartedAtUtc);
        Assert.Null(_second.StartedAtUtc);

        await StartNowHandler().Handle(new SimulationStartNowCommand(
            _race.Id, _first.Id, SimulationStartNowCommand.OpenCheckInLeadMinutes), default);
        Assert.Null(_first.StartedAtUtc);
    }

    [Fact]
    public async Task Start_now_on_a_finished_distance_begins_a_new_run_and_leaves_the_others_alone()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());
        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);
        var third = AddDistance("21K");
        var runners = new HashSet<Guid> { _first.Id, _second.Id, third.Id };
        _race.FinishDistance(_first.Id, runners, Now.AddMinutes(-30));
        _race.FinishDistance(third.Id, runners, Now.AddMinutes(-20));

        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);

        Assert.Null(_first.FinishedAtUtc);
        Assert.Equal(Now.AddMinutes(-20), third.FinishedAtUtc);
        Assert.False(_race.FinishDistance(_second.Id, runners, Now));
        Assert.Equal(RaceEventStatus.InProgress, _race.Status);
        Assert.True(_race.FinishDistance(_first.Id, runners, Now));
        Assert.Equal(RaceEventStatus.Completed, _race.Status);
    }

    [Fact]
    public async Task Start_now_keeps_a_distance_with_published_results_finished()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([Runner(_first, finished: true), Runner(_second, finished: false)]);
        await PublishAsync(_first);
        var finishedAt = _first.FinishedAtUtc;
        Assert.NotNull(finishedAt);

        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);

        Assert.Equal(finishedAt, _first.FinishedAtUtc);
    }

    [Theory]
    [InlineData(RaceEventStatus.Draft)]
    [InlineData(RaceEventStatus.Rejected)]
    [InlineData(RaceEventStatus.PendingApproval)]
    public async Task Start_now_on_a_race_that_is_not_approved_keeps_check_in_open_for_the_real_race_day(RaceEventStatus status)
    {
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(_race, status);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());

        await StartNowHandler().Handle(new SimulationStartNowCommand(_race.Id, _first.Id), default);

        Assert.Null(_first.StartedAtUtc);
    }

    /// <summary>Giải đã duyệt không cho thay danh sách cự ly nên thêm thẳng vào danh sách.</summary>
    private EventDistance AddDistance(string name)
    {
        var distance = EventDistance.Create(_race.Id, name, 21, 100, 0);
        ((List<EventDistance>)typeof(RaceEvent)
            .GetField("_distances", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(_race)!).Add(distance);
        return distance;
    }

    [Fact]
    public async Task Ending_a_distance_leaves_nobody_running_or_not_started()
    {
        var finished = Runner(_first, finished: true);
        var running = Runner(_first, finished: false);
        running.RecordChipStart(Now.AddMinutes(-40));
        var checkedInOnly = Runner(_first, finished: false);
        checkedInOnly.CheckIn(Guid.NewGuid(), Now.AddHours(-1));
        var scannedOnCourse = Runner(_first, finished: false);
        var ranInSimulation = Runner(_first, finished: false);
        var pending = EventRegistration.Create(_race.Id, _first.Id, Guid.NewGuid(), "P", "p@test.vn", "0900000000",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        pending.MarkPaidPendingApproval();
        var otherDistance = Runner(_second, finished: false);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([finished, running, checkedInOnly, scannedOnCourse, ranInSimulation, pending, otherDistance]);
        _scans.FindRegistrationsWithScansAsync(default!, default!, default)
            .ReturnsForAnyArgs(new HashSet<Guid> { scannedOnCourse.Id });
        var end = new DistanceEnd(RanInSimulation: new HashSet<Guid> { finished.Id, ranInSimulation.Id });

        var closed = await Completion().FinishAsync(_race.Id, _first.Id, end);

        Assert.Equal(RaceStatus.Finished, finished.RaceStatus);
        Assert.Equal(RaceStatus.DNF, running.RaceStatus);
        Assert.Equal(RaceStatus.DNS, checkedInOnly.RaceStatus);
        Assert.Equal(RaceStatus.DNF, scannedOnCourse.RaceStatus);
        Assert.Equal(RaceStatus.DNF, ranInSimulation.RaceStatus);
        Assert.Equal((RegistrationStatus.PendingApproval, RaceStatus.NotStarted), (pending.Status, pending.RaceStatus));
        Assert.Equal(RaceStatus.NotStarted, otherDistance.RaceStatus);
        Assert.All(closed, x => Assert.Equal((Guid.Empty, Now), (x.Change.ChangedByUserId, x.Change.ChangedAtUtc)));
        await _changes.Received(4).AddAsync(Arg.Any<RaceStatusChange>(), Arg.Any<CancellationToken>());

        Assert.Empty(await Completion().FinishAsync(_race.Id, _first.Id, end));
    }

    [Fact]
    public async Task Ending_a_distance_uses_the_simulation_decision_of_a_gun_only_runner()
    {
        var disqualified = Runner(_first, finished: false);
        disqualified.CheckIn(Guid.NewGuid(), Now.AddHours(-1));
        disqualified.ConfirmKitCollected(Guid.NewGuid(), Now.AddHours(-1));
        Assert.True(disqualified.MarkGunStart(Now.AddMinutes(-30)));
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns([disqualified]);
        var decision = new SimulationStatusDraft(Guid.NewGuid(), "DQ", "Chạy sai đường", _organizerId, "cp-1", Now);

        var closed = await Completion().FinishAsync(_race.Id, _first.Id, new DistanceEnd(
            SimulationDecisions: new Dictionary<Guid, SimulationStatusDraft> { [disqualified.Id] = decision }));

        Assert.Equal(RaceStatus.DQ, disqualified.RaceStatus);
        var change = Assert.Single(closed).Change;
        Assert.Equal(("Chạy sai đường", _organizerId, (Guid?)decision.RunId), (change.Reason, change.ChangedByUserId, change.SimulationRunId));
    }

    [Fact]
    public async Task Publishing_results_closes_the_remaining_runners_in_the_same_save()
    {
        var running = Runner(_first, finished: false);
        running.RecordChipStart(Now.AddMinutes(-40));
        var absent = Runner(_first, finished: false);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([Runner(_first, finished: true), running, absent]);

        await PublishAsync(_first);

        Assert.Equal((RaceStatus.DNF, RaceStatus.DNS), (running.RaceStatus, absent.RaceStatus));
        await _changes.Received(2).AddAsync(Arg.Any<RaceStatusChange>(), Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.Equal(RaceEventStatus.Completed, _race.Status);
    }

    [Fact]
    public async Task Committed_results_finish_the_distance_then_publishing_the_last_one_completes_the_race()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([Runner(_first, finished: true), Runner(_second, finished: true)]);

        await Completion().FinishAsync(_race.Id, _first.Id);
        Assert.NotNull(_first.FinishedAtUtc);
        Assert.NotEqual(RaceEventStatus.Completed, _race.Status);

        await PublishAsync(_second);
        Assert.Equal(RaceEventStatus.Completed, _race.Status);
    }

    [Fact]
    public async Task Race_keeps_running_while_another_distance_still_has_runners_without_results()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>())
            .Returns([Runner(_first, finished: true), Runner(_second, finished: false)]);

        await PublishAsync(_first);

        Assert.NotNull(_first.FinishedAtUtc);
        Assert.Null(_second.FinishedAtUtc);
        Assert.NotEqual(RaceEventStatus.Completed, _race.Status);
    }

    [Fact]
    public async Task Publishing_an_empty_result_list_does_not_finish_anything()
    {
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns([Runner(_first, finished: false)]);

        await PublishAsync(_first);

        Assert.Null(_first.FinishedAtUtc);
        Assert.Equal(RaceEventStatus.RegistrationOpen, _race.Status);
        await _changes.DidNotReceive().AddAsync(Arg.Any<RaceStatusChange>(), Arg.Any<CancellationToken>());
    }
}
