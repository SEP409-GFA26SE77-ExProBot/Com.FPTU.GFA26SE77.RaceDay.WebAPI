using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Mô phỏng "Xuất phát = bây giờ" / "Mở check-in": đồng bộ race_events.StartTime và đóng đăng ký.</summary>
public class SimulationRaceDayTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    /// <summary>10:00 ngày 05/01/2027 giờ Việt Nam.</summary>
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly RaceDate = new(2027, 1, 5);

    private static (RaceEvent Race, EventDistance Distance) OpenRace(bool withWindow = true)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "Simulation Race Day",
            "Ho Hoan Kiem, Ha Noi",
            new DateOnly(2099, 6, 1), // OpenRegistration so hạn đăng ký với giờ máy thật
            new GeoPoint(21.0285, 105.8542),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"),
            totalRunnersCap: 50,
            tagline: "Race day");

        var distance = EventDistance.Create(
            race.Id,
            "5K",
            5,
            capacity: 50,
            price: 100_000,
            color: "#FC4C02",
            type: "5K",
            routeGeometryJson: "{}",
            checkpoints:
            [
                ("CP-0", "Start", 0, 21.0, 105.8, CheckpointType.Start, "06:00", 1495),
                ("CP-FIN", "Finish", 5, 21.0, 105.8, CheckpointType.Finish, "08:00", 1495)
            ]);
        distance.SetBibConfig(null, 1, 50);
        race.ReplaceDistances([distance]);
        race.ReplaceDocuments(
        [
            EventDocument.Create(race.Id, "official-letter", "Official letter", "letter.pdf", "/files/letter.pdf", required: true),
            EventDocument.Create(race.Id, "security", "Security plan", "security.pdf", "/files/security.pdf", required: true),
            EventDocument.Create(race.Id, "plan", "Kế hoạch", "plan.pdf", "/files/plan.pdf", required: true),
            EventDocument.Create(race.Id, "rules", "Điều lệ", "rules.pdf", "/files/rules.pdf", required: true)
        ]);
        // The window can be edited only while the event is Draft or Rejected.
        if (withWindow)
        {
            race.SetRegistrationOpensAt(Now.AddDays(-2));
        }

        race.SubmitForApproval();
        race.Approve();
        if (!withWindow)
        {
            // No stored window. Manual open leaves ClosesAt empty so race-day close can stamp it.
            race.OpenRegistration();
        }
        else
        {
            Assert.True(race.TryAutoOpenRegistration(Now.AddDays(-1)));
        }

        return (race, distance);
    }

    [Fact]
    public void Reschedule_Sets_Event_StartTime_To_Earliest_Distance_Start()
    {
        var (race, distance) = OpenRace();

        race.RescheduleDistanceStart(distance.Id, new DateOnly(2027, 1, 5), new TimeOnly(10, 15));

        Assert.Equal(new DateOnly(2027, 1, 5), race.EventDate);
        Assert.Equal(new TimeOnly(10, 15), race.StartTime);
    }

    [Theory]
    [InlineData(10, 15, 12, 15, 5)]
    [InlineData(21, 59, 23, 59, 5)]
    [InlineData(22, 0, 0, 0, 6)]
    [InlineData(23, 0, 1, 0, 6)]
    public void Reschedule_Sets_Cutoff_And_Ends_The_Race_On_The_Day_Of_The_Cutoff(
        int hour, int minute, int endHour, int endMinute, int endDay)
    {
        var (race, distance) = OpenRace();

        race.RescheduleDistanceStart(distance.Id, new DateOnly(2027, 1, 5), new TimeOnly(hour, minute));

        Assert.Equal(new TimeOnly(endHour, endMinute), distance.EndAt);
        Assert.Equal(new DateOnly(2027, 1, 5), race.EventDate);
        Assert.Equal(new DateOnly(2027, 1, endDay), race.EndDate);
    }

    [Theory]
    [InlineData(3, 2)]
    [InlineData(5, 2)]
    [InlineData(10, 3)]
    [InlineData(15, 4)]
    [InlineData(21.0975, 4)]
    [InlineData(42.195, 6)]
    [InlineData(70, 6)]
    public void Cutoff_Depends_On_The_Distance(double km, int hours)
        => Assert.Equal(TimeSpan.FromHours(hours), EventDistance.CutoffAfterStart(km));

    [Fact]
    public void Starting_A_Short_Distance_Keeps_The_Later_End_Date_Of_One_Running_Past_Midnight()
    {
        var (race, five) = OpenRace();
        var ten = AddDistance(race, "10K");
        ten.IncrementRegistered();
        var day = new DateOnly(2027, 1, 5);

        race.RescheduleDistanceStart(ten.Id, day, new TimeOnly(21, 30));
        race.RescheduleDistanceStart(five.Id, day, new TimeOnly(21, 40));
        Assert.Equal(day.AddDays(1), race.EndDate);

        race.FinishDistance(ten.Id, new HashSet<Guid> { ten.Id, five.Id }, Now);
        race.RescheduleDistanceStart(five.Id, day, new TimeOnly(21, 50));
        Assert.Equal(day, race.EndDate);
    }

    [Fact]
    public void Reschedule_Moves_Only_That_Distance_And_Others_Keep_Their_Day_Start_And_Cutoff()
    {
        var (race, distance) = OpenRace();
        var planned = race.EventDate;
        var withRunners = AddDistance(race, "10K", new TimeOnly(5, 0), new TimeOnly(8, 0));
        withRunners.IncrementRegistered();
        var empty = AddDistance(race, "21K", new TimeOnly(18, 0), new TimeOnly(22, 0));

        race.RescheduleDistanceStart(distance.Id, RaceDate, new TimeOnly(10, 15));

        Assert.Equal(RaceDate, race.EventDate);
        Assert.Equal(RaceDate, distance.StartsOn(race.EventDate));
        Assert.All([withRunners, empty], d => Assert.Equal(planned, d.StartsOn(race.EventDate)));
        Assert.Equal((new TimeOnly(5, 0), new TimeOnly(8, 0)), (withRunners.StartAt, withRunners.EndAt));
        Assert.Equal((new TimeOnly(18, 0), new TimeOnly(22, 0)), (empty.StartAt, empty.EndAt));
        // Giờ của giải là giờ của cự ly chạy trước, giải còn mở tới cự ly cuối cùng có VĐV.
        Assert.Equal(new TimeOnly(10, 15), race.StartTime);
        Assert.Equal(planned, race.EndDate);
    }

    [Fact]
    public void Starting_Another_Distance_After_Midnight_Keeps_The_Day_Of_The_Running_One()
    {
        var (race, five) = OpenRace();
        var ten = AddDistance(race, "10K");
        ten.IncrementRegistered();
        race.RescheduleDistanceStart(ten.Id, RaceDate, new TimeOnly(23, 30));
        race.MarkDistanceStarted(ten.Id, Now);

        race.RescheduleDistanceStart(five.Id, RaceDate.AddDays(1), new TimeOnly(0, 10));

        Assert.Equal(RaceDate, race.EventDate);
        Assert.Equal((RaceDate, RaceDate.AddDays(1)), (ten.StartsOn(race.EventDate), ten.EndsOn(race.EventDate)));
        Assert.Equal(new TimeOnly(2, 30), ten.EndAt);
        Assert.Equal((RaceDate.AddDays(1), RaceDate.AddDays(1)), (five.StartsOn(race.EventDate), five.EndsOn(race.EventDate)));
        Assert.Equal(RaceDate.AddDays(1), race.EndDate);
        Assert.Equal(new TimeOnly(23, 30), race.StartTime);
    }

    [Fact]
    public void Trial_Run_Before_Approval_Leaves_Every_Distance_On_The_Event_Day()
    {
        var (race, five) = OpenRace();
        var ten = AddDistance(race, "10K", new TimeOnly(5, 0), new TimeOnly(8, 0));
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(race, RaceEventStatus.Draft);

        race.RescheduleDistanceStart(five.Id, RaceDate, new TimeOnly(10, 15));

        Assert.Equal(RaceDate, race.EventDate);
        Assert.All([five, ten], d => Assert.Equal((null, null), (d.StartDate, d.EndDate)));
    }

    [Fact]
    public void Earliest_Start_Is_The_First_Day_And_Time_Over_The_Distances()
    {
        var (race, five) = OpenRace();
        var ten = AddDistance(race, "10K", new TimeOnly(5, 0), new TimeOnly(8, 0));
        race.RescheduleDistanceStart(five.Id, RaceDate, new TimeOnly(18, 0));

        Assert.Equal(RaceDate.ToDateTime(new TimeOnly(18, 0)), race.EarliestStart);

        race.RescheduleDistanceStart(ten.Id, RaceDate, new TimeOnly(17, 0));
        Assert.Equal(RaceDate.ToDateTime(new TimeOnly(17, 0)), race.EarliestStart);
    }

    [Fact]
    public void CloseForRaceDay_Closes_Open_Registration_And_Pulls_ClosesAt_To_Now()
    {
        var (race, distance) = OpenRace();
        race.RescheduleDistanceStart(distance.Id, RaceDate, new TimeOnly(10, 15));

        Assert.True(race.CloseRegistrationForRaceDay(Now));

        Assert.Equal(RaceEventStatus.Closed, race.Status);
        Assert.Equal(Now, race.RegistrationClosesAtUtc);
        Assert.Throws<DomainException>(() => race.EnsureAcceptsRegistration());
        Assert.False(race.TryAutoOpenRegistration(Now.AddMinutes(1)));
    }

    [Fact]
    public void CloseForRaceDay_Keeps_An_Earlier_ClosesAt()
    {
        var (race, distance) = OpenRace(withWindow: false);
        race.RescheduleDistanceStart(distance.Id, RaceDate, new TimeOnly(10, 15));
        Assert.True(race.CloseRegistrationForRaceDay(Now));
        Assert.Equal(Now, race.RegistrationClosesAtUtc);

        var (other, otherDistance) = OpenRace();
        other.RescheduleDistanceStart(otherDistance.Id, RaceDate, new TimeOnly(10, 15));
        other.CloseRegistrationForRaceDay(Now);
        Assert.False(other.CloseRegistrationForRaceDay(Now.AddHours(1)));
        Assert.Equal(Now, other.RegistrationClosesAtUtc);
    }

    [Fact]
    public void CloseForRaceDay_Ignores_Events_That_Are_Not_Open()
    {
        var (race, _) = OpenRace();
        race.SuspendByManager("Vi phạm quy định nền tảng");

        Assert.False(race.CloseRegistrationForRaceDay(Now));
        Assert.Equal(RaceEventStatus.Suspended, race.Status);
    }

    [Fact]
    public void CloseForRaceDay_Before_Race_Day_Keeps_The_Deadline_So_Registration_Can_Reopen()
    {
        var (race, _) = OpenRace();
        var deadline = race.RegistrationClosesAtUtc;

        Assert.True(race.CloseRegistrationForRaceDay(Now));

        Assert.Equal(RaceEventStatus.Closed, race.Status);
        Assert.Equal(deadline, race.RegistrationClosesAtUtc);
        Assert.False(race.TryStartRace(Now));
        race.OpenRegistration();
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
    }

    [Fact]
    public void Closed_Race_Starts_At_The_Earliest_Start_Time()
    {
        var (race, distance) = OpenRace();
        race.RescheduleDistanceStart(distance.Id, RaceDate, new TimeOnly(10, 15));
        Assert.False(race.TryStartRace(Now.AddMinutes(20))); // còn mở đăng ký

        race.CloseRegistrationForRaceDay(Now);
        Assert.False(race.TryStartRace(Now.AddMinutes(14)));
        Assert.True(race.TryStartRace(Now.AddMinutes(15)));
        Assert.Equal(RaceEventStatus.InProgress, race.Status);
        Assert.False(race.TryStartRace(Now.AddMinutes(16)));
        Assert.Throws<DomainException>(race.OpenRegistration);
    }

    [Fact]
    public void Old_Closed_Race_Is_Not_Started()
    {
        var (race, distance) = OpenRace();
        race.RescheduleDistanceStart(distance.Id, RaceDate, new TimeOnly(10, 15));
        race.CloseRegistrationForRaceDay(Now);

        Assert.False(race.TryStartRace(Now.AddDays(1)));
        Assert.Equal(RaceEventStatus.Closed, race.Status);
    }

    [Fact]
    public void Race_Completes_When_Every_Distance_With_Runners_Is_Finished()
    {
        var (race, first) = OpenRace();
        var second = AddDistance(race, "10K");
        var empty = AddDistance(race, "21K");
        race.RescheduleDistanceStart(first.Id, RaceDate, new TimeOnly(9, 0));
        race.CloseRegistrationForRaceDay(Now);
        Assert.True(race.TryStartRace(Now));
        var withRunners = new HashSet<Guid> { first.Id, second.Id };

        Assert.False(race.FinishDistance(first.Id, withRunners, Now));
        Assert.Equal(Now, first.FinishedAtUtc);
        Assert.Equal(RaceEventStatus.InProgress, race.Status);

        Assert.False(race.FinishDistance(first.Id, withRunners, Now.AddHours(1)));
        Assert.Equal(Now, first.FinishedAtUtc);

        Assert.True(race.FinishDistance(second.Id, withRunners, Now.AddHours(2)));
        Assert.Equal(RaceEventStatus.Completed, race.Status);
        Assert.Null(empty.FinishedAtUtc);
    }

    [Fact]
    public void Finishing_A_Distance_Does_Not_Lift_A_Suspension()
    {
        var (race, distance) = OpenRace();
        race.SuspendByManager("Vi phạm quy định nền tảng");

        Assert.False(race.FinishDistance(distance.Id, new HashSet<Guid> { distance.Id }, Now));
        Assert.Equal(RaceEventStatus.Suspended, race.Status);
        Assert.Equal(Now, distance.FinishedAtUtc);
    }

    /// <summary>Thêm cự ly vào giải đã duyệt: ReplaceDistances chỉ cho sửa bản nháp nên thêm thẳng vào danh sách.</summary>
    private static EventDistance AddDistance(RaceEvent race, string name, TimeOnly? startAt = null, TimeOnly? endAt = null)
    {
        var distance = EventDistance.Create(race.Id, name, 10, 50, 100_000, startAt: startAt, endAt: endAt);
        var list = (List<EventDistance>)typeof(RaceEvent)
            .GetField("_distances", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .GetValue(race)!;
        list.Add(distance);
        return distance;
    }
}
