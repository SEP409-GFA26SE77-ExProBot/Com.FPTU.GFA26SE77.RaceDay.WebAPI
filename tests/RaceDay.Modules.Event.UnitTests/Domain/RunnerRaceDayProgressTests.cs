using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

public class RunnerRaceDayProgressTests
{
    private static readonly Guid Staff = Guid.NewGuid();
    private static readonly DateTime Gun = new(2026, 12, 6, 23, 0, 0, DateTimeKind.Utc);

    private static EventRegistration Confirmed()
    {
        var reg = EventRegistration.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            "Runner A", "a@test.vn", "0901234567",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm("1001");
        return reg;
    }

    private static List<string> Steps(EventRegistration reg) =>
        reg.TakePendingTimeline().Select(x => x.Step).ToList();

    [Fact]
    public void Finish_read_uses_chip_elapsed_time_and_is_idempotent()
    {
        var reg = Confirmed();
        reg.RecordChipStart(Gun.AddSeconds(25));
        reg.TakePendingTimeline();

        Assert.True(reg.RecordChipFinish(Gun.AddSeconds(3625.5)));
        Assert.Equal(3600.5m, reg.ResultSeconds);
        Assert.Equal(Gun.AddSeconds(3625.5), reg.FinishedAtUtc);
        Assert.Equal(RegistrationStatus.Finished, reg.Status);
        Assert.Equal(RaceStatus.Finished, reg.RaceStatus);
        Assert.Equal([RegistrationTimelineSteps.Finished], Steps(reg));

        Assert.False(reg.RecordChipFinish(Gun.AddHours(2)));
        Assert.Equal(3600.5m, reg.ResultSeconds);
        Assert.Empty(Steps(reg));
    }

    [Fact]
    public void Finish_without_chip_start_does_not_use_gun_time()
    {
        var reg = Confirmed();
        reg.CheckIn(Staff, Gun.AddHours(-2));
        reg.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        reg.MarkGunStart(Gun);

        Assert.False(reg.RecordChipFinish(Gun.AddHours(1)));
        Assert.Null(reg.ResultSeconds);
        Assert.Null(reg.FinishedAtUtc);
    }

    [Fact]
    public void Finish_before_start_is_ignored()
    {
        var reg = Confirmed();
        reg.RecordChipStart(Gun);
        Assert.False(reg.RecordChipFinish(Gun.AddSeconds(-1)));
        Assert.Null(reg.ResultSeconds);
        Assert.Equal(RaceStatus.Running, reg.RaceStatus);
    }

    [Theory]
    [InlineData(RaceStatus.DNS)]
    [InlineData(RaceStatus.DNF)]
    [InlineData(RaceStatus.DQ)]
    public void Finish_read_does_not_overwrite_a_race_decision(RaceStatus status)
    {
        var reg = Confirmed();
        if (status != RaceStatus.DNS) reg.RecordChipStart(Gun);
        reg.ChangeRaceStatus(status, "Quyết định của trọng tài", Staff, Gun.AddMinutes(10), Gun);

        Assert.False(reg.RecordChipFinish(Gun.AddHours(1)));
        Assert.Equal(status, reg.RaceStatus);
        Assert.Null(reg.ResultSeconds);
    }

    [Fact]
    public void Kit_needs_check_in_first_and_is_recorded_once()
    {
        var reg = Confirmed();
        Assert.Throws<DomainException>(() => reg.ConfirmKitCollected(Staff, Gun.AddHours(-2)));

        reg.CheckIn(Staff, Gun.AddHours(-2));
        Assert.True(reg.ConfirmKitCollected(Staff, Gun.AddHours(-2)));
        Assert.False(reg.ConfirmKitCollected(Staff, Gun.AddHours(-1)));
        Assert.Equal(Gun.AddHours(-2), reg.KitCollectedAtUtc);
        Assert.Equal(
            [RegistrationTimelineSteps.Registered, RegistrationTimelineSteps.Confirmed,
                RegistrationTimelineSteps.CheckedIn, RegistrationTimelineSteps.KitCollected],
            Steps(reg));
    }

    [Fact]
    public void Runner_can_report_kit_not_received_once_before_running()
    {
        var reg = Confirmed();
        Assert.False(reg.CanReportKitNotReceived);
        reg.CheckIn(Staff, Gun.AddHours(-2));
        reg.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        Assert.True(reg.CanReportKitNotReceived);

        Assert.Throws<DomainException>(() => reg.ReportKitNotReceived(Guid.NewGuid(), null, Gun.AddHours(-1)));
        reg.ReportKitNotReceived(reg.UserId, "Thiếu áo", Gun.AddHours(-1));

        Assert.False(reg.CanReportKitNotReceived);
        Assert.Equal("Thiếu áo", reg.KitNotReceivedNote);
        Assert.Throws<DomainException>(() => reg.ReportKitNotReceived(reg.UserId, null, Gun.AddMinutes(-30)));
    }

    [Fact]
    public void Gun_start_only_moves_runners_with_kit_and_is_not_chip_time()
    {
        var noKit = Confirmed();
        Assert.False(noKit.MarkGunStart(Gun));
        Assert.Equal(RaceStatus.NotStarted, noKit.RaceStatus);

        var reg = Confirmed();
        reg.CheckIn(Staff, Gun.AddHours(-2));
        reg.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        Assert.True(reg.MarkGunStart(Gun));
        Assert.False(reg.MarkGunStart(Gun.AddMinutes(1)));
        Assert.Equal(RaceStatus.Running, reg.RaceStatus);
        Assert.Equal(Gun, reg.StartedAtUtc);
        Assert.Null(reg.StartChipAtUtc);
        Assert.False(reg.CanReportKitNotReceived);
    }

    [Fact]
    public void Start_read_after_gun_sets_chip_start_and_keeps_gun_marker()
    {
        var reg = Confirmed();
        reg.CheckIn(Staff, Gun.AddHours(-2));
        reg.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        reg.MarkGunStart(Gun);
        reg.TakePendingTimeline();

        Assert.True(reg.RecordChipStart(Gun.AddMinutes(2)));
        Assert.Equal(Gun.AddMinutes(2), reg.StartChipAtUtc);
        Assert.Equal(Gun, reg.StartedAtUtc);
        Assert.Equal([RegistrationTimelineSteps.StartChip], Steps(reg));
        Assert.Null(reg.MarkAutoDns(Gun.AddMinutes(5)));
    }

    [Fact]
    public void Auto_dns_applies_to_running_from_gun_and_not_started_runners()
    {
        var running = Confirmed();
        running.CheckIn(Staff, Gun.AddHours(-2));
        running.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        running.MarkGunStart(Gun);
        var noShow = Confirmed();

        var change = running.MarkAutoDns(Gun.AddMinutes(5));
        Assert.NotNull(change);
        Assert.Equal(RaceStatus.Running, change!.PreviousStatus);
        Assert.Equal(RaceStatus.DNS, running.RaceStatus);
        Assert.Equal(Guid.Empty, change.ChangedByUserId);
        Assert.NotNull(noShow.MarkAutoDns(Gun.AddMinutes(5)));
        Assert.Equal(RaceStatus.DNS, noShow.RaceStatus);
        Assert.Contains(RegistrationTimelineSteps.Dns, Steps(noShow));
    }

    [Fact]
    public void Manual_dns_is_allowed_for_gun_running_without_start_read()
    {
        var reg = Confirmed();
        reg.CheckIn(Staff, Gun.AddHours(-2));
        reg.ConfirmKitCollected(Staff, Gun.AddHours(-2));
        reg.MarkGunStart(Gun);

        reg.ChangeRaceStatus(RaceStatus.DNS, "Không có mặt", Staff, Gun.AddMinutes(3), Gun);
        Assert.Equal(RaceStatus.DNS, reg.RaceStatus);

        var started = Confirmed();
        started.RecordChipStart(Gun.AddMinutes(1));
        Assert.Throws<DomainException>(() =>
            started.ChangeRaceStatus(RaceStatus.DNS, "x", Staff, Gun.AddMinutes(3), Gun));
    }
}
