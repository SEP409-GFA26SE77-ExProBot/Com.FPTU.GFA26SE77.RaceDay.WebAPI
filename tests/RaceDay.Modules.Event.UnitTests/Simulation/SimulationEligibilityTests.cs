using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public class SimulationEligibilityTests
{
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid OtherDistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTime At = new(2026, 12, 18, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Confirmed_with_bib_and_not_started_is_eligible_before_check_in()
    {
        var registration = Confirmed();
        Assert.Null(registration.CheckedInAtUtc);
        Assert.Equal(RaceStatus.NotStarted, registration.RaceStatus);
        Assert.True(Allow(registration));
    }

    [Fact]
    public void Check_in_and_kit_collection_do_not_remove_eligibility()
    {
        var registration = Confirmed();
        Assert.True(registration.CheckIn(Guid.NewGuid(), At));
        Assert.Equal(RaceStatus.NotStarted, registration.RaceStatus);
        Assert.Null(registration.StartedAtUtc);
        Assert.True(Allow(registration));

        Assert.True(registration.ConfirmKitCollected(Guid.NewGuid(), At.AddMinutes(1)));
        Assert.Equal(RaceStatus.NotStarted, registration.RaceStatus);
        Assert.Null(registration.StartChipAtUtc);
        Assert.True(Allow(registration));
    }

    [Fact]
    public void Gun_only_running_is_eligible_and_a_running_row_without_a_gun_marker_is_not()
    {
        var registration = Confirmed();
        registration.CheckIn(Guid.NewGuid(), At);
        registration.ConfirmKitCollected(Guid.NewGuid(), At);
        Assert.True(registration.MarkGunStart(At.AddMinutes(30)));
        Assert.Equal(RaceStatus.Running, registration.RaceStatus);
        Assert.Equal(At.AddMinutes(30), registration.StartedAtUtc);
        Assert.Null(registration.StartChipAtUtc);
        Assert.True(Allow(registration));

        var ambiguous = State(race: nameof(RaceStatus.Running), gun: null);
        Assert.False(SimulationEligibility.CanEnter(ambiguous, EventId, DistanceId));
        Assert.False(SimulationEligibility.CanCommitFinish(ambiguous, EventId, DistanceId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Chip_start_or_a_real_start_scan_excludes_the_runner(bool byScan)
    {
        if (byScan)
        {
            var scanned = State(hasStartScan: true);
            Assert.Null(scanned.StartChipAtUtc);
            Assert.False(SimulationEligibility.CanEnter(scanned, EventId, DistanceId));
            return;
        }

        var registration = Confirmed();
        Assert.True(registration.RecordChipStart(At));
        Assert.NotNull(registration.StartChipAtUtc);
        Assert.False(Allow(registration));
    }

    [Fact]
    public void Finish_fields_and_terminal_race_status_are_excluded()
    {
        Assert.False(SimulationEligibility.CanEnter(State(finished: At), EventId, DistanceId));
        Assert.False(SimulationEligibility.CanEnter(State(result: 90), EventId, DistanceId));

        var finished = Confirmed();
        Assert.True(finished.Finish(At.AddHours(1), 3600));
        Assert.False(Allow(finished));

        Assert.False(Allow(Stopped(RaceStatus.DNS)));
        Assert.False(Allow(Stopped(RaceStatus.DNF)));
        Assert.False(Allow(Stopped(RaceStatus.DQ)));
    }

    [Fact]
    public void Unconfirmed_missing_bib_and_wrong_distance_are_excluded()
    {
        var pendingPayment = Create();
        Assert.Equal(RegistrationStatus.PendingPayment, pendingPayment.Status);
        Assert.False(Allow(pendingPayment));

        var pendingApproval = Create();
        pendingApproval.MarkPaidPendingApproval();
        Assert.False(Allow(pendingApproval));

        var rejected = Create();
        rejected.MarkPaidPendingApproval();
        rejected.Reject("Hồ sơ không hợp lệ");
        Assert.False(Allow(rejected));

        var cancelled = Create();
        cancelled.CancelUnpaid();
        Assert.False(Allow(cancelled));

        var noBib = Create();
        noBib.Confirm("  ");
        Assert.False(Allow(noBib));

        var confirmed = Confirmed();
        Assert.False(SimulationEligibility.CanEnter(confirmed, EventId, OtherDistanceId, false));
        Assert.False(SimulationEligibility.CanEnter(confirmed, Guid.NewGuid(), DistanceId, false));
    }

    [Fact]
    public void Sql_predicates_match_the_in_memory_rule_for_states_the_domain_can_produce()
    {
        var open = Confirmed();
        var gun = Confirmed();
        gun.CheckIn(Guid.NewGuid(), At);
        gun.ConfirmKitCollected(Guid.NewGuid(), At);
        gun.MarkGunStart(At);
        var chip = Confirmed();
        chip.RecordChipStart(At);
        var finished = Confirmed();
        finished.Finish(At.AddHours(1), 100);

        var list = SimulationEligibility.EligibleOnDistance(EventId, DistanceId).Compile();

        Assert.True(list(open));
        Assert.True(list(gun));
        Assert.False(list(chip));
        Assert.False(list(finished));
        Assert.False(SimulationEligibility.EligibleOnDistance(Guid.NewGuid(), DistanceId).Compile()(open));

        Assert.True(SimulationEligibility.CanUpdateFinish(open.Id, EventId, DistanceId, "A0042").Compile()(open));
        Assert.True(SimulationEligibility.CanUpdateFinish(gun.Id, EventId, DistanceId, "A0042").Compile()(gun));
        Assert.False(SimulationEligibility.CanUpdateFinish(chip.Id, EventId, DistanceId, "A0042").Compile()(chip));
        Assert.False(SimulationEligibility.CanUpdateFinish(open.Id, EventId, DistanceId, "Z9000").Compile()(open));

        Assert.True(SimulationEligibility.CanUpdateRaceDecision(open.Id, EventId, DistanceId, "A0042").Compile()(open));
        Assert.False(SimulationEligibility.CanUpdateRaceDecision(gun.Id, EventId, DistanceId, "A0042").Compile()(gun));
        Assert.False(SimulationEligibility.CanUpdateRaceDecision(chip.Id, EventId, DistanceId, "A0042").Compile()(chip));
        Assert.False(SimulationEligibility.CanCommitRaceDecision(gun, hasRealStartScan: false));
        Assert.False(SimulationEligibility.CanCommitRaceDecision(open, hasRealStartScan: true));
        Assert.Equal(
            SimulationEligibility.RealStartScanBlockedMessage,
            SimulationEligibility.RaceDecisionBlockReason(open, hasRealStartScan: true));
    }

    [Fact]
    public void Deleting_a_result_keeps_gun_and_chip_and_restores_only_a_runner_without_a_real_start()
    {
        var pure = Confirmed();
        pure.Finish(At.AddHours(1), 100);
        pure.RemoveLeaderboardResult();
        Assert.Equal(RaceStatus.NotStarted, pure.RaceStatus);
        Assert.Null(pure.StartedAtUtc);
        Assert.Null(pure.StartChipAtUtc);
        Assert.True(Allow(pure));

        var gun = Confirmed();
        gun.CheckIn(Guid.NewGuid(), At);
        gun.ConfirmKitCollected(Guid.NewGuid(), At);
        gun.MarkGunStart(At);
        var gunAt = gun.StartedAtUtc;
        var checkedIn = gun.CheckedInAtUtc;
        var kit = gun.KitCollectedAtUtc;
        gun.Finish(At.AddHours(1), 200);
        gun.RemoveLeaderboardResult();
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.Equal(gunAt, gun.StartedAtUtc);
        Assert.Null(gun.StartChipAtUtc);
        Assert.Equal(checkedIn, gun.CheckedInAtUtc);
        Assert.Equal(kit, gun.KitCollectedAtUtc);
        Assert.Equal("A0042", gun.BibNumber);
        Assert.True(Allow(gun));

        var chip = Confirmed();
        chip.RecordChipStart(At);
        Assert.True(chip.RecordChipFinish(At.AddHours(1)));
        chip.RemoveLeaderboardResult();
        Assert.NotNull(chip.StartChipAtUtc);
        Assert.False(Allow(chip));

        var manual = Confirmed();
        manual.SetLeaderboardResult(At, At.AddHours(1), 300);
        manual.RemoveLeaderboardResult();
        Assert.Equal(At, manual.StartChipAtUtc);
        Assert.Equal(At, manual.StartedAtUtc);
        Assert.False(Allow(manual));
    }

    [Fact]
    public void Gun_only_finish_preserves_the_gun_marker_and_does_not_invent_a_chip()
    {
        var registration = Confirmed();
        registration.CheckIn(Guid.NewGuid(), At);
        registration.ConfirmKitCollected(Guid.NewGuid(), At);
        registration.MarkGunStart(At);
        Assert.True(registration.Finish(At.AddHours(1), 3600));

        Assert.Equal(RegistrationStatus.Finished, registration.Status);
        Assert.Equal(RaceStatus.Finished, registration.RaceStatus);
        Assert.Equal(At, registration.StartedAtUtc);
        Assert.Null(registration.StartChipAtUtc);
        Assert.Equal(At, registration.CheckedInAtUtc);
        Assert.NotNull(registration.KitCollectedAtUtc);
        Assert.Equal("A0042", registration.BibNumber);
    }

    private static bool Allow(EventRegistration registration)
        => SimulationEligibility.CanEnter(registration, EventId, DistanceId, hasRealStartScan: false);

    private static EventRegistration Stopped(RaceStatus target)
    {
        var registration = Confirmed();
        if (target == RaceStatus.DNS)
        {
            registration.ChangeRaceStatus(target, "Absent", Guid.NewGuid(), At, At);
            return registration;
        }

        registration.CheckIn(Guid.NewGuid(), At);
        registration.ConfirmKitCollected(Guid.NewGuid(), At);
        registration.MarkGunStart(At);
        registration.ChangeRaceStatus(target, "Stopped", Guid.NewGuid(), At.AddMinutes(1), null);
        return registration;
    }

    private static SimulationRegistrationState State(
        string race = nameof(RaceStatus.NotStarted),
        DateTime? gun = null,
        DateTime? chip = null,
        DateTime? finished = null,
        long? result = null,
        bool hasStartScan = false)
        => new(Guid.NewGuid(), EventId, DistanceId, "A0042", "An", nameof(RegistrationStatus.Confirmed), race,
            gun, finished, result, chip, hasStartScan);

    private static EventRegistration Confirmed()
    {
        var registration = Create();
        registration.Confirm("A0042");
        return registration;
    }

    private static EventRegistration Create()
        => EventRegistration.Create(
            EventId, DistanceId, Guid.NewGuid(),
            "Nguyen Van A", "a@raceday.vn", "0901111222",
            new DateOnly(1995, 1, 1), "Male", null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
}
