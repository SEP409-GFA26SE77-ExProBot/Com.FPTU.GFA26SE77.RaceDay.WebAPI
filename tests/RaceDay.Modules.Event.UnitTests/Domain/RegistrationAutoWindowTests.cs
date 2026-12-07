using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Mở/đóng đăng ký tự động theo RegistrationOpensAtUtc / RegistrationClosesAtUtc (job RegistrationWindowHostedService).</summary>
public class RegistrationAutoWindowTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);

    private static RaceEvent Draft()
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "Auto Window Test",
            "Ho Hoan Kiem, Ha Noi",
            new DateOnly(2027, 6, 1),
            new GeoPoint(21.0285, 105.8542),
            OrganizerInfo.Create("VTS", "org@raceday.vn", "0901234567"),
            totalRunnersCap: 50,
            tagline: "Auto window");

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
        return race;
    }

    private static RaceEvent Approved(DateTime? opensAt, DateTime? closesAt)
    {
        var race = Draft();
        race.SubmitForApproval();
        race.Approve();
        race.SetRegistrationWindow(opensAt, closesAt);
        return race;
    }

    [Fact]
    public void AutoOpen_Opens_When_Approved_And_Window_Started()
    {
        var race = Approved(Now.AddHours(-1), Now.AddDays(2));

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
        race.EnsureAcceptsRegistration();
    }

    [Fact]
    public void AutoOpen_Opens_Exactly_At_OpensAt()
    {
        var race = Approved(Now, Now.AddDays(2));

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_Before_OpensAt()
    {
        var race = Approved(Now.AddMinutes(1), Now.AddDays(2));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_Without_OpensAt()
    {
        var race = Approved(null, Now.AddDays(2));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_When_Window_Already_Closed()
    {
        var race = Approved(Now.AddDays(-2), Now.AddMinutes(-1));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_When_Package_Expired()
    {
        var race = Approved(Now.AddHours(-1), Now.AddDays(2));
        race.SetPackageInfo(Guid.NewGuid(), Now.AddMinutes(-1));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Ignores_Non_Approved_Events()
    {
        var draft = Draft();
        draft.SetRegistrationWindow(Now.AddHours(-1), Now.AddDays(2));
        Assert.False(draft.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Draft, draft.Status);

        var pending = Draft();
        pending.SubmitForApproval();
        pending.SetRegistrationWindow(Now.AddHours(-1), Now.AddDays(2));
        Assert.False(pending.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.PendingApproval, pending.Status);
    }

    [Fact]
    public void AutoOpen_Is_Idempotent()
    {
        var race = Approved(Now.AddHours(-1), Now.AddDays(2));

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Not_Reopen_A_Suspended_Event()
    {
        var race = Approved(Now.AddHours(-1), Now.AddDays(2));
        race.SuspendByManager("Vi phạm quy định nền tảng");

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Suspended, race.Status);
    }

    [Fact]
    public void AutoClose_Closes_When_Open_And_ClosesAt_Reached()
    {
        var race = Approved(Now.AddDays(-2), Now.AddDays(1));
        Assert.True(race.TryAutoOpenRegistration(Now.AddDays(-1)));

        Assert.True(race.TryAutoCloseRegistration(Now.AddDays(1)));
        Assert.Equal(RaceEventStatus.Closed, race.Status);
        Assert.Throws<RaceDay.Shared.Domain.Exceptions.DomainException>(() => race.EnsureAcceptsRegistration());
    }

    [Fact]
    public void AutoClose_Does_Nothing_Before_ClosesAt_Or_Without_ClosesAt()
    {
        var race = Approved(Now.AddHours(-1), Now.AddDays(2));
        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.False(race.TryAutoCloseRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);

        var openEnded = Approved(Now.AddHours(-1), null);
        Assert.True(openEnded.TryAutoOpenRegistration(Now));
        Assert.False(openEnded.TryAutoCloseRegistration(Now.AddYears(1)));
        Assert.Equal(RaceEventStatus.RegistrationOpen, openEnded.Status);
    }

    [Fact]
    public void AutoClose_Ignores_Events_That_Are_Not_Open()
    {
        var race = Approved(Now.AddHours(-1), Now.AddMinutes(-1));
        Assert.False(race.TryAutoCloseRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }
}
