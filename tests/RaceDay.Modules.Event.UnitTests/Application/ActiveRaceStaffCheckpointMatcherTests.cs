using System.Reflection;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class ActiveRaceStaffCheckpointMatcherTests
{
    private static readonly Guid UserId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid OtherEventId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid DistanceId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid OtherDistanceId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");
    private static readonly Guid StartCheckpointId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Cp1CheckpointId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid Cp2CheckpointId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid FinishCheckpointId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid OtherEventCheckpointId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid OtherDistanceCheckpointId = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public void Start_cp_and_finish_resolve_to_the_event_checkpoint_guid()
    {
        var start = MatchOne(EventId, DistanceId, "start-point", "start", StartCheckpointId);
        var cp1 = MatchOne(EventId, DistanceId, "cp1", "cp", Cp1CheckpointId);
        var cp2 = MatchOne(EventId, DistanceId, "cp2", "cp", Cp2CheckpointId);
        var finish = MatchOne(EventId, DistanceId, "finish-point", "finish", FinishCheckpointId);

        Assert.Equal(StartCheckpointId, start.CheckpointId);
        Assert.Equal(Cp1CheckpointId, cp1.CheckpointId);
        Assert.Equal(Cp2CheckpointId, cp2.CheckpointId);
        Assert.Equal(FinishCheckpointId, finish.CheckpointId);
        Assert.Equal("cp1", cp1.ExternalId);
    }

    [Fact]
    public void Cp_is_accepted_from_the_course_type_not_an_event_checkpoint_enum()
    {
        var grant = MatchOne(EventId, DistanceId, "cp1", "cp", Cp1CheckpointId);

        Assert.Equal(Cp1CheckpointId, grant.CheckpointId);
        Assert.Equal($"map:{DistanceId}:cp1", grant.StationId);
    }

    [Fact]
    public void Real_aid_point_is_omitted()
    {
        var grants = Match(Candidate(EventId, $"map:{DistanceId}:aid-1"), Course(EventId, DistanceId, ("aid-1", "aid")), Row(EventId, DistanceId, "aid-1", Guid.NewGuid()));

        Assert.Empty(grants);
    }

    [Fact]
    public void Photographer_with_a_map_station_is_omitted()
    {
        var grants = Match(Candidate(EventId, $"map:{DistanceId}:cp1", EventStaffRole.Photographer), Course(EventId, DistanceId, ("cp1", "cp")), Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        Assert.Empty(grants);
    }

    [Theory]
    [InlineData("duty:broom")]
    [InlineData("duty:float")]
    [InlineData("duty:ops")]
    [InlineData("not-a-station")]
    [InlineData("map:not-a-guid:cp1")]
    public void Duty_and_malformed_stations_are_omitted(string stationId)
    {
        var grants = Match(Candidate(EventId, stationId), Course(EventId, DistanceId, ("cp1", "cp")), Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        Assert.Empty(grants);
    }

    [Theory]
    [InlineData(EventStaffStatus.Invited)]
    [InlineData(EventStaffStatus.Revoked)]
    public void Invited_and_revoked_memberships_are_omitted(EventStaffStatus status)
    {
        var grants = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1", status: status),
            Course(EventId, DistanceId, ("cp1", "cp")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        Assert.Empty(grants);
    }

    [Fact]
    public void Missing_station_is_omitted()
    {
        var member = EventStaffMember.AddDirect(EventId, EventStaffRole.RaceStaff, "Staff", null, null, null, null);
        member.LinkUser(UserId);
        var grants = Match(FromMember(member), Course(EventId, DistanceId, ("cp1", "cp")), Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        Assert.Empty(grants);
    }

    [Fact]
    public void Legacy_station_column_is_used_when_the_json_list_is_empty()
    {
        var member = EventStaffMember.AddDirect(
            EventId, EventStaffRole.RaceStaff, "Staff", null, null, $"map:{DistanceId}:start-point", "Start");
        member.LinkUser(UserId);
        SetStationsJson(member, "[]");

        var grants = Match(
            FromMember(member),
            Course(EventId, DistanceId, ("start-point", "start")),
            Row(EventId, DistanceId, "start-point", StartCheckpointId));

        var grant = Assert.Single(grants);
        Assert.Equal(StartCheckpointId, grant.CheckpointId);
        Assert.Equal(member.Id, grant.MemberId);
    }

    [Fact]
    public void Same_external_id_on_another_event_or_distance_does_not_change_the_checkpoint()
    {
        var grants = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1"),
            Course(EventId, DistanceId, ("cp1", "cp")),
            Course(OtherEventId, DistanceId, ("cp1", "cp")),
            Course(EventId, OtherDistanceId, ("cp1", "cp")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId),
            Row(OtherEventId, DistanceId, "cp1", OtherEventCheckpointId),
            Row(EventId, OtherDistanceId, "cp1", OtherDistanceCheckpointId));

        var grant = Assert.Single(grants);
        Assert.Equal(Cp1CheckpointId, grant.CheckpointId);
        Assert.Equal(EventId, grant.EventId);
        Assert.Equal(DistanceId, grant.DistanceId);
    }

    [Fact]
    public void One_person_can_hold_checkpoints_on_two_events()
    {
        var grants = Match(
            Candidate(EventId, $"map:{DistanceId}:start-point"),
            Candidate(OtherEventId, $"map:{DistanceId}:finish-point"),
            Course(EventId, DistanceId, ("start-point", "start")),
            Course(OtherEventId, DistanceId, ("finish-point", "finish")),
            Row(EventId, DistanceId, "start-point", StartCheckpointId),
            Row(OtherEventId, DistanceId, "finish-point", FinishCheckpointId));

        Assert.Equal(2, grants.Count);
        Assert.Equal(StartCheckpointId, grants.Single(grant => grant.EventId == EventId).CheckpointId);
        Assert.Equal(FinishCheckpointId, grants.Single(grant => grant.EventId == OtherEventId).CheckpointId);
    }

    [Fact]
    public void Point_missing_from_the_course_is_omitted()
    {
        var grants = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1"),
            Course(EventId, DistanceId, ("finish-point", "finish")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        Assert.Empty(grants);
    }

    [Fact]
    public void Duplicate_or_missing_checkpoint_rows_omit_the_event()
    {
        var duplicate = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1"),
            Course(EventId, DistanceId, ("cp1", "cp")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId),
            Row(EventId, DistanceId, "cp1", Cp2CheckpointId));
        var missing = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1"),
            Course(EventId, DistanceId, ("cp1", "cp")));

        Assert.Empty(duplicate);
        Assert.Empty(missing);
    }

    [Fact]
    public void Contradictory_active_memberships_on_one_event_are_omitted()
    {
        var first = Candidate(EventId, $"map:{DistanceId}:cp1");
        var second = Candidate(EventId, $"map:{DistanceId}:cp2");
        var grants = Match(
            first,
            second,
            Course(EventId, DistanceId, ("cp1", "cp"), ("cp2", "cp")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId),
            Row(EventId, DistanceId, "cp2", Cp2CheckpointId));

        Assert.Empty(grants);
    }

    [Fact]
    public void Agreeing_memberships_return_one_grant_for_the_same_checkpoint()
    {
        var low = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var high = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var grants = Match(
            Candidate(EventId, $"map:{DistanceId}:cp1", memberId: high),
            Candidate(EventId, $"map:{DistanceId}:cp1", memberId: low),
            Course(EventId, DistanceId, ("cp1", "cp")),
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId));

        var grant = Assert.Single(grants);
        Assert.Equal(low, grant.MemberId);
        Assert.Equal(Cp1CheckpointId, grant.CheckpointId);
    }

    [Fact]
    public void Moving_and_revoking_the_station_changes_the_result()
    {
        var courses = Courses(Course(EventId, DistanceId, ("cp1", "cp"), ("cp2", "cp")));
        var rows = new List<StaffCheckpointRow>
        {
            Row(EventId, DistanceId, "cp1", Cp1CheckpointId),
            Row(EventId, DistanceId, "cp2", Cp2CheckpointId)
        };
        var moved = ActiveRaceStaffCheckpointMatcher.Match(
            UserId,
            [Candidate(EventId, $"map:{DistanceId}:cp2")],
            courses,
            rows);
        var revoked = ActiveRaceStaffCheckpointMatcher.Match(
            UserId,
            [Candidate(EventId, $"map:{DistanceId}:cp1", status: EventStaffStatus.Revoked)],
            courses,
            rows);

        Assert.Equal(Cp2CheckpointId, Assert.Single(moved).CheckpointId);
        Assert.Empty(revoked);
    }

    [Fact]
    public void Another_users_membership_is_ignored()
    {
        var grants = ActiveRaceStaffCheckpointMatcher.Match(
            Guid.NewGuid(),
            [Candidate(EventId, $"map:{DistanceId}:cp1")],
            Courses(Course(EventId, DistanceId, ("cp1", "cp"))),
            [Row(EventId, DistanceId, "cp1", Cp1CheckpointId)]);

        Assert.Empty(grants);
    }

    private static ActiveRaceStaffCheckpoint MatchOne(
        Guid eventId,
        Guid distanceId,
        string courseCheckpointId,
        string courseType,
        Guid checkpointId)
    {
        var grants = Match(
            Candidate(eventId, $"map:{distanceId}:{courseCheckpointId}"),
            Course(eventId, distanceId, (courseCheckpointId, courseType)),
            Row(eventId, distanceId, courseCheckpointId, checkpointId));
        return Assert.Single(grants);
    }

    private static IReadOnlyList<ActiveRaceStaffCheckpoint> Match(
        StaffCheckpointCandidate member,
        RaceCourseSnapshot course,
        params StaffCheckpointRow[] rows)
        => ActiveRaceStaffCheckpointMatcher.Match(UserId, [member], Courses(course), rows);

    private static IReadOnlyList<ActiveRaceStaffCheckpoint> Match(
        StaffCheckpointCandidate first,
        StaffCheckpointCandidate second,
        RaceCourseSnapshot course,
        params StaffCheckpointRow[] rows)
        => ActiveRaceStaffCheckpointMatcher.Match(UserId, [first, second], Courses(course), rows);

    private static IReadOnlyList<ActiveRaceStaffCheckpoint> Match(
        StaffCheckpointCandidate first,
        StaffCheckpointCandidate second,
        RaceCourseSnapshot firstCourse,
        RaceCourseSnapshot secondCourse,
        params StaffCheckpointRow[] rows)
        => ActiveRaceStaffCheckpointMatcher.Match(UserId, [first, second], Courses(firstCourse, secondCourse), rows);

    private static IReadOnlyList<ActiveRaceStaffCheckpoint> Match(
        StaffCheckpointCandidate member,
        RaceCourseSnapshot first,
        RaceCourseSnapshot second,
        RaceCourseSnapshot third,
        params StaffCheckpointRow[] rows)
        => ActiveRaceStaffCheckpointMatcher.Match(UserId, [member], Courses(first, second, third), rows);

    private static Dictionary<StaffCourseKey, RaceCourseSnapshot> Courses(params RaceCourseSnapshot[] courses)
        => courses.ToDictionary(course => new StaffCourseKey(course.EventId, course.DistanceId));

    private static StaffCheckpointCandidate Candidate(
        Guid eventId,
        string stationId,
        EventStaffRole role = EventStaffRole.RaceStaff,
        EventStaffStatus status = EventStaffStatus.Active,
        Guid? memberId = null)
        => new(memberId ?? Guid.NewGuid(), eventId, UserId, role, status, [new StaffStationAssignment(stationId, null)]);

    private static StaffCheckpointCandidate FromMember(EventStaffMember member)
        => new(member.Id, member.EventId, member.UserId, member.Role, member.Status, member.GetStations());

    private static RaceCourseSnapshot Course(Guid eventId, Guid distanceId, params (string Id, string Type)[] points)
        => new(
            eventId,
            distanceId,
            "10K",
            10,
            [],
            points.Select(point => new RaceCourseCheckpoint(point.Id, point.Id, 1, 21, 105, point.Type)).ToArray());

    private static StaffCheckpointRow Row(Guid eventId, Guid distanceId, string externalId, Guid checkpointId)
        => new(checkpointId, eventId, distanceId, externalId);

    private static void SetStationsJson(EventStaffMember member, string json)
    {
        var property = typeof(EventStaffMember).GetProperty(
            "StationsJson",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        property!.SetValue(member, json);
    }
}
