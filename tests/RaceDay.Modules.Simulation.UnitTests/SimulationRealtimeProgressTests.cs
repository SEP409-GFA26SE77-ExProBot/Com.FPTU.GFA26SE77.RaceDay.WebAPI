using System.Text.Json;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Simulation.Application;
using RaceDay.Modules.Simulation.Contracts;
using RaceDay.Modules.Simulation.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Simulation.UnitTests;

public class SimulationRealtimeProgressTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _a = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly Guid _b = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task A01_B04_C01_Ready_progress_is_zero_and_next_checkpoint_is_start()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        var athlete = Athlete(created, _a);

        Assert.Equal("Ready", created.Phase);
        Assert.Equal(0, athlete.CourseKm);
        Assert.Equal(0, athlete.ProgressPercentage);
        Assert.Equal(created.DistanceKm, athlete.RemainingKm);
        Assert.Equal(0, athlete.PassedCheckpointCount);
        Assert.Equal(5, athlete.TotalCheckpointCount);
        Assert.Null(athlete.LastCheckpointId);
        Assert.Equal("start", athlete.NextCheckpointId);
        Assert.Null(athlete.PaceMinutesPerKm);
        Assert.Empty(athlete.Splits);
    }

    [Fact]
    public async Task A02_C02_Start_records_the_start_split_and_points_to_the_next_checkpoint()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        var started = await book.StartAsync(created.RunId);
        var athlete = Athlete(started, _a);

        Assert.Equal(0, athlete.ProgressPercentage);
        Assert.Equal(10, athlete.RemainingKm);
        Assert.Equal(["start"], athlete.Splits.Select(split => split.CheckpointId));
        Assert.Equal(1, athlete.PassedCheckpointCount);
        Assert.Equal("start", athlete.LastCheckpointId);
        Assert.Equal("cp-2.7", athlete.NextCheckpointId);
        Assert.NotNull(athlete.PaceMinutesPerKm);
        Assert.Equal(60d / athlete.SpeedKmh, athlete.PaceMinutesPerKm);
    }

    [Fact]
    public async Task A03_C03_C11_Running_progress_uses_course_km_over_distance_km()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.SetBaseSpeedAsync(created.RunId, _a, 40);
        await AdvanceUntil(book, created.RunId, athlete => athlete.CourseKm >= 3.5);
        var snapshot = book.SnapshotOf(created.RunId)!;
        var athlete = Athlete(snapshot, _a);

        Assert.True(athlete.CourseKm >= 3.5);
        Assert.Equal(athlete.CourseKm / snapshot.DistanceKm * 100d, athlete.ProgressPercentage, 9);
        Assert.Equal(Math.Max(0, snapshot.DistanceKm - athlete.CourseKm), athlete.RemainingKm, 9);
        Assert.Contains(athlete.Splits, split => split.CheckpointId == "cp-2.7");
        Assert.Equal(athlete.Splits.Count, athlete.PassedCheckpointCount);
        Assert.Equal(athlete.Splits[^1].CheckpointId, athlete.LastCheckpointId);
        Assert.Equal("cp-2.7", athlete.Splits.First(split => split.CheckpointId == "cp-2.7").CheckpointId);
        Assert.Equal(60d / athlete.SpeedKmh, athlete.PaceMinutesPerKm!.Value, 9);
        Assert.InRange(athlete.ProgressPercentage, 0, 100);
        Assert.True(athlete.RemainingKm >= 0);
        AssertFinite(athlete);
    }

    [Fact]
    public async Task A04_B05_C05_Finish_is_one_hundred_percent_with_no_next_checkpoint()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 7);
        await book.StartAsync(created.RunId);
        await AdvanceUntilFinished(book, created.RunId);
        var finished = book.SnapshotOf(created.RunId)!;
        Assert.Equal("Finished", finished.Phase);

        foreach (var athlete in finished.Athletes)
        {
            Assert.Equal("Finished", athlete.Motion);
            Assert.Equal(100, athlete.ProgressPercentage);
            Assert.Equal(0, athlete.RemainingKm);
            Assert.Equal(athlete.Splits.Count, athlete.PassedCheckpointCount);
            Assert.Equal(5, athlete.PassedCheckpointCount);
            Assert.Equal("finish", athlete.LastCheckpointId);
            Assert.Null(athlete.NextCheckpointId);
            Assert.Null(athlete.PaceMinutesPerKm);
            Assert.True(athlete.ValidFinish);
            AssertFinite(athlete);
        }
    }

    [Fact]
    public async Task A08_Invalid_finish_km_still_refuses_to_create_a_run()
    {
        var fields = new MutableFields(InvalidFinishField());
        var book = new SimulationSessionBook(fields, new RecordingGateway(), new NoopSimulationBroadcaster(), new TestSimulationJournal());
        var error = await Assert.ThrowsAsync<DomainException>(() => book.CreateAsync(_eventId, _distanceId, null, 1));
        Assert.Contains("ngoài cự ly", error.Message);
        Assert.Null(book.ActiveSnapshot(_eventId, _distanceId));
    }

    [Fact]
    public async Task B03_Speed_zero_clears_pace_and_holds_progress()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(5, CancellationToken.None);
        await book.SetBaseSpeedAsync(created.RunId, _a, 0);
        await book.AdvanceRunningAsync(30, CancellationToken.None);
        var athlete = Athlete(book.SnapshotOf(created.RunId)!, _a);

        Assert.Equal(0, athlete.SpeedKmh);
        Assert.Null(athlete.PaceMinutesPerKm);
        var held = athlete.CourseKm;
        await book.AdvanceRunningAsync(10, CancellationToken.None);
        Assert.Equal(held, Athlete(book.SnapshotOf(created.RunId)!, _a).CourseKm);
    }

    [Fact]
    public async Task B06_D11_D12_Dnf_dns_dq_keep_progress_and_clear_pace_and_next_checkpoint()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        var dns = await book.RecordDecisionAsync(created.RunId, _b, "DNS", "Absent", null, Guid.NewGuid(), "start");
        var dnsAthlete = Athlete(dns, _b);
        Assert.Equal("Dns", dnsAthlete.Motion);
        Assert.Equal(0, dnsAthlete.ProgressPercentage);
        Assert.Equal(10, dnsAthlete.RemainingKm);
        Assert.Null(dnsAthlete.PaceMinutesPerKm);
        Assert.Null(dnsAthlete.NextCheckpointId);
        Assert.NotEqual(100, dnsAthlete.ProgressPercentage);

        await book.StartAsync(created.RunId);
        await AdvanceUntil(book, created.RunId, athlete => athlete.RegistrationId == _a && athlete.CourseKm >= 3.5);
        var before = Athlete(book.SnapshotOf(created.RunId)!, _a);
        var dnf = await book.RecordDecisionAsync(created.RunId, _a, "DNF", "Injury", null, Guid.NewGuid(), "cp-5", organizer: true);
        var dnfAthlete = Athlete(dnf, _a);
        Assert.Equal("Dnf", dnfAthlete.Motion);
        Assert.Equal(before.CourseKm, dnfAthlete.CourseKm);
        Assert.Equal(before.ProgressPercentage, dnfAthlete.ProgressPercentage);
        Assert.Equal(before.RemainingKm, dnfAthlete.RemainingKm);
        Assert.True(dnfAthlete.ProgressPercentage < 100);
        Assert.True(dnfAthlete.RemainingKm > 0);
        Assert.Null(dnfAthlete.PaceMinutesPerKm);
        Assert.Null(dnfAthlete.NextCheckpointId);
        Assert.Equal(before.LastCheckpointId, dnfAthlete.LastCheckpointId);

        var (dqBook, _) = NewBook();
        var dqRun = await dqBook.CreateAsync(_eventId, _distanceId, null, 42);
        await dqBook.StartAsync(dqRun.RunId);
        await AdvanceUntil(dqBook, dqRun.RunId, athlete => athlete.RegistrationId == _a && athlete.CourseKm >= 3.5);
        var beforeDq = Athlete(dqBook.SnapshotOf(dqRun.RunId)!, _a);
        var reported = await dqBook.RecordDecisionAsync(dqRun.RunId, _a, "DQ", "Wrong bib", "Photo", Guid.NewGuid(), "cp-5");
        Assert.Equal("Racing", Athlete(reported, _a).Motion);
        Assert.NotNull(Athlete(reported, _a).NextCheckpointId);
        var reviewed = await dqBook.ReviewDecisionAsync(reported.RunId, reported.Decisions![0].Id, true, "Confirmed", Guid.NewGuid());
        var dqAthlete = Athlete(reviewed, _a);
        Assert.Equal("Dq", dqAthlete.Motion);
        Assert.Equal(beforeDq.CourseKm, dqAthlete.CourseKm);
        Assert.True(dqAthlete.ProgressPercentage < 100);
        Assert.True(dqAthlete.RemainingKm > 0);
        Assert.Null(dqAthlete.PaceMinutesPerKm);
        Assert.Null(dqAthlete.NextCheckpointId);
    }

    [Fact]
    public async Task B07_D01_D02_Pause_holds_progress_and_pace_then_resume_continues()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await AdvanceUntil(book, created.RunId, athlete => athlete.CourseKm >= 3.5);
        var paused = await book.PauseAsync(created.RunId);
        var held = Athlete(paused, _a);
        Assert.Equal("Paused", paused.Phase);
        Assert.NotNull(held.PaceMinutesPerKm);
        Assert.Equal(60d / held.SpeedKmh, held.PaceMinutesPerKm);

        await book.AdvanceRunningAsync(30, CancellationToken.None);
        var still = Athlete(book.SnapshotOf(created.RunId)!, _a);
        Assert.Equal(held.CourseKm, still.CourseKm);
        Assert.Equal(held.ProgressPercentage, still.ProgressPercentage);
        Assert.Equal(held.RemainingKm, still.RemainingKm);
        Assert.Equal(held.PaceMinutesPerKm, still.PaceMinutesPerKm);
        Assert.Equal(held.NextCheckpointId, still.NextCheckpointId);
        Assert.Equal(held.PassedCheckpointCount, still.PassedCheckpointCount);

        var resumed = await book.ResumeAsync(created.RunId);
        Assert.Equal("Running", resumed.Phase);
        await book.AdvanceRunningAsync(20, CancellationToken.None);
        var after = Athlete(book.SnapshotOf(created.RunId)!, _a);
        Assert.True(after.CourseKm > held.CourseKm);
        Assert.True(after.ProgressPercentage > held.ProgressPercentage);
    }

    [Fact]
    public async Task B08_E07_Playback_rate_does_not_change_progress_or_pace_at_the_same_sim_state()
    {
        var slow = NewBook().Book;
        var fast = NewBook().Book;
        var slowRun = await slow.CreateAsync(_eventId, _distanceId, null, 42);
        var fastRun = await fast.CreateAsync(_eventId, _distanceId, null, 42);
        await slow.StartAsync(slowRun.RunId);
        await fast.StartAsync(fastRun.RunId);
        await slow.SetPlaybackAsync(slowRun.RunId, 1);
        await fast.SetPlaybackAsync(fastRun.RunId, 60);
        await slow.AdvanceRunningAsync(60, CancellationToken.None);
        await fast.AdvanceRunningAsync(1, CancellationToken.None);

        var left = slow.SnapshotOf(slowRun.RunId)!;
        var right = fast.SnapshotOf(fastRun.RunId)!;
        Assert.Equal(left.SimulatedSeconds, right.SimulatedSeconds);
        Assert.Equal(left.Athletes.Count, right.Athletes.Count);
        for (var i = 0; i < left.Athletes.Count; i++)
        {
            Assert.Equal(left.Athletes[i].CourseKm, right.Athletes[i].CourseKm);
            Assert.Equal(left.Athletes[i].SpeedKmh, right.Athletes[i].SpeedKmh);
            Assert.Equal(left.Athletes[i].ProgressPercentage, right.Athletes[i].ProgressPercentage);
            Assert.Equal(left.Athletes[i].RemainingKm, right.Athletes[i].RemainingKm);
            Assert.Equal(left.Athletes[i].PaceMinutesPerKm, right.Athletes[i].PaceMinutesPerKm);
            Assert.Equal(left.Athletes[i].PassedCheckpointCount, right.Athletes[i].PassedCheckpointCount);
            Assert.Equal(left.Athletes[i].LastCheckpointId, right.Athletes[i].LastCheckpointId);
            Assert.Equal(left.Athletes[i].NextCheckpointId, right.Athletes[i].NextCheckpointId);
        }
    }

    [Fact]
    public async Task C04_After_the_last_intermediate_checkpoint_next_is_finish()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.SetBaseSpeedAsync(created.RunId, _a, 40);
        await AdvanceUntil(book, created.RunId, athlete => athlete.Splits.Any(split => split.CheckpointId == "cp-7.5")
                                                         && athlete.Motion == "Racing");
        var athlete = Athlete(book.SnapshotOf(created.RunId)!, _a);
        Assert.Equal("cp-7.5", athlete.LastCheckpointId);
        Assert.Equal("finish", athlete.NextCheckpointId);
        Assert.Equal(4, athlete.PassedCheckpointCount);
        Assert.True(athlete.ProgressPercentage < 100);
    }

    [Fact]
    public async Task C06_Course_with_only_start_and_finish_counts_two_checkpoints()
    {
        var fields = new MutableFields(StartFinishField());
        var book = new SimulationSessionBook(fields, new RecordingGateway(), new NoopSimulationBroadcaster(), new TestSimulationJournal());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 3);
        Assert.All(created.Athletes, athlete =>
        {
            Assert.Equal(2, athlete.TotalCheckpointCount);
            Assert.Equal("start", athlete.NextCheckpointId);
        });

        var started = await book.StartAsync(created.RunId);
        Assert.All(started.Athletes, athlete =>
        {
            Assert.Equal(1, athlete.PassedCheckpointCount);
            Assert.Equal("start", athlete.LastCheckpointId);
            Assert.Equal("finish", athlete.NextCheckpointId);
        });
    }

    [Fact]
    public void C07_One_engine_step_can_accept_several_checkpoints()
    {
        var engine = new RaceSimulationEngine(
            1,
            1,
            [new SimulationCoursePoint(0, 0), new SimulationCoursePoint(1, 1)],
            [
                new SimulationCourseCheckpoint("s", "Start", 0, 0, 0, "start"),
                new SimulationCourseCheckpoint("a", "A", 0.3, 0, 0, "cp"),
                new SimulationCourseCheckpoint("b", "B", 0.6, 0, 0, "cp"),
                new SimulationCourseCheckpoint("f", "Finish", 1, 1, 1, "finish")
            ],
            [new SimulationAthleteSeed(_a, "A001", "An", "chip-a")],
            amplitude: 0);
        engine.SetBaseSpeed(_a, 72_000, immediate: true);
        engine.Start();
        engine.AdvanceSteps(1);
        var view = engine.Capture();
        var athlete = view.Athletes[0];
        var progress = SimulationAthleteProgressCalculator.Compute(
            athlete.CourseKm, athlete.SpeedKmh, athlete.Motion, view.Phase, 1,
            [
                new SimulationCourseCheckpoint("s", "Start", 0, 0, 0, "start"),
                new SimulationCourseCheckpoint("a", "A", 0.3, 0, 0, "cp"),
                new SimulationCourseCheckpoint("b", "B", 0.6, 0, 0, "cp"),
                new SimulationCourseCheckpoint("f", "Finish", 1, 1, 1, "finish")
            ],
            athlete.Splits,
            athlete.NextIndex);

        Assert.Equal(["s", "a", "b", "f"], athlete.Splits.Select(split => split.CheckpointId));
        Assert.Equal(4, progress.PassedCheckpointCount);
        Assert.Equal(4, progress.TotalCheckpointCount);
        Assert.Equal("f", progress.LastCheckpointId);
        Assert.Null(progress.NextCheckpointId);
        Assert.Equal(100, progress.ProgressPercentage);
        Assert.Equal(athlete.Splits.Count, athlete.NextIndex);
    }

    [Fact]
    public async Task C08_C09_Rejected_fraud_and_pause_at_checkpoint_do_not_increase_passed_count()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        var started = Athlete(book.SnapshotOf(created.RunId)!, _a);
        var rejected = await book.InjectPassageAsync(created.RunId, _a, "finish");
        var afterFraud = Athlete(rejected, _a);
        Assert.Equal(started.PassedCheckpointCount, afterFraud.PassedCheckpointCount);
        Assert.Equal(started.LastCheckpointId, afterFraud.LastCheckpointId);
        Assert.Equal(started.NextCheckpointId, afterFraud.NextCheckpointId);
        Assert.DoesNotContain(afterFraud.Splits, split => split.CheckpointId == "finish");

        await book.SetBaseSpeedAsync(created.RunId, _a, 40);
        await AdvanceUntil(book, created.RunId, athlete => athlete.Splits.Any(split => split.CheckpointId == "cp-2.7"));
        var atCp = Athlete(book.SnapshotOf(created.RunId)!, _a);
        await book.PauseAsync(created.RunId);
        var paused = Athlete(book.SnapshotOf(created.RunId)!, _a);
        Assert.Equal(atCp.PassedCheckpointCount, paused.PassedCheckpointCount);
        await book.ResumeAsync(created.RunId);
        await book.AdvanceRunningAsync(1, CancellationToken.None);
        var resumed = Athlete(book.SnapshotOf(created.RunId)!, _a);
        Assert.Equal(resumed.Splits.Select(split => split.CheckpointId).Distinct().Count(), resumed.Splits.Count);
        Assert.Equal(resumed.Splits.Count, resumed.PassedCheckpointCount);
        Assert.True(resumed.PassedCheckpointCount >= paused.PassedCheckpointCount);
    }

    [Fact]
    public async Task D03_D04_Reset_returns_progress_to_zero_and_keeps_roster_and_seed()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(20, CancellationToken.None);
        var reset = await book.ResetAsync(created.RunId, confirmDiscard: true);
        Assert.Equal(42, reset.Seed);
        Assert.Equal(["2001", "2002"], reset.Athletes.Select(athlete => athlete.Bib));
        Assert.Equal("Ready", reset.Phase);
        Assert.All(reset.Athletes, athlete =>
        {
            Assert.Equal(0, athlete.ProgressPercentage);
            Assert.Equal(10, athlete.RemainingKm);
            Assert.Equal(0, athlete.PassedCheckpointCount);
            Assert.Null(athlete.LastCheckpointId);
            Assert.Equal("start", athlete.NextCheckpointId);
            Assert.Null(athlete.PaceMinutesPerKm);
        });
    }

    [Fact]
    public async Task D05_New_run_loads_the_new_roster_and_course()
    {
        var (book, fields) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        fields.Next = StartFinishField();
        var next = await book.NewRunAsync(created.RunId, confirmDiscard: false, seed: 9, runnerCount: null);
        Assert.Equal(9, next.Seed);
        Assert.Equal(0.05, next.DistanceKm);
        Assert.Equal(["2001", "2002"], next.Athletes.Select(athlete => athlete.Bib));
        Assert.All(next.Athletes, athlete =>
        {
            Assert.Equal(2, athlete.TotalCheckpointCount);
            Assert.Equal(0.05, athlete.RemainingKm);
            Assert.Equal("start", athlete.NextCheckpointId);
        });
    }

    [Fact]
    public async Task D06_End_session_drops_the_previous_snapshot()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        var ended = await book.EndAsync(created.RunId, confirmDiscard: true);
        Assert.True(ended.Ended);
        Assert.Null(book.SnapshotOf(created.RunId));
    }

    [Fact]
    public async Task D07_D08_Commit_and_partial_commit_keep_finished_progress()
    {
        var (book, _, gateway) = NewBookWithGateway();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 7);
        await book.StartAsync(created.RunId);
        await AdvanceUntilFinished(book, created.RunId);
        var finished = book.SnapshotOf(created.RunId)!;
        var before = finished.Athletes.ToDictionary(athlete => athlete.RegistrationId);

        gateway.Handler = command =>
        {
            var items = command.Drafts.Select((draft, index) => new SimulationCommitItemResult(
                draft.RegistrationId,
                index == 0 ? SimulationCommitOutcomes.CommittedThisRun : SimulationCommitOutcomes.Retryable,
                index == 0 ? null : "retry",
                index == 0 ? SimulationClockMath.RoundSeconds(draft.ElapsedSeconds) : null)).ToList();
            return Task.FromResult(new SimulationCommitBatch(true, null, items));
        };

        var partial = await book.CommitAsync(created.RunId);
        Assert.Equal("Partial", partial.Snapshot.CommitState);
        foreach (var athlete in partial.Snapshot.Athletes)
        {
            Assert.Equal(before[athlete.RegistrationId].ProgressPercentage, athlete.ProgressPercentage);
            Assert.Equal(before[athlete.RegistrationId].RemainingKm, athlete.RemainingKm);
            Assert.Equal(before[athlete.RegistrationId].LastCheckpointId, athlete.LastCheckpointId);
            Assert.Equal(100, athlete.ProgressPercentage);
        }

        gateway.Handler = null;
        var committed = await book.CommitAsync(created.RunId);
        Assert.Equal("Committed", committed.Snapshot.CommitState);
        Assert.All(committed.Snapshot.Athletes, athlete => Assert.Equal(100, athlete.ProgressPercentage));
        Assert.All(committed.Items.Where(item => item.ResultSeconds is not null), item =>
        {
            var athlete = committed.Snapshot.Athletes.Single(row => row.RegistrationId == item.RegistrationId);
            Assert.Equal(athlete.ResultSeconds, item.ResultSeconds);
        });
    }

    [Fact]
    public async Task D09_D10_Roster_athletes_receive_the_same_progress_fields()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(15, CancellationToken.None);
        var snapshot = book.SnapshotOf(created.RunId)!;
        Assert.Equal(2, snapshot.Athletes.Count);
        Assert.All(snapshot.Athletes, athlete =>
        {
            Assert.True(athlete.ProgressPercentage >= 0);
            Assert.Equal(athlete.Splits.Count, athlete.PassedCheckpointCount);
            Assert.Equal(5, athlete.TotalCheckpointCount);
            Assert.NotNull(athlete.NextCheckpointId);
            AssertFinite(athlete);
        });
    }

    [Fact]
    public async Task E01_E02_E03_Snapshot_json_keeps_existing_fields_and_adds_progress_fields()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        var readyJson = JsonSerializer.Serialize(created, Json);
        using (var ready = JsonDocument.Parse(readyJson))
        {
            var athlete = ready.RootElement.GetProperty("athletes")[0];
            Assert.True(athlete.TryGetProperty("registrationId", out _));
            Assert.True(athlete.TryGetProperty("bib", out _));
            Assert.True(athlete.TryGetProperty("fullName", out _));
            Assert.True(athlete.TryGetProperty("chipId", out _));
            Assert.True(athlete.TryGetProperty("baseKmh", out _));
            Assert.True(athlete.TryGetProperty("speedKmh", out _));
            Assert.True(athlete.TryGetProperty("courseKm", out _));
            Assert.True(athlete.TryGetProperty("motion", out _));
            Assert.True(athlete.TryGetProperty("sos", out _));
            Assert.True(athlete.TryGetProperty("validFinish", out _));
            Assert.True(athlete.TryGetProperty("resultSeconds", out var resultSeconds));
            Assert.Equal(JsonValueKind.Null, resultSeconds.ValueKind);
            Assert.True(athlete.TryGetProperty("finishSimSeconds", out var finishSim));
            Assert.Equal(JsonValueKind.Null, finishSim.ValueKind);
            Assert.True(athlete.TryGetProperty("splits", out _));
            Assert.Equal(0, athlete.GetProperty("progressPercentage").GetDouble());
            Assert.Equal(10, athlete.GetProperty("remainingKm").GetDouble());
            Assert.Equal(JsonValueKind.Null, athlete.GetProperty("paceMinutesPerKm").ValueKind);
            Assert.Equal(0, athlete.GetProperty("passedCheckpointCount").GetInt32());
            Assert.Equal(5, athlete.GetProperty("totalCheckpointCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, athlete.GetProperty("lastCheckpointId").ValueKind);
            Assert.Equal("start", athlete.GetProperty("nextCheckpointId").GetString());
        }

        await book.StartAsync(created.RunId);
        await book.SetBaseSpeedAsync(created.RunId, _a, 10);
        await AdvanceUntil(book, created.RunId, athlete => athlete.RegistrationId == _a && athlete.CourseKm >= 3.5);
        var running = book.SnapshotOf(created.RunId)!;
        var json = JsonSerializer.Serialize(running, Json);
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement.GetProperty("athletes").EnumerateArray()
            .Single(item => item.GetProperty("registrationId").GetGuid() == _a);
        Assert.Equal(JsonValueKind.Number, row.GetProperty("paceMinutesPerKm").ValueKind);
        Assert.False(row.GetProperty("paceMinutesPerKm").GetRawText().Contains(':'));
        Assert.Equal(row.GetProperty("splits").GetArrayLength(), row.GetProperty("passedCheckpointCount").GetInt32());
        Assert.True(document.RootElement.TryGetProperty("runId", out _));
        Assert.True(document.RootElement.TryGetProperty("checkpoints", out _));
        Assert.True(document.RootElement.TryGetProperty("ranking", out _));
    }

    [Fact]
    public async Task E04_Broadcaster_receives_snapshots_that_already_contain_progress_fields()
    {
        var broadcaster = new RecordingBroadcaster();
        var book = new SimulationSessionBook(
            new MutableFields(TenKmField()),
            new RecordingGateway(),
            broadcaster,
            new TestSimulationJournal());
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.AdvanceRunningAsync(1, CancellationToken.None);
        Assert.NotEmpty(broadcaster.Snapshots);
        Assert.All(broadcaster.Snapshots, snapshot =>
        {
            Assert.All(snapshot.Athletes, athlete =>
            {
                Assert.Equal(5, athlete.TotalCheckpointCount);
                Assert.True(athlete.ProgressPercentage >= 0);
            });
        });
        Assert.Empty(broadcaster.Replaced);
        Assert.Empty(broadcaster.Ended);
    }

    [Fact]
    public async Task E06_Same_seed_still_produces_the_same_course_km_and_splits()
    {
        var left = NewBook().Book;
        var right = NewBook().Book;
        var a = await left.CreateAsync(_eventId, _distanceId, null, 42);
        var b = await right.CreateAsync(_eventId, _distanceId, null, 42);
        await left.StartAsync(a.RunId);
        await right.StartAsync(b.RunId);
        await left.AdvanceRunningAsync(45, CancellationToken.None);
        await right.AdvanceRunningAsync(45, CancellationToken.None);
        var first = left.SnapshotOf(a.RunId)!;
        var second = right.SnapshotOf(b.RunId)!;
        for (var i = 0; i < first.Athletes.Count; i++)
        {
            Assert.Equal(first.Athletes[i].CourseKm, second.Athletes[i].CourseKm);
            Assert.Equal(first.Athletes[i].Splits.Select(split => split.CheckpointId),
                second.Athletes[i].Splits.Select(split => split.CheckpointId));
            Assert.Equal(first.Athletes[i].ProgressPercentage, second.Athletes[i].ProgressPercentage);
        }
    }

    [Fact]
    public async Task E09_Staff_remaining_km_is_still_distance_to_the_assigned_checkpoint()
    {
        var (book, _) = NewBook();
        var created = await book.CreateAsync(_eventId, _distanceId, null, 42);
        await book.StartAsync(created.RunId);
        await book.SetBaseSpeedAsync(created.RunId, _a, 40);
        await AdvanceUntil(book, created.RunId, athlete => athlete.RegistrationId == _a && athlete.CourseKm >= 3.5);
        var snapshot = book.SnapshotOf(created.RunId)!;
        var athlete = Athlete(snapshot, _a);
        var staff = StaffCheckpointProjection.Build(
            _eventId, "Race", _distanceId, snapshot.Title, snapshot.DistanceKm, snapshot.Polyline,
            snapshot.Checkpoints.Single(checkpoint => checkpoint.Id == "cp-5"), snapshot);

        var staffAthlete = staff.Athletes.Single(row => row.RegistrationId == _a);
        Assert.Equal(Math.Max(0, 5 - athlete.CourseKm), staffAthlete.RemainingKm, 9);
        Assert.NotEqual(athlete.RemainingKm, staffAthlete.RemainingKm);
        Assert.Equal(athlete.CourseKm, staffAthlete.CourseKm);
    }

    private static SimulationAthleteDto Athlete(SimulationSnapshotDto snapshot, Guid id)
        => snapshot.Athletes.Single(athlete => athlete.RegistrationId == id);

    private static void AssertFinite(SimulationAthleteDto athlete)
    {
        Assert.True(double.IsFinite(athlete.ProgressPercentage));
        Assert.True(double.IsFinite(athlete.RemainingKm));
        Assert.True(double.IsFinite(athlete.CourseKm));
        Assert.True(double.IsFinite(athlete.SpeedKmh));
        if (athlete.PaceMinutesPerKm is double pace)
        {
            Assert.True(double.IsFinite(pace));
        }
    }

    private static async Task AdvanceUntil(
        SimulationSessionBook book,
        Guid runId,
        Func<SimulationAthleteDto, bool> predicate)
    {
        for (var i = 0; i < 400; i++)
        {
            var snapshot = book.SnapshotOf(runId)!;
            if (snapshot.Athletes.Any(predicate))
            {
                return;
            }

            if (snapshot.Phase != "Running")
            {
                break;
            }

            await book.AdvanceRunningAsync(5, CancellationToken.None);
        }

        Assert.Fail("Athlete did not reach the expected progress in time.");
    }

    private static async Task AdvanceUntilFinished(SimulationSessionBook book, Guid runId)
    {
        for (var i = 0; i < 200; i++)
        {
            var snapshot = book.SnapshotOf(runId)!;
            if (snapshot.Phase == "Finished")
            {
                return;
            }

            await book.AdvanceRunningAsync(60, CancellationToken.None);
        }

        Assert.Fail("Run did not finish in time.");
    }

    private (SimulationSessionBook Book, MutableFields Fields) NewBook()
    {
        var fields = new MutableFields(TenKmField());
        var book = new SimulationSessionBook(fields, new RecordingGateway(), new NoopSimulationBroadcaster(), new TestSimulationJournal());
        return (book, fields);
    }

    private (SimulationSessionBook Book, MutableFields Fields, RecordingGateway Gateway) NewBookWithGateway()
    {
        var fields = new MutableFields(TenKmField());
        var gateway = new RecordingGateway();
        var book = new SimulationSessionBook(fields, gateway, new NoopSimulationBroadcaster(), new TestSimulationJournal());
        return (book, fields, gateway);
    }

    private SimulationField TenKmField()
        => new()
        {
            EventId = _eventId,
            DistanceId = _distanceId,
            Title = "10KM",
            DistanceKm = 10,
            Polyline = [new SimulationCoursePoint(10, 106), new SimulationCoursePoint(10.1, 106.1)],
            Checkpoints =
            [
                new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                new SimulationCourseCheckpoint("cp-2.7", "CP 2.7", 2.7, 10.02, 106.02, "cp"),
                new SimulationCourseCheckpoint("cp-5", "CP 5", 5, 10.05, 106.05, "cp"),
                new SimulationCourseCheckpoint("cp-7.5", "CP 7.5", 7.5, 10.07, 106.07, "cp"),
                new SimulationCourseCheckpoint("finish", "Finish", 10, 10.1, 106.1, "finish")
            ],
            Eligible =
            [
                new SimulationAthleteSeed(_a, "2001", "An", "chip-a"),
                new SimulationAthleteSeed(_b, "2002", "Ba", "chip-b")
            ]
        };

    private SimulationField StartFinishField()
        => new()
        {
            EventId = _eventId,
            DistanceId = _distanceId,
            Title = "50M",
            DistanceKm = 0.05,
            Polyline = [new SimulationCoursePoint(10, 106), new SimulationCoursePoint(10.1, 106.1)],
            Checkpoints =
            [
                new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                new SimulationCourseCheckpoint("finish", "Finish", 0.05, 10.1, 106.1, "finish")
            ],
            Eligible =
            [
                new SimulationAthleteSeed(_a, "2001", "An", "chip-a"),
                new SimulationAthleteSeed(_b, "2002", "Ba", "chip-b")
            ]
        };

    private SimulationField InvalidFinishField()
    {
        var field = TenKmField();
        return new SimulationField
        {
            EventId = field.EventId,
            DistanceId = field.DistanceId,
            Title = field.Title,
            DistanceKm = 10,
            CourseError = null,
            Polyline = field.Polyline,
            Checkpoints =
            [
                new SimulationCourseCheckpoint("start", "Start", 0, 10, 106, "start"),
                new SimulationCourseCheckpoint("finish", "Finish", 10.4, 10.1, 106.1, "finish")
            ],
            Eligible = field.Eligible
        };
    }

    private sealed class MutableFields(SimulationField next) : ISimulationFieldSource
    {
        public SimulationField Next { get; set; } = next;

        public Task<SimulationField> LoadAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult(Next);
    }

    private sealed class RecordingGateway : ISimulationCommitGateway
    {
        public Func<SimulationCommitCommand, Task<SimulationCommitBatch>>? Handler { get; set; }

        public Task<SimulationCommitBatch> CommitAsync(
            SimulationCommitCommand command,
            CancellationToken cancellationToken = default)
        {
            if (Handler is not null)
            {
                return Handler(command);
            }

            return Task.FromResult(new SimulationCommitBatch(true, null, command.Drafts.Select(draft =>
                new SimulationCommitItemResult(
                    draft.RegistrationId,
                    draft.Decision is null ? SimulationCommitOutcomes.CommittedThisRun : SimulationCommitOutcomes.CommittedThisRun,
                    null,
                    draft.Decision is null ? SimulationClockMath.RoundSeconds(draft.ElapsedSeconds) : null)).ToList()));
        }
    }

    private sealed class RecordingBroadcaster : ISimulationBroadcaster
    {
        public List<SimulationSnapshotDto> Snapshots { get; } = [];
        public List<SimulationRunReplacedDto> Replaced { get; } = [];
        public List<SimulationRunEndedDto> Ended { get; } = [];

        public Task PublishAsync(SimulationSnapshotDto snapshot, CancellationToken cancellationToken = default)
        {
            Snapshots.Add(snapshot);
            return Task.CompletedTask;
        }

        public Task PublishReplacedAsync(SimulationRunReplacedDto notice, CancellationToken cancellationToken = default)
        {
            Replaced.Add(notice);
            return Task.CompletedTask;
        }

        public Task PublishEndedAsync(SimulationRunEndedDto notice, CancellationToken cancellationToken = default)
        {
            Ended.Add(notice);
            return Task.CompletedTask;
        }
    }
}
