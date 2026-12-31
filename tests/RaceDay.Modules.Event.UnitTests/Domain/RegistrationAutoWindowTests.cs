using RaceDay.Modules.Event.Domain.Events;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Mở/đóng đăng ký tự động theo RegistrationOpensAtUtc / RegistrationClosesAtUtc (job RegistrationWindowHostedService).</summary>
public class RegistrationAutoWindowTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly DateTime Now = new(2027, 1, 5, 3, 0, 0, DateTimeKind.Utc);

    private static RaceEvent Draft(DateOnly? raceDate = null)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "Auto Window Test",
            "Ho Hoan Kiem, Ha Noi",
            raceDate ?? new DateOnly(2027, 6, 1),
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

    private static RaceEvent Approved(DateTime? opensAt, DateOnly? raceDate = null)
    {
        var race = Draft(raceDate);
        race.SetRegistrationOpensAt(opensAt);
        race.SubmitForApproval();
        race.Approve();
        return race;
    }

    [Fact]
    public void AutoOpen_Opens_When_Approved_And_Window_Started()
    {
        var race = Approved(Now.AddHours(-1));

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
        race.EnsureAcceptsRegistration();
    }

    [Fact]
    public void AutoOpen_Opens_Exactly_At_OpensAt()
    {
        var race = Approved(Now);

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_Before_OpensAt()
    {
        var race = Approved(Now.AddMinutes(1));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_Without_OpensAt()
    {
        var race = Approved(null);

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_When_Window_Already_Closed()
    {
        var race = Approved(Now.AddDays(-2), new DateOnly(2027, 1, 5));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Nothing_When_Package_Expired()
    {
        var race = Approved(Now.AddHours(-1));
        race.SetPackageInfo(Guid.NewGuid(), Now.AddMinutes(-1));

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoOpen_Ignores_Non_Approved_Events()
    {
        var draft = Draft();
        draft.SetRegistrationOpensAt(Now.AddHours(-1));
        Assert.False(draft.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Draft, draft.Status);

        var pending = Draft();
        pending.SetRegistrationOpensAt(Now.AddHours(-1));
        pending.SubmitForApproval();
        Assert.False(pending.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.PendingApproval, pending.Status);
    }

    [Fact]
    public void AutoOpen_Is_Idempotent()
    {
        var race = Approved(Now.AddHours(-1));

        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
    }

    [Fact]
    public void AutoOpen_Does_Not_Reopen_A_Suspended_Event()
    {
        var race = Approved(Now.AddHours(-1));
        race.SuspendByManager("Vi phạm quy định nền tảng");

        Assert.False(race.TryAutoOpenRegistration(Now));
        Assert.Equal(RaceEventStatus.Suspended, race.Status);
    }

    [Fact]
    public void AutoClose_Moves_To_InProgress_When_The_Default_Deadline_Is_Reached()
    {
        // Ngày thi đấu 06/01 → hạn đăng ký 23:59:59 ngày 05/01 giờ Việt Nam = 16:59:59 UTC.
        var race = Approved(Now.AddDays(-2), new DateOnly(2027, 1, 6));
        var deadline = new DateTime(2027, 1, 5, 16, 59, 59, DateTimeKind.Utc);
        Assert.Equal(deadline, race.RegistrationClosesAtUtc);
        Assert.True(race.TryAutoOpenRegistration(Now.AddDays(-1)));

        Assert.False(race.TryAutoCloseRegistration(deadline.AddSeconds(-1)));
        Assert.True(race.TryAutoCloseRegistration(deadline));
        Assert.Equal(RaceEventStatus.InProgress, race.Status);
        Assert.Throws<RaceDay.Shared.Domain.Exceptions.DomainException>(() => race.EnsureAcceptsRegistration());
    }

    [Fact]
    public void AutoClose_Does_Nothing_Before_ClosesAt_Or_Without_ClosesAt()
    {
        var race = Approved(Now.AddHours(-1));
        Assert.True(race.TryAutoOpenRegistration(Now));
        Assert.False(race.TryAutoCloseRegistration(Now));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);

        var openEnded = Approved(null);
        openEnded.OpenRegistration();
        Assert.False(openEnded.TryAutoCloseRegistration(Now.AddYears(1)));
        Assert.Equal(RaceEventStatus.RegistrationOpen, openEnded.Status);
    }

    [Fact]
    public void AutoClose_Ignores_Events_That_Are_Not_Open()
    {
        var race = Approved(Now.AddDays(-1), new DateOnly(2027, 1, 5));
        Assert.False(race.TryAutoCloseRegistration(Now));
        Assert.Equal(RaceEventStatus.Approved, race.Status);
    }

    [Fact]
    public void AutoClose_After_The_Race_Is_Over_Only_Closes()
    {
        var race = Approved(Now.AddDays(-2), new DateOnly(2027, 1, 6));
        Assert.True(race.TryAutoOpenRegistration(Now.AddDays(-1)));

        Assert.True(race.TryAutoCloseRegistration(Now.AddDays(5)));
        Assert.Equal(RaceEventStatus.Closed, race.Status);
    }

    [Fact]
    public void Deadline_Follows_The_Race_Date()
    {
        var race = Draft(new DateOnly(2027, 1, 20));
        race.SetRegistrationOpensAt(Now);
        Assert.Equal(new DateTime(2027, 1, 19, 16, 59, 59, DateTimeKind.Utc), race.RegistrationClosesAtUtc);

        race.UpdateDraftProfile(null, null, null, new DateOnly(2027, 2, 1), null, null, null, null, null, null);
        race.SetRegistrationOpensAt(race.RegistrationOpensAtUtc);
        Assert.Equal(new DateTime(2027, 1, 31, 16, 59, 59, DateTimeKind.Utc), race.RegistrationClosesAtUtc);
    }

    [Fact]
    public void Deadline_Is_Capped_By_The_Package_Expiry()
    {
        // Hạn gói được so với giờ máy thật nên phải là ngày còn rất xa.
        var race = Draft(new DateOnly(2099, 1, 20));
        var expires = new DateTime(2099, 1, 15, 3, 0, 0, DateTimeKind.Utc);
        race.SetPackageInfo(Guid.NewGuid(), expires);
        race.SetRegistrationOpensAt(Now);
        Assert.Equal(expires, race.RegistrationClosesAtUtc);
    }
}
