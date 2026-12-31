using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Application.Simulation;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Simulation;

public class SimulationCommitTests
{
    private readonly Guid _eventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private readonly Guid _distanceId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private readonly Guid _registrationId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private readonly DateTime _start = new(2026, 11, 7, 6, 30, 0, DateTimeKind.Utc);
    private readonly Guid _runId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");
    private readonly FakeHistory _history = new();

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(1.005, 1.01)]
    [InlineData(2.004, 2)]
    [InlineData(90.444, 90.44)]
    [InlineData(90.445, 90.45)]
    public void Result_seconds_round_to_hundredths_away_from_zero(double elapsed, double expected)
    {
        Assert.Equal((decimal)expected, ResultTime.RoundElapsed(elapsed));
        var finish = DateTime.SpecifyKind(_start.AddSeconds(expected), DateTimeKind.Utc);
        Assert.Equal((decimal)expected, ResultTime.RoundBetween(_start, finish));
    }

    [Fact]
    public void Domain_finish_does_not_set_started_at()
    {
        var registration = EventRegistration.Create(
            _eventId, _distanceId, Guid.NewGuid(),
            "Nguyen Van A", "a@raceday.vn", "0901111222",
            new DateOnly(1995, 1, 1), "Male", null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
        registration.MarkPaidPendingApproval();
        registration.Confirm("A0042");
        Assert.Null(registration.StartedAtUtc);

        Assert.True(registration.Finish(_start.AddSeconds(91), 91));
        Assert.Null(registration.StartedAtUtc);
        Assert.Equal(91, registration.ResultSeconds);
        Assert.Equal(RegistrationStatus.Finished, registration.Status);
        Assert.Equal(RaceStatus.Finished, registration.RaceStatus);
        Assert.False(registration.Finish(_start.AddSeconds(10), 10));
        Assert.Equal(91, registration.ResultSeconds);
    }

    [Fact]
    public void Official_start_uses_distance_clock_only_when_the_zone_is_set()
    {
        var clocks = new OfficialStartClocks(new DateOnly(2026, 11, 7), new TimeOnly(6, 30, 0), new TimeOnly(7, 0, 0));
        Assert.False(SimulationOfficialStartResolver.TryResolve(false, "UTC", clocks, out _, out var disabled));
        Assert.Equal("Giả lập đang tắt.", disabled);

        Assert.False(SimulationOfficialStartResolver.TryResolve(true, "  ", clocks, out _, out var missing));
        Assert.Equal(SimulationOfficialStartResolver.UnresolvedReason, missing);

        Assert.False(SimulationOfficialStartResolver.TryResolve(true, "Not/AZone", clocks, out _, out var invalid));
        Assert.Contains("StartTimeZone", invalid);

        Assert.False(SimulationOfficialStartResolver.TryResolve(
            true, "UTC", new OfficialStartClocks(new DateOnly(2026, 11, 7), null, null), out _, out var noClock));
        Assert.Contains("giờ xuất phát", noClock);

        Assert.True(SimulationOfficialStartResolver.TryResolve(true, "UTC", clocks, out var start, out _));
        Assert.Equal(new DateTime(2026, 11, 7, 6, 30, 0, DateTimeKind.Utc), start);

        // Name the zone the app uses. Searching the OS list for "UTC+7 without DST" finds nothing on Linux,
        // where Asia/Ho_Chi_Minh reports SupportsDaylightSavingTime because of its historical rules.
        Assert.True(SimulationOfficialStartResolver.TryResolve(true, RaceLocalTime.TimeZoneId, clocks, out var local, out _));
        Assert.Equal(new DateTime(2026, 11, 6, 23, 30, 0, DateTimeKind.Utc), local);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    [InlineData("1", false)]
    [InlineData(null, false)]
    public void Feature_flag_accepts_only_boolean_text(string? value, bool expected)
        => Assert.Equal(expected, SimulationFeatureFlag.IsEnabled(value));

    [Fact]
    public async Task Flag_off_or_missing_zone_writes_nothing()
    {
        var writer = new FakeAtomicWriter();
        var off = Committer(writer, enabled: false, zone: "UTC");
        var refused = await off.CommitAsync(Command(10));
        Assert.False(refused.Accepted);
        Assert.Equal(0, writer.Calls);

        var noZone = Committer(writer, enabled: true, zone: null);
        var blocked = await noZone.CommitAsync(Command(90.5));
        Assert.False(blocked.Accepted);
        Assert.Equal(SimulationOfficialStartResolver.UnresolvedReason, blocked.RefusalReason);
        Assert.Equal(0, writer.Calls);
    }

    [Fact]
    public async Task Permission_and_ineligible_rows_do_not_write()
    {
        var writer = new FakeAtomicWriter();
        var denied = Committer(writer, enabled: true, zone: "UTC", allow: false, admin: true);
        await Assert.ThrowsAsync<DomainException>(() => denied.CommitAsync(Command(10)));
        Assert.Equal(0, writer.Calls);

        var committer = Committer(writer, enabled: true, zone: "UTC");
        var already = new HashSet<Guid> { _registrationId };
        var repeated = await committer.CommitAsync(Command(10, already));
        Assert.Equal(SimulationCommitOutcomes.Unknown, repeated.Items[0].Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryMissingReason, repeated.Items[0].Reason);
        Assert.Single(already);
        Assert.Equal(0, writer.Calls);

        foreach (var row in new[]
                 {
                     Row(status: "Cancelled"),
                     Row(race: "DNS"),
                     Row(race: "DNF"),
                     Row(race: "DQ"),
                     Row(chip: _start),
                     Row(race: "Running"),
                     Row(hasStartScan: true),
                     Row(status: "Finished", race: "Finished", result: 10),
                     null
                 })
        {
            writer.Calls = 0;
            var query = new FakeQuery(row);
            var item = (await Committer(writer, query: query).CommitAsync(Command(10))).Items.Single();
            Assert.NotEqual(SimulationCommitOutcomes.CommittedThisRun, item.Outcome);
            Assert.Equal(0, writer.Calls);
        }
    }

    [Fact]
    public async Task Eligible_finish_stores_rounded_seconds_and_classifies_zero_rows()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var query = new FakeQuery(Row());
        var batch = await Committer(writer, query: query).CommitAsync(Command(90.5));
        Assert.True(batch.Accepted);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items[0].Outcome);
        Assert.Equal(90.5m, batch.Items[0].ResultSeconds);
        Assert.Equal(90.5m, writer.LastSeconds);
        Assert.Equal(DateTimeKind.Utc, writer.LastFinish!.Value.Kind);
        Assert.Equal(_eventId, writer.LastEventId);
        Assert.Equal(_distanceId, writer.LastDistanceId);
        Assert.Equal("A0042", writer.LastBib);
        Assert.Null(writer.StartedAtWasSet);

        writer.Rows = 0;
        query.Next = Row();
        var retry = await Committer(writer, query: query).CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Retryable, retry.Items[0].Outcome);

        writer.Rows = 0;
        query.Next = Row(status: "Finished", race: "Finished", result: 91);
        var elsewhere = await Committer(writer, query: query).CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.AlreadyRecordedElsewhere, elsewhere.Items[0].Outcome);
    }

    [Fact]
    public async Task Written_results_finish_the_distance_but_pending_retries_do_not()
    {
        var completion = new FakeCompletion();
        var writer = new FakeAtomicWriter { Rows = 0 };
        var query = new FakeQuery(Row());
        await Committer(writer, query: query, completion: completion).CommitAsync(Command(10));
        Assert.Empty(completion.Finished);

        writer.Rows = 1;
        await Committer(writer, query: query, completion: completion).CommitAsync(Command(10));
        Assert.Equal([(_eventId, _distanceId)], completion.Finished);

        completion.Error = new InvalidOperationException("db down");
        var batch = await Committer(writer, query: query, completion: completion).CommitAsync(Command(10));
        Assert.True(batch.Accepted);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items[0].Outcome);
    }

    [Fact]
    public async Task One_unresolved_runner_keeps_the_distance_running_until_the_retry_succeeds()
    {
        var other = Guid.NewGuid();
        var completion = new FakeCompletion();
        var writer = new FakeAtomicWriter();
        var query = new FakeQuery(Row());
        query.Rows[other] = Row(id: other);
        query.FailReads.Add(other);
        query.ReadError = new InvalidOperationException("db down");
        var command = Command(10) with
        {
            Drafts = [FinishDraft(_registrationId, 10, "A0042"), FinishDraft(other, 12, "A0042")]
        };

        var first = await Committer(writer, query: query, completion: completion).CommitAsync(command);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, first.Items[0].Outcome);
        Assert.Equal(SimulationCommitOutcomes.Retryable, first.Items[1].Outcome);
        Assert.Empty(completion.Finished);

        query.FailReads.Clear();
        await Committer(writer, query: query, completion: completion).CommitAsync(
            command with
            {
                Drafts = [FinishDraft(other, 12, "A0042")],
                AlreadyCommittedByThisRun = [_registrationId]
            });
        Assert.Equal([(_eventId, _distanceId)], completion.Finished);
    }

    [Fact]
    public async Task Finishing_the_distance_applies_a_decision_that_could_not_be_written_for_a_gun_only_runner()
    {
        var gun = GunOnlyRegistration();
        var decision = new SimulationStatusDraft(_runId, "DQ", "Chạy sai đường", Guid.NewGuid(), "cp-1", _start);
        var completion = new FakeCompletion();
        var command = Command(10) with
        {
            Drafts =
            [
                new SimulationFinishDraft(gun.Id, 10, "A0042", Decision: decision),
                FinishDraft(_registrationId, 12, "A0042")
            ],
            StartedRegistrationIds = [gun.Id, _registrationId]
        };
        Task<SimulationCommitBatch> CommitAsync() => Committer(new FakeAtomicWriter { Rows = 1 },
            statusWriter: new DomainDecisionWriter(gun), completion: completion).CommitAsync(command);

        var refused = await CommitAsync();
        Assert.Equal(SimulationCommitOutcomes.Skipped, refused.Items[0].Outcome);
        Assert.True(completion.LastEnd!.RanInSimulation!.SetEquals([gun.Id, _registrationId]));
        Assert.Equal((gun.Id, decision), (completion.LastEnd.SimulationDecisions!.Single().Key, completion.LastEnd.SimulationDecisions!.Single().Value));

        var change = gun.ChangeRaceStatus(RaceStatus.DQ, decision.Reason, decision.ActorId, DateTime.UtcNow, null);
        change.SetSimulationSource(_runId, "cp-1");
        completion.Closed = [new ClosedRunner(gun, change)];
        var applied = (await CommitAsync()).Items[0];
        Assert.Equal((SimulationCommitOutcomes.CommittedThisRun, (string?)null), (applied.Outcome, applied.Reason));
    }

    private sealed class FakeCompletion : IDistanceCompletion
    {
        public List<(Guid, Guid)> Finished { get; } = [];
        public Exception? Error { get; set; }
        public DistanceEnd? LastEnd { get; private set; }
        public IReadOnlyList<ClosedRunner> Closed { get; set; } = [];

        public Task<IReadOnlyList<ClosedRunner>> FinishAsync(
            Guid eventId, Guid distanceId, DistanceEnd? end = null, CancellationToken cancellationToken = default)
        {
            if (Error is not null) throw Error;
            Finished.Add((eventId, distanceId));
            LastEnd = end;
            return Task.FromResult(Closed);
        }
    }

    [Fact]
    public async Task Writer_failures_are_skipped_or_unknown_without_leaking_the_exception()
    {
        var logger = new CapturingLogger();
        var writer = new FakeAtomicWriter { Error = new DomainException("Chỉ VĐV confirmed mới finish được.") };
        var skipped = await Committer(writer, logger: logger).CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Skipped, skipped.Items[0].Outcome);
        Assert.Equal("Chỉ VĐV confirmed mới finish được.", skipped.Items[0].Reason);

        writer.Error = new InvalidOperationException("db connection 10.1.2.3");
        var unknown = await Committer(writer, logger: logger).CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Unknown, unknown.Items[0].Outcome);
        Assert.Equal("Không rõ đã ghi hay chưa. Hãy đọc lại đăng ký trước khi thử lại.", unknown.Items[0].Reason);
        Assert.DoesNotContain("10.1.2.3", unknown.Items[0].Reason);
        Assert.IsType<InvalidOperationException>(Assert.Single(logger.Errors));

        writer.Error = new OperationCanceledException();
        var cancelled = await Committer(writer, logger: logger).CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Unknown, cancelled.Items[0].Outcome);
    }

    [Fact]
    public async Task Changed_distance_or_bib_is_skipped_without_writing_the_new_values()
    {
        var other = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
        var movedDistance = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var writer = new FakeAtomicWriter { Rows = 0 };
        var query = new FakeQuery(Row());
        query.Rows[other] = Row(other);
        query.Sequences[_registrationId] = new Queue<SimulationRegistrationState?>(
        [
            Row(),
            Row() with { DistanceId = movedDistance }
        ]);
        query.Sequences[other] = new Queue<SimulationRegistrationState?>(
        [
            Row(other),
            Row(other) with { Bib = "Z9000" }
        ]);

        var batch = await Committer(writer, query: query).CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, 10, "A0042"), FinishDraft(other, 12, "A0042")],
            [],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(2, writer.Calls);
        Assert.Equal([_registrationId, other], writer.AttemptIds);
        Assert.All(writer.EventIds, id => Assert.Equal(_eventId, id));
        Assert.All(writer.DistanceIds, id => Assert.Equal(_distanceId, id));
        Assert.All(writer.Bibs, bib => Assert.Equal("A0042", bib));
        Assert.DoesNotContain(movedDistance, writer.DistanceIds);
        Assert.DoesNotContain("Z9000", writer.Bibs);
        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items[0].Outcome);
        Assert.Equal(SimulationResultCommitter.ChangedDistanceOrEventReason, batch.Items[0].Reason);
        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items[1].Outcome);
        Assert.Equal(SimulationResultCommitter.ChangedBibReason, batch.Items[1].Reason);
    }

    [Fact]
    public async Task Snapshot_bib_A0042_is_not_written_after_the_registration_changes_to_Z9000()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var query = new FakeQuery(Row() with { Bib = "Z9000" });
        var committer = Committer(writer, query: query);
        var command = new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, 10, "A0042")],
            [],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2);

        var first = await committer.CommitAsync(command);
        var second = await committer.CommitAsync(command);

        Assert.Equal(SimulationCommitOutcomes.Skipped, first.Items.Single().Outcome);
        Assert.Equal(SimulationResultCommitter.ChangedBibReason, first.Items.Single().Reason);
        Assert.Equal(SimulationCommitOutcomes.Skipped, second.Items.Single().Outcome);
        Assert.Equal(SimulationResultCommitter.ChangedBibReason, second.Items.Single().Reason);
        Assert.Equal(0, writer.Calls);
        Assert.DoesNotContain("Z9000", writer.Bibs);
    }

    [Fact]
    public async Task Read_failure_keeps_the_written_registration_off_the_next_writer_call()
    {
        var other = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
        var writer = new FakeAtomicWriter();
        var logger = new CapturingLogger();
        var query = new FakeQuery(Row());
        query.Rows[other] = Row(other);
        query.FailReads.Add(other);
        query.ReadError = new InvalidOperationException("connection reset to 10.9.8.7");
        var committer = Committer(writer, query: query, logger: logger);

        var first = await committer.CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, 10, "A0042"), FinishDraft(other, 12, "A0042")],
            [],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, first.Items[0].Outcome);
        Assert.Equal(_registrationId, first.Items[0].RegistrationId);
        Assert.Equal(SimulationCommitOutcomes.Retryable, first.Items[1].Outcome);
        Assert.Equal("Chưa ghi được. Có thể thử lại.", first.Items[1].Reason);
        Assert.DoesNotContain("10.9.8.7", first.Items[1].Reason);
        Assert.Equal([_registrationId], writer.AttemptIds);
        Assert.IsType<InvalidOperationException>(Assert.Single(logger.Errors));

        query.ReadError = null;
        var committed = first.Items
            .Where(item => item.Outcome == SimulationCommitOutcomes.CommittedThisRun)
            .Select(item => item.RegistrationId)
            .ToList();
        var second = await committer.CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(other, 12, "A0042")],
            committed,
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal([_registrationId, other], writer.AttemptIds);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, second.Items.Single().Outcome);
        Assert.Equal(other, second.Items.Single().RegistrationId);
    }

    [Fact]
    public async Task Unknown_write_is_reread_and_not_claimed_when_a_result_exists()
    {
        var writer = new FakeAtomicWriter { Error = new InvalidOperationException("timeout while committing") };
        var logger = new CapturingLogger();
        var query = new FakeQuery(Row());
        var committer = Committer(writer, query: query, logger: logger);

        var first = await committer.CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Unknown, first.Items[0].Outcome);
        Assert.DoesNotContain("timeout", first.Items[0].Reason ?? "");
        Assert.NotEmpty(logger.Errors);

        writer.Error = null;
        writer.Calls = 0;
        writer.AttemptIds.Clear();
        query.Rows[_registrationId] = Row(status: "Finished", race: "Finished", result: 91);
        var second = await committer.CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, 10, "A0042")],
            [],
            [_registrationId],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.Unknown, second.Items[0].Outcome);
        Assert.NotEqual(SimulationCommitOutcomes.CommittedThisRun, second.Items[0].Outcome);
        Assert.NotEqual(SimulationCommitOutcomes.AlreadyRecordedElsewhere, second.Items[0].Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryMissingReason, second.Items[0].Reason);
        Assert.Equal(0, writer.Calls);
        Assert.Empty(writer.AttemptIds);
    }

    [Fact]
    public async Task Unknown_stays_unknown_when_the_next_call_is_cancelled_before_reread()
    {
        var writer = new FakeAtomicWriter { Error = new InvalidOperationException("timeout while committing") };
        var query = new FakeQuery(Row());
        var committer = Committer(writer, query: query);

        var first = await committer.CommitAsync(Command(10));
        Assert.Equal(SimulationCommitOutcomes.Unknown, first.Items[0].Outcome);
        var readsAfterWrite = query.Reads;
        var writesAfterFirst = writer.Calls;

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var second = await committer.CommitAsync(
            new SimulationCommitCommand(
                _eventId,
                _distanceId,
                [FinishDraft(_registrationId, 10, "A0042")],
                [],
                [_registrationId],
                RunId: _runId,
                DistanceKm: 5,
                ExpectedCheckpointCount: 2),
            cancelled.Token);

        Assert.Equal(SimulationCommitOutcomes.Unknown, second.Items.Single().Outcome);
        Assert.NotEqual(SimulationCommitOutcomes.Retryable, second.Items.Single().Outcome);
        Assert.Equal(readsAfterWrite, query.Reads);
        Assert.Equal(writesAfterFirst, writer.Calls);

        query.Rows[_registrationId] = Row(status: "Finished", race: "Finished", result: 10);
        var third = await committer.CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, 10, "A0042")],
            [],
            [_registrationId],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.Unknown, third.Items.Single().Outcome);
        Assert.Equal(SimulationResultCommitter.HistoryMissingReason, third.Items.Single().Reason);
        Assert.NotEqual(SimulationCommitOutcomes.CommittedThisRun, third.Items.Single().Outcome);
        Assert.NotEqual(SimulationCommitOutcomes.AlreadyRecordedElsewhere, third.Items.Single().Outcome);
        Assert.Equal(writesAfterFirst, writer.Calls);
        Assert.DoesNotContain(writer.AttemptIds.Skip(writesAfterFirst), id => id == _registrationId);
    }

    [Fact]
    public async Task Gun_only_running_finish_is_committed_without_touching_start_fields()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var query = new FakeQuery(Row(race: "Running", gunStarted: _start));
        var batch = await Committer(writer, query: query).CommitAsync(Command(90.4));

        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items.Single().Outcome);
        Assert.Equal(90.4m, batch.Items.Single().ResultSeconds);
        Assert.Equal(1, writer.Calls);
        Assert.Null(writer.StartedAtWasSet);
    }

    [Fact]
    public async Task Start_scan_discovered_before_write_is_skipped_and_a_later_scan_is_not_overwritten()
    {
        var writer = new FakeAtomicWriter { Rows = 0 };
        var passages = new FakePassageWriter();
        var query = new FakeQuery(Row());
        query.Sequences[_registrationId] = new Queue<SimulationRegistrationState?>(
        [
            Row(hasStartScan: true),
            Row(hasStartScan: true)
        ]);

        var blocked = await Committer(writer, query: query, passages: passages).CommitAsync(
            new SimulationCommitCommand(
                _eventId,
                _distanceId,
                [FinishDraft(_registrationId, 10, "A0042", [new SimulationSplitDraft("cp", 8)])],
                [],
                RunId: _runId,
                DistanceKm: 5,
                ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.Skipped, blocked.Items.Single().Outcome);
        Assert.Equal(SimulationEligibility.RealStartScanBlockedMessage, blocked.Items.Single().Reason);
        Assert.Equal(0, writer.Calls);
        Assert.Equal(0, passages.Calls);

        query.Sequences[_registrationId] = new Queue<SimulationRegistrationState?>(
        [
            Row(),
            Row(hasStartScan: true)
        ]);
        var raced = await Committer(writer, query: query, passages: passages).CommitAsync(
            new SimulationCommitCommand(
                _eventId,
                _distanceId,
                [FinishDraft(_registrationId, 12, "A0042", [new SimulationSplitDraft("cp", 9)])],
                [],
                RunId: _runId,
                DistanceKm: 5,
                ExpectedCheckpointCount: 2));

        Assert.Equal(1, writer.Calls);
        Assert.Equal(SimulationCommitOutcomes.Skipped, raced.Items.Single().Outcome);
        Assert.Equal(SimulationEligibility.RealStartScanBlockedMessage, raced.Items.Single().Reason);
        Assert.Equal(0, passages.Calls);
    }

    [Fact]
    public async Task Mixed_drafts_commit_the_eligible_finish_and_skip_the_rest()
    {
        var other = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
        var cancelled = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa3");
        var writer = new FakeAtomicWriter { Rows = 1 };
        var query = new FakeQuery(Row(race: "Running", gunStarted: _start));
        query.Rows[other] = Row(other, chip: _start);
        query.Rows[cancelled] = Row(cancelled, status: "Cancelled");

        var batch = await Committer(writer, query: query).CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [
                FinishDraft(_registrationId, 10, "A0042"),
                FinishDraft(other, 11, "A0042"),
                FinishDraft(cancelled, 12, "A0042")
            ],
            [],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items[0].Outcome);
        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items[1].Outcome);
        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items[2].Outcome);
        Assert.Equal([_registrationId], writer.AttemptIds);
    }

    [Fact]
    public async Task Published_leaderboard_refuses_the_batch_and_writes_no_passage()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var passages = new FakePassageWriter();
        var publication = new FakePublication(EventDistance.ResultsLockedMessage("5K"));
        var status = new DomainDecisionWriter(GunOnlyRegistration());

        var batch = await Committer(writer, passages: passages, publication: publication, statusWriter: status)
            .CommitAsync(new SimulationCommitCommand(
                _eventId,
                _distanceId,
                [
                    new SimulationFinishDraft(
                        _registrationId,
                        10,
                        "A0042",
                        [new SimulationSplitDraft("finish", 10)],
                        new SimulationStatusDraft(Guid.NewGuid(), "DNF", "Stopped", Guid.NewGuid(), "cp", _start))
                ],
                [],
                RunId: _runId,
                DistanceKm: 5,
                ExpectedCheckpointCount: 2));

        Assert.False(batch.Accepted);
        Assert.Equal(EventDistance.ResultsLockedMessage("5K"), batch.RefusalReason);
        Assert.Empty(batch.Items);
        Assert.Equal(0, writer.Calls);
        Assert.Equal(0, passages.Calls);
        Assert.Equal(0, status.Calls);
    }

    [Fact]
    public async Task Publish_between_check_and_update_skips_without_a_new_passage()
    {
        var writer = new FakeAtomicWriter { Rows = 0 };
        var passages = new FakePassageWriter();
        var publication = new FakePublication { LockFromCall = 2 };
        var query = new FakeQuery(Row());

        var batch = await Committer(writer, query: query, passages: passages, publication: publication).CommitAsync(
            new SimulationCommitCommand(
                _eventId,
                _distanceId,
                [FinishDraft(_registrationId, 10, "A0042", [new SimulationSplitDraft("finish", 10)])],
                [],
                RunId: _runId,
                DistanceKm: 5,
                ExpectedCheckpointCount: 2));

        Assert.True(batch.Accepted);
        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items.Single().Outcome);
        Assert.Equal(EventDistance.ResultsLockedMessage("5K"), batch.Items.Single().Reason);
        Assert.Equal(1, writer.Calls);
        Assert.Equal(0, passages.Calls);
    }

    [Fact]
    public async Task Publication_of_another_distance_does_not_block_this_commit()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var otherDistance = Guid.Parse("33333333-3333-3333-3333-333333333333");
        var publication = new FakePublication { LockedDistanceId = otherDistance };
        var batch = await Committer(writer, publication: publication).CommitAsync(Command(10));

        Assert.True(batch.Accepted);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items.Single().Outcome);
        Assert.Equal(1, writer.Calls);
        Assert.Equal(_distanceId, publication.LastDistanceId);
    }

    [Fact]
    public async Task Gun_only_race_decision_does_not_overwrite_status_or_stop_another_finish()
    {
        var other = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
        var gun = GunOnlyRegistration();
        var gunAt = gun.StartedAtUtc;
        var writer = new FakeAtomicWriter { Rows = 1 };
        var status = new DomainDecisionWriter(gun);
        var query = new FakeQuery(Row(other));
        query.Rows[_registrationId] = Row(race: "Running", gunStarted: gunAt);

        var batch = await Committer(writer, query: query, statusWriter: status).CommitAsync(new SimulationCommitCommand(
            _eventId,
            _distanceId,
            [
                new SimulationFinishDraft(
                    _registrationId,
                    10,
                    "A0042",
                    Decision: new SimulationStatusDraft(Guid.NewGuid(), "DNS", "Không xuất phát", Guid.NewGuid(), "cp-1", _start)),
                FinishDraft(other, 12, "A0042")
            ],
            [],
            RunId: _runId,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2));

        Assert.Equal(SimulationCommitOutcomes.Skipped, batch.Items[0].Outcome);
        Assert.Equal(EventRegistration.SimulationDecisionBlockedMessage, batch.Items[0].Reason);
        Assert.Equal(RaceStatus.Running, gun.RaceStatus);
        Assert.Equal(gunAt, gun.StartedAtUtc);
        Assert.Null(gun.StartChipAtUtc);
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, batch.Items[1].Outcome);
        Assert.Equal([other], writer.AttemptIds);
    }

    [Fact]
    public async Task Retry_of_an_already_stored_finish_does_not_write_again()
    {
        var writer = new FakeAtomicWriter { Rows = 1 };
        var query = new FakeQuery(Row(status: "Finished", race: "Finished", result: 91, gunStarted: _start));
        var batch = await Committer(writer, query: query).CommitAsync(Command(91));

        Assert.Equal(SimulationCommitOutcomes.AlreadyRecordedElsewhere, batch.Items.Single().Outcome);
        Assert.Equal(0, writer.Calls);

        _history.SeedActive(_runId, _registrationId, 91, _start);
        var again = await Committer(writer, query: query).CommitAsync(Command(91, [_registrationId]));
        Assert.Equal(SimulationCommitOutcomes.CommittedThisRun, again.Items.Single().Outcome);
        Assert.Equal(0, writer.Calls);
    }

    private static EventRegistration GunOnlyRegistration()
    {
        var registration = EventRegistration.Create(
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Guid.NewGuid(),
            "Nguyen Van A", "a@raceday.vn", "0901111222",
            new DateOnly(1995, 1, 1), "Male", null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
        registration.Confirm("A0042");
        Assert.True(registration.CheckIn(Guid.NewGuid(), DateTime.UtcNow));
        Assert.True(registration.ConfirmKitCollected(Guid.NewGuid(), DateTime.UtcNow));
        Assert.True(registration.MarkGunStart(DateTime.UtcNow));
        return registration;
    }

    private SimulationResultCommitter Committer(
        FakeAtomicWriter writer,
        bool enabled = true,
        string? zone = "UTC",
        bool allow = true,
        bool admin = false,
        FakeQuery? query = null,
        CapturingLogger? logger = null,
        FakePassageWriter? passages = null,
        ISimulationResultsPublicationQuery? publication = null,
        ISimulationStatusWriter? statusWriter = null,
        FakeHistory? history = null,
        IDistanceCompletion? completion = null)
        => new(
            new FakeGate(enabled, zone),
            new FakeStart(_start),
            query ?? new FakeQuery(Row()),
            writer,
            history ?? _history,
            new FakeUser(Guid.NewGuid(), admin),
            new FakeAccess(allow),
            logger ?? new CapturingLogger(),
            publication ?? new FakePublication(),
            statusWriter,
            completion);

    private SimulationCommitCommand Command(double elapsed, IReadOnlyCollection<Guid>? already = null)
        => new(
            _eventId,
            _distanceId,
            [FinishDraft(_registrationId, elapsed, "A0042")],
            already ?? [],
            RunId: _runId,
            Seed: 7,
            DistanceKm: 5,
            ExpectedCheckpointCount: 2);

    private static SimulationFinishDraft FinishDraft(Guid registrationId, double elapsed, string bib, IReadOnlyList<SimulationSplitDraft>? splits = null)
        => new(registrationId, elapsed, bib, splits, RunnerName: "An", FinishSimMicroseconds: (long)(elapsed * 1_000_000));

    private SimulationRegistrationState Row(
        Guid? id = null,
        string status = "Confirmed",
        string race = "NotStarted",
        DateTime? gunStarted = null,
        long? result = null,
        DateTime? chip = null,
        bool hasStartScan = false)
        => new(
            id ?? _registrationId,
            _eventId,
            _distanceId,
            "A0042",
            "An",
            status,
            race,
            gunStarted,
            result is null ? null : _start,
            result,
            chip,
            hasStartScan);

    private sealed class FakePublication(string? reason = null) : ISimulationResultsPublicationQuery
    {
        public string? Reason { get; set; } = reason;
        public int Calls { get; private set; }
        public int LockFromCall { get; init; }
        public Guid? LockedDistanceId { get; init; }
        public Guid? LastDistanceId { get; private set; }

        public Task<string?> PublishedLockReasonAsync(
            Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastDistanceId = distanceId;
            if (LockedDistanceId is Guid locked)
            {
                return Task.FromResult(locked == distanceId ? EventDistance.ResultsLockedMessage("5K") : null);
            }

            if (LockFromCall > 0 && Calls >= LockFromCall)
            {
                return Task.FromResult<string?>(EventDistance.ResultsLockedMessage("5K"));
            }

            return Task.FromResult(Reason);
        }
    }

    private sealed class DomainDecisionWriter(EventRegistration registration) : ISimulationStatusWriter
    {
        public int Calls { get; private set; }

        public Task<SimulationCommitItemResult> WriteAsync(
            Guid eventId, Guid distanceId, SimulationFinishDraft draft, CancellationToken cancellationToken = default)
        {
            Calls++;
            var decision = draft.Decision ?? throw new DomainException("Thiếu quyết định.");
            var target = Enum.Parse<RaceStatus>(decision.Status);
            registration.ApplySimulationDecision(
                target, decision.Reason, decision.ActorId, decision.ChangedAtUtc, decision.RunId, decision.CheckpointId);
            return Task.FromResult(new SimulationCommitItemResult(
                draft.RegistrationId, SimulationCommitOutcomes.CommittedThisRun, null, null));
        }
    }

    private sealed class FakeGate(bool enabled, string? zone) : ISimulationDemoGate
    {
        public bool Enabled => enabled;
        public string? StartTimeZone => zone;
    }

    private sealed class FakeStart(DateTime start) : ISimulationOfficialStartSource
    {
        public Task<OfficialStartClocks?> GetClocksAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<OfficialStartClocks?>(new OfficialStartClocks(
                DateOnly.FromDateTime(start), TimeOnly.FromDateTime(start), null));
    }

    private sealed class FakeQuery : ISimulationCandidateQuery
    {
        public FakeQuery(SimulationRegistrationState? row)
        {
            if (row is not null)
            {
                Rows[row.RegistrationId] = row;
            }
        }

        public Dictionary<Guid, SimulationRegistrationState?> Rows { get; } = new();
        public SimulationRegistrationState? Next { get; set; }
        public HashSet<Guid> FailReads { get; } = [];
        public Exception? ReadError { get; set; }
        public Dictionary<Guid, Queue<SimulationRegistrationState?>> Sequences { get; } = new();
        public int Reads { get; private set; }

        public Task<IReadOnlyList<SimulationRegistrationState>> ListEligibleAsync(
            Guid eventId, Guid distanceId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<SimulationRegistrationState>>([]);

        public Task<SimulationRegistrationState?> GetAsync(Guid registrationId, CancellationToken cancellationToken = default)
        {
            Reads++;
            if (ReadError is not null && FailReads.Contains(registrationId))
            {
                throw ReadError;
            }

            if (Sequences.TryGetValue(registrationId, out var scripted) && scripted.Count > 0)
            {
                return Task.FromResult(scripted.Dequeue());
            }

            if (Next is not null || (Rows.TryGetValue(registrationId, out var current) && current is null))
            {
                var value = Next;
                Next = null;
                if (value is not null || !Rows.ContainsKey(registrationId))
                {
                    return Task.FromResult(value);
                }
            }

            Rows.TryGetValue(registrationId, out var row);
            return Task.FromResult(row);
        }
    }

    private sealed class FakePassageWriter : ISimulationPassageWriter
    {
        public int Calls { get; private set; }
        public List<IReadOnlyList<SimulationSplitDraft>> Splits { get; } = [];

        public Task WriteAsync(
            Guid registrationId,
            Guid eventId,
            Guid distanceId,
            DateTime startUtc,
            IReadOnlyList<SimulationSplitDraft> splits,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            Splits.Add(splits);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeAtomicWriter : ISimulationAtomicFinishWriter
    {
        public int Calls { get; set; }
        public int Rows { get; set; } = 1;
        public Exception? Error { get; set; }
        public List<Guid> AttemptIds { get; } = [];
        public List<Guid> EventIds { get; } = [];
        public List<Guid> DistanceIds { get; } = [];
        public List<string> Bibs { get; } = [];
        public decimal? LastSeconds { get; private set; }
        public DateTime? LastFinish { get; private set; }
        public Guid? LastEventId { get; private set; }
        public Guid? LastDistanceId { get; private set; }
        public string? LastBib { get; private set; }
        public bool? StartedAtWasSet => null;

        public Task<int> CommitAsync(
            SimulationAtomicFinishRequest request,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            AttemptIds.Add(request.RegistrationId);
            EventIds.Add(request.EventId);
            DistanceIds.Add(request.DistanceId);
            Bibs.Add(request.Bib);
            LastEventId = request.EventId;
            LastDistanceId = request.DistanceId;
            LastBib = request.Bib;
            if (Error is not null)
            {
                throw Error;
            }

            LastFinish = request.FinishedAtUtc;
            LastSeconds = request.ResultSeconds;
            return Task.FromResult(Rows);
        }
    }

    private sealed class FakeHistory : ISimulationHistoryLookup
    {
        private readonly Dictionary<(Guid RunId, Guid RegistrationId), SimulationHistorySnapshot> _rows = [];
        public Exception? Error { get; set; }

        public void SeedActive(Guid runId, Guid registrationId, long seconds, DateTime finishedAtUtc)
            => Seed(runId, registrationId, RaceDay.Modules.Event.Domain.Simulation.SimulationRunResultStatus.Active, seconds, finishedAtUtc);

        public void Seed(
            Guid runId,
            Guid registrationId,
            RaceDay.Modules.Event.Domain.Simulation.SimulationRunResultStatus status,
            long seconds,
            DateTime finishedAtUtc)
            => _rows[(runId, registrationId)] = new SimulationHistorySnapshot(
                Guid.NewGuid(), runId, registrationId, status, seconds, finishedAtUtc);

        public Task<SimulationHistorySnapshot?> FindAsync(
            Guid runId, Guid registrationId, CancellationToken cancellationToken = default)
        {
            if (Error is not null)
            {
                throw Error;
            }

            _rows.TryGetValue((runId, registrationId), out var row);
            return Task.FromResult(row);
        }

        public Task<SimulationHistorySnapshot?> FindActiveAsync(
            Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult(_rows.Values.FirstOrDefault(row =>
                row.RegistrationId == registrationId
                && row.Status == RaceDay.Modules.Event.Domain.Simulation.SimulationRunResultStatus.Active));
    }

    private sealed class CapturingLogger : ILogger<SimulationResultCommitter>
    {
        public List<Exception> Errors { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => Empty.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (exception is not null)
            {
                Errors.Add(exception);
            }
        }

        private sealed class Empty : IDisposable
        {
            public static readonly Empty Instance = new();
            public void Dispose()
            {
            }
        }
    }

    private sealed class FakeUser(Guid id, bool admin) : ICurrentUserAccessor
    {
        public Guid? UserId => id;
        public bool IsInRole(string role) => admin && role == "Admin";
    }

    private sealed class FakeAccess(bool allow) : IEventSosOpsAccessQuery
    {
        public Task<bool> CanManageSosAsync(Guid eventId, Guid userId, CancellationToken cancellationToken = default)
            => Task.FromResult(allow);
    }
}
