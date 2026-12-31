using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Modules.Positioning.Application;
using RaceDay.Modules.Positioning.Contracts;
using RaceDay.Modules.Positioning.Domain;
using RaceDay.Modules.Positioning.Infrastructure;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Positioning.UnitTests;

public sealed class PositioningTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid StaffId = Guid.NewGuid();
    private static readonly Guid DistanceId = Guid.NewGuid();
    private static readonly Guid OrganizerId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-11-14T08:00:00Z");

    [Theory]
    [InlineData(0.0044, "inside")]
    [InlineData(0.005, "outside")]
    [InlineData(0.0045, "uncertain")]
    public async Task Report_CheckpointRadiusAccountsForGpsAccuracy(double deltaLatitude, string expected)
    {
        var fixture = new Fixture([$"map:{DistanceId}:checkpoint"]);
        var result = await fixture.Handle(new ReportPositionBody(deltaLatitude, 0, 5, Now));
        Assert.Equal(expected, result?.ZoneStatus);
        if (expected == "outside") fixture.Alerts.Received(1).Publish(Arg.Any<PositionAlert>());
        else fixture.Alerts.DidNotReceive().Publish(Arg.Any<PositionAlert>());
    }

    [Theory]
    [InlineData(0.0005, "inside")]
    [InlineData(0.0012, "outside")]
    public async Task Report_MobileAreaFollowsCourseSegments(double latitude, string expected)
    {
        var fixture = new Fixture(["duty:float"]);
        var result = await fixture.Handle(new ReportPositionBody(latitude, 0.005, 3, Now));
        Assert.Equal(expected, result?.ZoneStatus);
    }

    [Fact]
    public async Task Report_RejectsUnknownStaffAndInvalidSamples()
    {
        var fixture = new Fixture([]);
        Assert.Null(await fixture.Handle(new ReportPositionBody(0, 0, 5, Now), Guid.NewGuid()));
        await Assert.ThrowsAsync<DomainException>(() => fixture.Handle(new ReportPositionBody(91, 0, 1, Now)));
        await Assert.ThrowsAsync<DomainException>(() => fixture.Handle(new ReportPositionBody(0, 0, 1, Now.AddMinutes(-3))));
        Assert.Equal("unconfigured", (await fixture.Handle(new ReportPositionBody(0, 0, 5, Now)))?.ZoneStatus);
    }

    [Theory]
    [InlineData(61, false)]
    [InlineData(60, true)]
    [InlineData(-1, true)]
    [InlineData(null, false)]
    public async Task Report_TracksRegardlessOfWhenAlertsStart(int? minutesUntilStart, bool alertsEnabled)
    {
        var fixture = new Fixture(["duty:float"], minutesUntilStart);
        var result = await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));

        Assert.Equal("outside", result?.ZoneStatus);
        await fixture.Tracker.Received(1).RecordAsync(EventId, StaffId, Arg.Any<PositionSample>(),
            alertsEnabled ? true : null, Arg.Any<CancellationToken>());
        fixture.Alerts.Received(1).Publish(EventId, Arg.Is<LiveStaffPosition>(position => position.UserId == StaffId));
        if (alertsEnabled) fixture.Alerts.Received(1).Publish(Arg.Any<PositionAlert>());
        else fixture.Alerts.DidNotReceive().Publish(Arg.Any<PositionAlert>());
    }

    [Theory]
    [InlineData(0.0003, 0.0, 10, true)]     // ~33 m from the checkpoint, good GPS
    [InlineData(0.0006, 0.0, 10, false)]    // ~67 m: not there yet
    [InlineData(0.0003, 0.0, 60, false)]    // GPS too inaccurate to tell
    [InlineData(0.0100, 0.0100, 5, false)]  // at the start: never counts
    public async Task Broom_ReportsCheckpointArrival_OnlyWhenClose(double lat, double lng, double accuracy, bool expected)
    {
        var fixture = new Fixture(["duty:broom"]);
        fixture.Brooms.RecordProximityAsync(default!, default).ReturnsForAnyArgs("10K · Checkpoint (km 1)");
        var receipt = await fixture.Handle(new ReportPositionBody(lat, lng, accuracy, Now));

        if (expected)
        {
            await fixture.Brooms.Received(1).RecordProximityAsync(Arg.Is<BroomCheckpointProximity>(p =>
                p.CourseCheckpointId == "checkpoint" && p.DistanceId == DistanceId && p.Staff.UserId == StaffId),
                Arg.Any<CancellationToken>());
            Assert.Equal("10K · Checkpoint (km 1)", receipt?.BroomCheckpoint);
        }
        else
        {
            await fixture.Brooms.DidNotReceiveWithAnyArgs().RecordProximityAsync(default!, default);
            Assert.Null(receipt?.BroomCheckpoint);
        }
    }

    [Fact]
    public async Task Broom_IgnoredForOtherDuties_AndBeforeRaceDayWindow_AndSinkErrorsDoNotFailReport()
    {
        var other = new Fixture(["duty:float"]);
        await other.Handle(new ReportPositionBody(0.0003, 0, 5, Now));
        await other.Brooms.DidNotReceiveWithAnyArgs().RecordProximityAsync(default!, default);

        var early = new Fixture(["duty:broom"], minutesUntilStart: 120);
        await early.Handle(new ReportPositionBody(0.0003, 0, 5, Now));
        await early.Brooms.DidNotReceiveWithAnyArgs().RecordProximityAsync(default!, default);

        var failing = new Fixture(["duty:broom"]);
        failing.Brooms.RecordProximityAsync(default!, default).ThrowsAsyncForAnyArgs(new InvalidOperationException("db down"));
        Assert.Equal("unconfigured", (await failing.Handle(new ReportPositionBody(0.0003, 0, 5, Now)))?.ZoneStatus);
    }

    [Fact]
    public async Task ListLivePositions_ReturnsOnlyGpsSharersWithFreshSamplesToEventMembers()
    {
        var fixture = new Fixture(["duty:float"], minutesUntilStart: 300);
        var otherStaffId = Guid.NewGuid();
        var staleId = Guid.NewGuid();
        var staff = new[]
        {
            new PositioningStaffAssignment(Guid.NewGuid(), StaffId, "Photo", "photographer", [new("duty:float", null)]),
            new PositioningStaffAssignment(Guid.NewGuid(), otherStaffId, "Staff", "race-staff", [new($"map:{DistanceId}:cp-2", "Checkpoint 2")]),
            new PositioningStaffAssignment(Guid.NewGuid(), staleId, "Offline", "race-staff", [])
        };
        fixture.Staff.ListActiveAsync(EventId, null, Arg.Any<CancellationToken>()).Returns(staff);
        foreach (var member in staff)
        {
            var capturedAt = member.UserId == staleId ? Now.AddSeconds(-21) : Now;
            fixture.Tracker.GetLatestAsync(EventId, member.UserId, Arg.Any<CancellationToken>())
                .Returns(new PositionSample(new GeoPoint(21, 105), 3, capturedAt));
        }

        var courses = Substitute.For<IEventCoursesReadQuery>();
        courses.ListAsync(EventId, Arg.Any<CancellationToken>()).Returns(Array.Empty<RaceCourseSnapshot>());
        var query = new ListLiveStaffPositionsQueryHandler(fixture.Access, fixture.Staff, fixture.Tracker, courses, fixture.CheckIns, new FixedClock());
        Assert.Null(await query.Handle(new(EventId, Guid.NewGuid(), 0), CancellationToken.None));
        var result = await query.Handle(new(EventId, StaffId, 0), CancellationToken.None);
        Assert.NotNull(result);
        Assert.Null(result.NextOffset);
        // otherStaffId is race-staff at a checkpoint: not shown even with a fresh sample.
        var only = Assert.Single(result.Items);
        Assert.True(only.UserId == StaffId && only.Roles.Single() == "photographer" && only.Latitude == 21);
        Assert.Equal("Photo", only.Name);
        Assert.Equal("live", only.GpsStatus);
    }

    [Fact]
    public async Task ListLivePositions_IncludesPhotographerNameZoneAndMissingGps()
    {
        var fixture = new Fixture(["duty:float"]);
        var missingId = Guid.NewGuid();
        fixture.Staff.ListActiveAsync(EventId, null, Arg.Any<CancellationToken>()).Returns(
        [
            new PositioningStaffAssignment(Guid.NewGuid(), StaffId, "Lan", "photographer", [new("duty:float", "Course")]),
            new PositioningStaffAssignment(Guid.NewGuid(), missingId, "Mai", "photographer", [new("duty:float", "Course")])
        ]);
        fixture.Tracker.GetLatestAsync(EventId, StaffId, Arg.Any<CancellationToken>())
            .Returns(new PositionSample(new GeoPoint(0, 0), 5, Now));
        fixture.Tracker.GetLatestAsync(EventId, missingId, Arg.Any<CancellationToken>())
            .Returns((PositionSample?)null);
        var courses = Substitute.For<IEventCoursesReadQuery>();
        courses.ListAsync(EventId, Arg.Any<CancellationToken>()).Returns(
        [
            new RaceCourseSnapshot(EventId, DistanceId, "Course", 5,
                [new RaceCoursePoint(0, 0), new RaceCoursePoint(0, 0.01)],
                [new RaceCourseCheckpoint("checkpoint", "Checkpoint", 1, 0, 0, "cp")])
        ]);

        var query = new ListLiveStaffPositionsQueryHandler(
            fixture.Access, fixture.Staff, fixture.Tracker, courses, fixture.CheckIns, new FixedClock());
        Assert.Null(await query.Handle(new(EventId, Guid.NewGuid(), 0), CancellationToken.None));
        var result = await query.Handle(new(EventId, OrganizerId, 0), CancellationToken.None);
        Assert.NotNull(result);
        Assert.Equal(2, result.Items.Count);
        var live = result.Items.Single(item => item.UserId == StaffId);
        Assert.Equal("Lan", live.Name);
        Assert.Equal("inside", live.ZoneStatus);
        Assert.Equal("live", live.GpsStatus);
        var missing = result.Items.Single(item => item.UserId == missingId);
        Assert.Equal("Mai", missing.Name);
        Assert.Null(missing.Latitude);
        Assert.Equal("missing", missing.GpsStatus);
        Assert.Equal("unavailable", missing.ZoneStatus);
    }

    [Fact]
    public async Task Tracker_AlertsOncePerExitAndIgnoresStaleSamples()
    {
        using var tracker = new CachedPositionTracker(new MemoryCache());
        async Task<bool> Send(int offset, bool? outside) => (await tracker.RecordAsync(EventId, StaffId,
            new PositionSample(new GeoPoint(0, 0), 1, Now.AddSeconds(offset)), outside, CancellationToken.None)).BecameOutside;
        Task<PositionRecordResult> Record(int offset, bool? outside) => tracker.RecordAsync(EventId, StaffId,
            new PositionSample(new GeoPoint(0, 0), 1, Now.AddSeconds(offset)), outside, CancellationToken.None);

        Assert.False(await Send(0, false));
        Assert.True(await Send(5, true));
        Assert.False(await Send(10, true));
        Assert.False(await Send(15, null));
        Assert.False((await Record(12, false)).Accepted);
        Assert.False(await Send(20, true));
        Assert.False(await Send(25, false));
        Assert.True(await Send(30, true));
        var latest = await tracker.GetLatestAsync(EventId, StaffId, CancellationToken.None);
        Assert.Equal(Now.AddSeconds(30), latest?.CapturedAtUtc);
    }

    [Fact]
    public async Task Stream_SendsAlertsOnlyToTheStaffWhoLeftTheZone()
    {
        var stream = new PositionEventStream();
        var otherStaffId = Guid.NewGuid();
        await using var listener = stream.ListenAsync(EventId, StaffId, includePositions: false, CancellationToken.None).GetAsyncEnumerator();
        await using var live = stream.ListenAsync(EventId, otherStaffId, includePositions: true, CancellationToken.None).GetAsyncEnumerator();
        Assert.True(await listener.MoveNextAsync());
        Assert.True(await live.MoveNextAsync());
        Assert.Null(listener.Current);
        var alert = new PositionAlert(EventId, StaffId, Guid.NewGuid(), "Staff", "race-staff", Now);
        var otherAlert = alert with { UserId = otherStaffId };
        var position = new LiveStaffPosition(StaffId, "Staff", ["race-staff"], [], 21, 105, Now);
        stream.Publish(Guid.NewGuid(), position);
        stream.Publish(EventId, position);
        stream.Publish(alert with { EventId = Guid.NewGuid() });
        stream.Publish(alert);
        stream.Publish(otherAlert);

        Assert.True(await listener.MoveNextAsync());
        Assert.Equal(alert, listener.Current?.Alert);
        Assert.True(await live.MoveNextAsync());
        Assert.Equal(position, live.Current?.Position);
        // The live map viewer does not get StaffId's alert, only its own.
        Assert.True(await live.MoveNextAsync());
        Assert.Equal(otherAlert, live.Current?.Alert);
    }

    [Fact]
    public async Task Report_RaceStaffAtCheckpointsSendNoGps_BroomWagonDoesWithoutZoneAlerts()
    {
        var staff = new Fixture([$"map:{DistanceId}:checkpoint"], role: "race-staff");
        Assert.Null(await staff.Handle(new ReportPositionBody(0.005, 0, 5, Now)));
        await staff.Tracker.DidNotReceiveWithAnyArgs().RecordAsync(default, default, default!, default, default);

        var broom = new Fixture(["duty:broom"], role: "race-staff");
        var result = await broom.Handle(new ReportPositionBody(0.005, 0, 5, Now));
        Assert.Equal(PositionReceipt.NotZoneChecked, result?.ZoneStatus);
        broom.Alerts.Received(1).Publish(EventId, Arg.Is<LiveStaffPosition>(position => position.UserId == StaffId));
        broom.Alerts.DidNotReceive().Publish(Arg.Any<PositionAlert>());
        await broom.Incidents.DidNotReceiveWithAnyArgs().RecordLeftZoneAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task Report_RefusesStaffWhoHaveNotCheckedIn()
    {
        var fixture = new Fixture(["duty:float"]);
        fixture.CheckIns.GetAsync(EventId, StaffId, Arg.Any<CancellationToken>()).Returns((DateTimeOffset?)null);

        var result = await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));

        Assert.Equal(PositionReceipt.NotCheckedIn, result);
        await fixture.Tracker.DidNotReceiveWithAnyArgs().RecordAsync(default, default, default!, default, default);
        fixture.Alerts.DidNotReceiveWithAnyArgs().Publish(default!);
    }

    [Fact]
    public async Task Report_AlertCarriesTheReportingUser()
    {
        var fixture = new Fixture(["duty:float"]);
        await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));
        fixture.Alerts.Received(1).Publish(Arg.Is<PositionAlert>(alert => alert.UserId == StaffId && alert.EventId == EventId));
    }

    [Fact]
    public void Codes_RotateEveryMinuteWithShortGrace()
    {
        var codes = new StaffCheckInCodes(new byte[32]);
        var issued = codes.Issue(EventId, Now.AddSeconds(30));

        Assert.Equal(Now, issued.IssuedAtUtc);
        Assert.Equal(Now.AddSeconds(60), issued.ExpiresAtUtc);
        Assert.True(codes.IsValid(EventId, issued.Payload, Now.AddSeconds(59)));
        Assert.True(codes.IsValid(EventId, $"  {issued.Payload}\n", Now));
        Assert.True(codes.IsValid(EventId, issued.Payload, Now.AddSeconds(60 + StaffCheckInCodes.GraceSeconds - 1)));
        Assert.False(codes.IsValid(EventId, issued.Payload, Now.AddSeconds(60 + StaffCheckInCodes.GraceSeconds)));
        Assert.False(codes.IsValid(EventId, issued.Payload, Now.AddSeconds(-1)));
        Assert.False(codes.IsValid(Guid.NewGuid(), issued.Payload, Now));
        Assert.False(new StaffCheckInCodes(new byte[] { 1 }).IsValid(EventId, issued.Payload, Now));
        var tampered = issued.Payload[..^1] + (issued.Payload[^1] == '0' ? '1' : '0');
        Assert.False(codes.IsValid(EventId, tampered, Now));
        Assert.False(codes.IsValid(EventId, null, Now));
        Assert.NotEqual(issued.Payload, codes.Issue(EventId, Now.AddSeconds(60)).Payload);
    }

    [Fact]
    public async Task CheckIn_AcceptsCurrentCodeAndRejectsWrongOne()
    {
        var fixture = new Fixture(["duty:float"]);
        var codes = new StaffCheckInCodes(new byte[32]);
        var handler = new StaffCheckInCommandHandler(fixture.Access, codes, fixture.CheckIns, new FixedClock());
        var current = codes.Issue(EventId, Now).Payload;

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new StaffCheckInCommand(EventId, StaffId, "raceday-staff-checkin:wrong"), CancellationToken.None));
        Assert.Equal(StaffCheckInRules.WrongCode, error.Message);
        await fixture.CheckIns.DidNotReceiveWithAnyArgs().SetAsync(default, default, default, default);

        Assert.Null(await handler.Handle(new StaffCheckInCommand(EventId, Guid.NewGuid(), current), CancellationToken.None));
        var receipt = await handler.Handle(new StaffCheckInCommand(EventId, StaffId, current), CancellationToken.None);
        Assert.Equal(Now, receipt?.CheckedInAtUtc);
        await fixture.CheckIns.Received(1).SetAsync(EventId, StaffId, Now, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(3 * 24 * 60 + 1, false)]
    [InlineData(3 * 24 * 60, true)]
    [InlineData(null, false)]
    public async Task CheckIn_OpensThreeDaysBeforeStart(int? minutesUntilStart, bool open)
    {
        var fixture = new Fixture(["duty:float"], minutesUntilStart);
        var codes = new StaffCheckInCodes(new byte[32]);
        var handler = new StaffCheckInCommandHandler(fixture.Access, codes, fixture.CheckIns, new FixedClock());
        var command = new StaffCheckInCommand(EventId, StaffId, codes.Issue(EventId, Now).Payload);

        if (open) Assert.NotNull(await handler.Handle(command, CancellationToken.None));
        else await Assert.ThrowsAsync<DomainException>(() => handler.Handle(command, CancellationToken.None));
    }

    [Fact]
    public async Task IssueCode_OnlyForTheOrganizer()
    {
        var fixture = new Fixture(["duty:float"]);
        var handler = new IssueStaffCheckInCodeQueryHandler(fixture.Access, new StaffCheckInCodes(new byte[32]), new FixedClock());

        Assert.Null(await handler.Handle(new IssueStaffCheckInCodeQuery(EventId, StaffId), CancellationToken.None));
        var code = await handler.Handle(new IssueStaffCheckInCodeQuery(EventId, OrganizerId), CancellationToken.None);
        Assert.NotNull(code);
        Assert.StartsWith("raceday-staff-checkin:", code.Payload);
    }

    [Fact]
    public async Task Tracker_ReportsReturnAfterOutsideOrUnknownState()
    {
        using var tracker = new CachedPositionTracker(new MemoryCache());
        async Task<bool> Send(int offset, bool? outside) => (await tracker.RecordAsync(EventId, StaffId,
            new PositionSample(new GeoPoint(0, 0), 1, Now.AddSeconds(offset)), outside, CancellationToken.None)).BecameInside;

        Assert.True(await Send(0, false));
        Assert.False(await Send(5, false));
        Assert.False(await Send(10, true));
        Assert.False(await Send(15, null));
        Assert.True(await Send(20, false));
        Assert.False(await Send(25, false));
    }

    [Fact]
    public async Task Report_LogsTheExitWithTheZoneAndClosesItOnReturn()
    {
        var fixture = new Fixture(["duty:float"]);
        fixture.Tracker.RecordAsync(EventId, StaffId, Arg.Any<PositionSample>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>())
            .Returns(call => new PositionRecordResult(true, call.Arg<bool?>() == true, call.Arg<bool?>() == false));

        await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));
        await fixture.Incidents.Received(1).RecordLeftZoneAsync(
            Arg.Is<StaffIncidentStaff>(staff => staff.EventId == EventId && staff.UserId == StaffId
                && staff.Name == "Staff" && staff.Role == "photographer"),
            new StaffIncidentPoint(0.005, 0, 3), Now, Arg.Any<CancellationToken>());
        await fixture.Incidents.DidNotReceiveWithAnyArgs().RecordReturnedAsync(default, default, default, default);

        await fixture.Handle(new ReportPositionBody(0.0005, 0.005, 3, Now));
        await fixture.Incidents.Received(1).RecordReturnedAsync(EventId, StaffId, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Report_StillAnswersWhenTheIncidentLogFails()
    {
        var fixture = new Fixture(["duty:float"]);
        fixture.Incidents.RecordLeftZoneAsync(default!, default!, default, default)
            .ThrowsAsyncForAnyArgs(new InvalidOperationException("database down"));

        var result = await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));

        Assert.Equal("outside", result?.ZoneStatus);
        fixture.Alerts.Received(1).Publish(Arg.Any<PositionAlert>());
    }

    [Fact]
    public async Task Report_LogsNoExitBeforeAlertsOpen()
    {
        var fixture = new Fixture(["duty:float"], minutesUntilStart: 61);
        await fixture.Handle(new ReportPositionBody(0.005, 0, 3, Now));
        await fixture.Incidents.DidNotReceiveWithAnyArgs().RecordLeftZoneAsync(default!, default!, default, default);
    }

    [Fact]
    public async Task SubmitReport_UploadsThePhotoAndSnapshotsTheStaff()
    {
        var fixture = new Fixture(["duty:float"]);
        fixture.Staff.ListActiveAsync(EventId, StaffId, Arg.Any<CancellationToken>()).Returns(new[]
        {
            new PositioningStaffAssignment(Guid.NewGuid(), StaffId, "Lan", "photographer",
                [new PositioningStaffStation("duty:float", "Theo đoàn"), new PositioningStaffStation("map:x:cp", null)]),
            new PositioningStaffAssignment(Guid.NewGuid(), StaffId, "Lan", "race-staff",
                [new PositioningStaffStation("map:x:cp2", "Trạm km 5")])
        });
        using var photo = new MemoryStream([1, 2, 3]);

        await fixture.SubmitReport(new SubmitStaffReportCommand(EventId, StaffId, "Logistics", "  Hư xe máy  ", 10.5, 106.7, 8,
            new StaffReportPhoto(photo, "car.jpg", "image/jpeg", 3)));

        await fixture.Storage.Received(1).UploadAsync(photo, "car.jpg", "image/jpeg",
            SubmitStaffReportCommandHandler.PhotoFolder, Arg.Any<CancellationToken>());
        await fixture.Incidents.Received(1).RecordReportAsync(Arg.Is<StaffReportInput>(report =>
            report.Staff.Name == "Lan"
            && report.Staff.Role == "photographer, race-staff"
            && report.Staff.ZoneName == "Theo đoàn, Trạm km 5"
            && report.IncidentType == "Logistics"
            && report.Description == "Hư xe máy"
            && report.PhotoUrl == "https://files/car.jpg"
            && report.Location == new StaffIncidentPoint(10.5, 106.7, 8)
            && report.ReportedAtUtc == Now), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("Weather", "", 0L, "image/jpeg")]
    [InlineData("Flood", "Ngập", 0L, "image/jpeg")]
    [InlineData("Other", "Mất liên lạc", SubmitStaffReportCommandHandler.MaxPhotoBytes + 1, "image/jpeg")]
    [InlineData("Other", "Mất liên lạc", 10L, "application/pdf")]
    public async Task SubmitReport_RefusesInvalidInputBeforeUploading(string type, string description, long photoBytes, string contentType)
    {
        var fixture = new Fixture(["duty:float"]);
        var photo = photoBytes == 0 ? null : new StaffReportPhoto(Stream.Null, "x", contentType, photoBytes);

        await Assert.ThrowsAsync<DomainException>(() =>
            fixture.SubmitReport(new SubmitStaffReportCommand(EventId, StaffId, type, description, null, null, null, photo)));
        await fixture.Storage.DidNotReceiveWithAnyArgs().UploadAsync(default!, default!, default!, default!, default);
        await fixture.Incidents.DidNotReceiveWithAnyArgs().RecordReportAsync(default!, default);
    }

    [Fact]
    public async Task SubmitReport_RefusesHalfALocationAndPeopleWithoutAssignment()
    {
        var fixture = new Fixture(["duty:float"]);
        await Assert.ThrowsAsync<DomainException>(() => fixture.SubmitReport(
            new SubmitStaffReportCommand(EventId, StaffId, "Other", "Mất liên lạc", 10, null, null, null)));
        Assert.Null(await fixture.SubmitReport(
            new SubmitStaffReportCommand(EventId, OrganizerId, "Other", "Mất liên lạc", null, null, null, null)));
        await fixture.Incidents.DidNotReceiveWithAnyArgs().RecordReportAsync(default!, default);
    }

    [Theory]
    [InlineData(61, false)]
    [InlineData(60, true)]
    [InlineData(null, false)]
    public async Task SubmitReport_RequiresCheckInEvenWhenTheWindowIsOpen(int? minutesUntilStart, bool open)
    {
        var fixture = new Fixture(["duty:float"], minutesUntilStart);
        fixture.CheckIns.GetAsync(EventId, StaffId, Arg.Any<CancellationToken>()).Returns((DateTimeOffset?)null);
        var command = new SubmitStaffReportCommand(EventId, StaffId, "Medical", "Nhân sự bị ngất", null, null, null, null);

        var error = await Assert.ThrowsAsync<DomainException>(() => fixture.SubmitReport(command));
        Assert.Equal("STAFF_CHECK_IN_REQUIRED", error.Code);
        await fixture.Storage.DidNotReceiveWithAnyArgs().UploadAsync(default!, default!, default!, default!, default);
    }

    [Fact]
    public async Task ListIncidents_OnlyForTheOrganizerOrAdmin()
    {
        var fixture = new Fixture(["duty:float"]);
        var page = new StaffActivityPage([], 0, 1, 20, 0, 0, 0, DateTimeOffset.UtcNow);
        fixture.IncidentQuery.ListActivityAsync(Arg.Any<StaffActivityFilter>(), Arg.Any<CancellationToken>()).Returns(page);
        var handler = new ListStaffIncidentsQueryHandler(fixture.Access, fixture.IncidentQuery);

        Assert.Null(await handler.Handle(new ListStaffIncidentsQuery(EventId, StaffId, false, null, null, 1, 20), CancellationToken.None));
        Assert.Same(page, await handler.Handle(
            new ListStaffIncidentsQuery(EventId, OrganizerId, false, " Zone ", "Lan", 2, 10), CancellationToken.None));
        Assert.Same(page, await handler.Handle(new ListStaffIncidentsQuery(EventId, StaffId, true, null, null, 1, 20), CancellationToken.None));
        await fixture.IncidentQuery.Received(1).ListActivityAsync(new StaffActivityFilter(EventId, "Zone", "Lan", 2, 10), Arg.Any<CancellationToken>());
    }

    private sealed class Fixture
    {
        public IPositionEventPublisher Alerts { get; } = Substitute.For<IPositionEventPublisher>();
        public IStaffIncidentSink Incidents { get; } = Substitute.For<IStaffIncidentSink>();
        public IBroomWagonArrivalSink Brooms { get; } = Substitute.For<IBroomWagonArrivalSink>();
        public IStaffIncidentQuery IncidentQuery { get; } = Substitute.For<IStaffIncidentQuery>();
        public IFileStorage Storage { get; } = Substitute.For<IFileStorage>();
        public IPositionTracker Tracker { get; } = Substitute.For<IPositionTracker>();
        public IEventPositioningAccessQuery Staff { get; } = Substitute.For<IEventPositioningAccessQuery>();
        public IStaffCheckInStore CheckIns { get; } = Substitute.For<IStaffCheckInStore>();
        public PositioningAccess Access { get; }
        private readonly ReportPositionCommandHandler _handler;

        public Fixture(string[] stations, int? minutesUntilStart = 60, string role = "photographer")
        {
            Staff.ListActiveAsync(EventId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(
                call => call.ArgAt<Guid?>(1) == StaffId
                    ? new[] { new PositioningStaffAssignment(Guid.NewGuid(), StaffId, "Staff", role,
                        stations.Select(id => new PositioningStaffStation(id, null)).ToArray()) }
                    : Array.Empty<PositioningStaffAssignment>());
            var organizers = Substitute.For<IEventOrganizerAccessQuery>();
            organizers.GetAsync(EventId, Arg.Any<CancellationToken>()).Returns(
                new EventOrganizerAccessInfo(EventId, OrganizerId, "Approved", "Race",
                    minutesUntilStart is { } minutes ? Now.AddMinutes(minutes) : null));
            Access = new PositioningAccess(organizers, Staff);
            var courses = Substitute.For<IEventCoursesReadQuery>();
            courses.ListAsync(EventId, Arg.Any<CancellationToken>()).Returns(new[]
            {
                new RaceCourseSnapshot(EventId, DistanceId, "Course", 5,
                    [new RaceCoursePoint(0, 0), new RaceCoursePoint(0, 0.01), new RaceCoursePoint(0.01, 0.01)],
                    [new RaceCourseCheckpoint("checkpoint", "Checkpoint", 1, 0, 0, "cp"),
                     new RaceCourseCheckpoint("start", "Start", 0, 0.01, 0.01, "start")])
            });
            Tracker.RecordAsync(EventId, StaffId, Arg.Any<PositionSample>(), Arg.Any<bool?>(), Arg.Any<CancellationToken>())
                .Returns(call => new PositionRecordResult(true, call.Arg<bool?>() == true));
            CheckIns.GetAsync(EventId, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(Now);
            _handler = new ReportPositionCommandHandler(Access, courses, Tracker, Alerts, CheckIns, Incidents, Brooms,
                NullLogger<ReportPositionCommandHandler>.Instance, new FixedClock());
            Storage.UploadAsync(default!, default!, default!, default!, default).ReturnsForAnyArgs(call =>
                new StoredFile(call.ArgAt<string>(1), $"https://files/{call.ArgAt<string>(1)}", call.ArgAt<string>(2), 3));
            Incidents.RecordReportAsync(default!, default).ReturnsForAnyArgs(new StaffIncidentItem(Guid.NewGuid(),
                StaffIncidentKinds.Report, StaffId, "Staff", "photographer", null, "Other", "x", null, null, null, null, Now, null));
        }

        public Task<StaffIncidentItem?> SubmitReport(SubmitStaffReportCommand command)
            => new SubmitStaffReportCommandHandler(Access, Incidents, Storage, new FixedClock(),
                new StaffDutyQuery(Access, CheckIns, new FixedClock())).Handle(command, CancellationToken.None);

        public Task<PositionReceipt?> Handle(ReportPositionBody body, Guid? userId = null)
            => _handler.Handle(new ReportPositionCommand(EventId, userId ?? StaffId, body), CancellationToken.None);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryCache : ICacheService
    {
        private readonly Dictionary<string, object?> _values = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_values.TryGetValue(key, out var value) ? (T?)value : default);

        public Task SetAsync<T>(string key, T value, TimeSpan? expiry = null, CancellationToken cancellationToken = default)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _values.Remove(key);
            return Task.CompletedTask;
        }
    }
}
