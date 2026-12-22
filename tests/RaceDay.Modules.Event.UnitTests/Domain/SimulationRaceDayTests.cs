using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Mô phỏng "Xuất phát = bây giờ" / "Mở check-in": đồng bộ race_events.StartTime và đóng đăng ký.</summary>
public class SimulationRaceDayTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);

    private static (RaceEvent Race, EventDistance Distance) OpenRace(DateTime? closesAt)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "Simulation Race Day",
            "Ho Hoan Kiem, Ha Noi",
            new DateOnly(2027, 6, 1),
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
        if (closesAt is { } close)
        {
            race.SetRegistrationWindow(Now.AddDays(-2), close);
        }

        race.SubmitForApproval();
        race.Approve();
        if (closesAt is null)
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
        var (race, distance) = OpenRace(Now.AddDays(10));

        race.RescheduleDistanceStart(distance.Id, new DateOnly(2027, 1, 5), new TimeOnly(10, 15));

        Assert.Equal(new DateOnly(2027, 1, 5), race.EventDate);
        Assert.Equal(new TimeOnly(10, 15), race.StartTime);
    }

    [Fact]
    public void CloseForRaceDay_Closes_Open_Registration_And_Pulls_ClosesAt_To_Now()
    {
        var (race, _) = OpenRace(Now.AddDays(10));

        Assert.True(race.CloseRegistrationForRaceDay(Now));

        Assert.Equal(RaceEventStatus.Closed, race.Status);
        Assert.Equal(Now, race.RegistrationClosesAtUtc);
        Assert.Throws<DomainException>(() => race.EnsureAcceptsRegistration());
        Assert.False(race.TryAutoOpenRegistration(Now.AddMinutes(1)));
    }

    [Fact]
    public void CloseForRaceDay_Keeps_An_Earlier_ClosesAt()
    {
        var (race, _) = OpenRace(null);
        Assert.True(race.CloseRegistrationForRaceDay(Now));
        Assert.Equal(Now, race.RegistrationClosesAtUtc);

        var (other, _) = OpenRace(Now.AddDays(10));
        other.CloseRegistrationForRaceDay(Now);
        Assert.False(other.CloseRegistrationForRaceDay(Now.AddHours(1)));
        Assert.Equal(Now, other.RegistrationClosesAtUtc);
    }

    [Fact]
    public void CloseForRaceDay_Ignores_Events_That_Are_Not_Open()
    {
        var (race, _) = OpenRace(Now.AddDays(10));
        race.SuspendByManager("Vi phạm quy định nền tảng");

        Assert.False(race.CloseRegistrationForRaceDay(Now));
        Assert.Equal(RaceEventStatus.Suspended, race.Status);
    }
}
