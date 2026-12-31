using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.BroomWagon;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Domain.RunnerMonitoring;
using RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

public sealed class BroomWagonArrivalTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid DistanceId = Guid.NewGuid();
    private static readonly Guid OtherDistanceId = Guid.NewGuid();
    private static readonly Guid Start = Guid.NewGuid();
    private static readonly Guid Cp1 = Guid.NewGuid();
    private static readonly Guid Cp2 = Guid.NewGuid();
    private static readonly Guid Finish = Guid.NewGuid();
    private static readonly Guid BroomUser = Guid.NewGuid();
    // Race day 2026-12-06, 21K starts 05:00 Vietnam time = 22:00 UTC the day before.
    private static readonly DateTime StartUtc = new(2026, 12, 5, 22, 0, 0, DateTimeKind.Utc);

    private readonly IEventCutoffScheduleQuery _schedule = Substitute.For<IEventCutoffScheduleQuery>();
    private readonly IBroomArrivalRepository _arrivals = Substitute.For<IBroomArrivalRepository>();
    private readonly ICheckpointScanRepository _scans = Substitute.For<ICheckpointScanRepository>();
    private readonly IBroomDnfWriter _dnf = Substitute.For<IBroomDnfWriter>();

    public BroomWagonArrivalTests()
    {
        var distance = new EventCutoffDistance(DistanceId, "21K", new TimeOnly(5, 0),
        [
            new EventCutoffCheckpoint(Start, "Xuất phát", 0, 0, "Start", null, "map-start"),
            new EventCutoffCheckpoint(Cp1, "CP1", 5, 1, "Checkpoint", "07:00", "map-cp1"),
            new EventCutoffCheckpoint(Cp2, "CP2", 10, 2, "Checkpoint", "08:00", "map-cp2"),
            new EventCutoffCheckpoint(Finish, "Đích", 21, 3, "Finish", null, "map-finish")
        ]);
        var other = new EventCutoffDistance(OtherDistanceId, "10K", null, []);
        _schedule.ListRaceDayEventsAsync(default, default, default).ReturnsForAnyArgs(
            [new EventCutoffSchedule(EventId, "Night Run", new DateOnly(2026, 12, 6), [distance, other], new TimeOnly(4, 30))]);
        _arrivals.TryAddAsync(default!, default).ReturnsForAnyArgs(true);
    }

    private BroomWagonArrivalSink Sink() => new(_schedule, _arrivals, NullLogger<BroomWagonArrivalSink>.Instance);

    private static BroomCheckpointProximity Near(string courseCheckpointId, DateTime at, Guid? distanceId = null) => new(
        new StaffIncidentStaff(EventId, BroomUser, "Phạm Xe", "race-staff", "Xe chốt đoàn"),
        distanceId ?? DistanceId, courseCheckpointId, new StaffIncidentPoint(10.8, 106.7, 8), new DateTimeOffset(at));

    [Fact]
    public async Task FirstSampleAfterStart_RecordsArrival_WithLabel()
    {
        var label = await Sink().RecordProximityAsync(Near("map-cp2", StartUtc.AddHours(2)));

        Assert.Equal("21K · CP2 (km 10)", label);
        await _arrivals.Received(1).TryAddAsync(Arg.Is<StaffIncident>(x =>
            x.Kind == StaffIncidentKind.BroomCheckpoint && x.CheckpointId == Cp2 && x.DistanceId == DistanceId
            && x.ZoneName == "21K · CP2 (km 10)" && x.UserId == BroomUser && x.DnfAppliedAtUtc == null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ignored_BeforeStart_AtStartCheckpoint_UnknownCheckpoint_OrAlreadyReached()
    {
        Assert.Null(await Sink().RecordProximityAsync(Near("map-cp1", StartUtc.AddMinutes(-1))));
        Assert.Null(await Sink().RecordProximityAsync(Near("map-start", StartUtc.AddHours(1))));
        Assert.Null(await Sink().RecordProximityAsync(Near("not-on-event", StartUtc.AddHours(1))));
        _arrivals.ExistsAsync(EventId, Cp1, Arg.Any<CancellationToken>()).Returns(true);
        Assert.Null(await Sink().RecordProximityAsync(Near("map-cp1", StartUtc.AddHours(1))));
        await _arrivals.DidNotReceiveWithAnyArgs().TryAddAsync(default!, default);
    }

    [Fact]
    public void Start_FallsBackToEventStartTime()
    {
        var schedule = new EventCutoffSchedule(EventId, "Run", new DateOnly(2026, 12, 6), [], new TimeOnly(4, 30));
        Assert.Equal(new DateTime(2026, 12, 5, 21, 30, 0, DateTimeKind.Utc),
            BroomSweep.StartUtc(schedule, new EventCutoffDistance(OtherDistanceId, "10K", null, [])));
    }

    [Fact]
    public void Start_UsesTheOwnDayOfTheDistance()
    {
        var schedule = new EventCutoffSchedule(EventId, "Run", new DateOnly(2026, 12, 6), [], new TimeOnly(4, 30));
        Assert.Equal(StartUtc.AddDays(2),
            BroomSweep.StartUtc(schedule, new EventCutoffDistance(DistanceId, "21K", new TimeOnly(5, 0), [], new DateOnly(2026, 12, 8))));
    }

    [Fact]
    public async Task Sweep_DnfsOnlyRunningRunnersOfThatDistanceWithNoPassageHereOrLater()
    {
        var arrivedAt = StartUtc.AddHours(3);
        var arrival = StaffIncident.BroomArrived(new StaffIncidentAuthor(EventId, BroomUser, "Phạm Xe", "race-staff", null),
            DistanceId, Cp1, "21K · CP1 (km 5)", new StaffIncidentLocation(10.8, 106.7, 8), arrivedAt);
        _arrivals.ListPendingDnfAsync(default, default).ReturnsForAnyArgs([arrival]);

        Guid behind = Guid.NewGuid(), passedHere = Guid.NewGuid(), passedLater = Guid.NewGuid(),
            finished = Guid.NewGuid(), otherDistance = Guid.NewGuid(), notStarted = Guid.NewGuid();
        _schedule.ListRaceRunnersAsync(EventId, Arg.Any<CancellationToken>()).Returns(
        [
            new EventRaceRunner(behind, DistanceId, "1002", "A", "Running", StartUtc),
            new EventRaceRunner(passedHere, DistanceId, "1003", "B", "Running", StartUtc),
            new EventRaceRunner(passedLater, DistanceId, "1004", "C", "Running", StartUtc),
            new EventRaceRunner(finished, DistanceId, "1005", "D", "Finished", StartUtc),
            new EventRaceRunner(otherDistance, OtherDistanceId, "2001", "E", "Running", StartUtc),
            new EventRaceRunner(notStarted, DistanceId, "1006", "F", "NotStarted", null)
        ]);
        _scans.ListFirstPassagesByCheckpointsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new CheckpointFirstPassage(passedHere, Cp1, arrivedAt.AddMinutes(-5)),
            new CheckpointFirstPassage(passedLater, Cp2, arrivedAt.AddMinutes(-1))
        ]);
        _dnf.MarkDnfAsync(EventId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), BroomUser, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<IReadOnlyCollection<Guid>>(1).Select(id => new BroomDnfResult(id, "1002")).ToArray());

        var handler = new ApplyBroomDnfCommandHandler(_arrivals, _schedule, _scans, _dnf, NullLogger<ApplyBroomDnfCommandHandler>.Instance);
        var count = await handler.Handle(new ApplyBroomDnfCommand(arrivedAt.AddMinutes(3), TimeSpan.FromMinutes(2)), CancellationToken.None);

        Assert.Equal(1, count);
        await _scans.Received(1).ListFirstPassagesByCheckpointsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 3 && !ids.Contains(Start)), Arg.Any<CancellationToken>());
        await _dnf.Received(1).MarkDnfAsync(EventId,
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(behind)),
            Arg.Is<string>(r => r.Contains("CP1") && r.Contains("08:00")), BroomUser, arrivedAt.AddMinutes(3), Arg.Any<CancellationToken>());
        Assert.Equal(1, arrival.DnfCount);
        Assert.Equal("BIB: 1002", arrival.Description);
        await _arrivals.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Broom_EndsTheDistance_OnlyAtTheFinish_AfterTheDnf(bool atFinish)
    {
        var arrival = StaffIncident.BroomArrived(new StaffIncidentAuthor(EventId, BroomUser, "Phạm Xe", "race-staff", null),
            DistanceId, atFinish ? Finish : Cp2, "x", new StaffIncidentLocation(10.8, 106.7, 8), StartUtc.AddHours(3));
        _arrivals.ListPendingDnfAsync(default, default).ReturnsForAnyArgs([arrival]);
        var runner = Guid.NewGuid();
        _schedule.ListRaceRunnersAsync(EventId, Arg.Any<CancellationToken>()).Returns(
            [new EventRaceRunner(runner, DistanceId, "1002", "A", "Running", StartUtc)]);
        _scans.ListFirstPassagesByCheckpointsAsync(default!, default).ReturnsForAnyArgs([]);
        _dnf.MarkDnfAsync(default, default!, default!, default, default, default).ReturnsForAnyArgs([new BroomDnfResult(runner, "1002")]);
        var finisher = Substitute.For<IDistanceFinisher>();
        var handler = new ApplyBroomDnfCommandHandler(
            _arrivals, _schedule, _scans, _dnf, NullLogger<ApplyBroomDnfCommandHandler>.Instance, finisher);

        await handler.Handle(new ApplyBroomDnfCommand(StartUtc.AddHours(4), TimeSpan.FromMinutes(2)), CancellationToken.None);

        Assert.NotNull(arrival.DnfAppliedAtUtc);
        if (!atFinish)
        {
            await finisher.DidNotReceiveWithAnyArgs().FinishAsync(default, default, default);
            return;
        }

        Received.InOrder(() =>
        {
            _dnf.MarkDnfAsync(EventId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<string>(), BroomUser, Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
            finisher.FinishAsync(EventId, DistanceId, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Sweep_ClosesArrival_WhenEventIsNoLongerRacing()
    {
        var arrival = StaffIncident.BroomArrived(new StaffIncidentAuthor(Guid.NewGuid(), BroomUser, "Phạm Xe", "race-staff", null),
            DistanceId, Cp1, "x", new StaffIncidentLocation(10.8, 106.7, 8), StartUtc);
        _arrivals.ListPendingDnfAsync(default, default).ReturnsForAnyArgs([arrival]);
        var handler = new ApplyBroomDnfCommandHandler(_arrivals, _schedule, _scans, _dnf, NullLogger<ApplyBroomDnfCommandHandler>.Instance);

        Assert.Equal(0, await handler.Handle(new ApplyBroomDnfCommand(StartUtc.AddHours(1), TimeSpan.FromMinutes(2)), CancellationToken.None));
        Assert.Equal(0, arrival.DnfCount);
        Assert.NotNull(arrival.DnfAppliedAtUtc);
        await _dnf.DidNotReceiveWithAnyArgs().MarkDnfAsync(default, default!, default!, default, default, default);
    }

    [Fact]
    public void MarkDnfApplied_OnlyOnce_AndOnlyForBroom()
    {
        var arrival = StaffIncident.BroomArrived(new StaffIncidentAuthor(EventId, BroomUser, "Phạm Xe", "race-staff", null),
            DistanceId, Cp1, "x", new StaffIncidentLocation(10.8, 106.7, 8), StartUtc);
        arrival.MarkDnfApplied(StartUtc.AddMinutes(3), ["1", "2"]);
        arrival.MarkDnfApplied(StartUtc.AddMinutes(4), []);
        Assert.Equal(2, arrival.DnfCount);
        Assert.Equal(StartUtc.AddMinutes(3), arrival.DnfAppliedAtUtc);

        var exit = StaffIncident.LeftZone(new StaffIncidentAuthor(EventId, BroomUser, "A", "race-staff", null),
            new StaffIncidentLocation(10, 106, 5), StartUtc);
        Assert.Throws<RaceDay.Shared.Domain.Exceptions.DomainException>(() => exit.MarkDnfApplied(StartUtc, []));
    }
}
