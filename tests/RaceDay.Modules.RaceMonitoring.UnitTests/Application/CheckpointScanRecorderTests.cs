using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.CheckpointScans;
using RaceDay.Modules.RaceMonitoring.Application.RaceEventLogs;
using RaceDay.Modules.RaceMonitoring.Application.CutoffWarnings;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

[Trait("Workflow", "WF-02")]
[Trait("Feature", "MF-07")]
public class CheckpointScanRecorderTests
{
    [Fact]
    public async Task Accepted_Scan_Persists_Log_Then_Publishes()
    {
        var harness = Harness();
        var order = new List<string>();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                order.Add("save");
                return 1;
            });
        harness.Publisher.When(publisher => publisher.Publish(Arg.Any<RaceEventLogNotification>()))
            .Do(_ => order.Add("publish"));

        var result = await harness.Recorder.RecordAsync(Sample(ScanMethod.Manual), CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.AcceptedOutcome, result.Outcome);
        Assert.Equal(new[] { "save", "publish" }, order);
        harness.Scans.Received(1).Add(Arg.Is<CheckpointScan>(scan => scan.ScanMethod == ScanMethod.Manual));
        harness.Logs.Received(1).Add(Arg.Is<RaceEventLog>(log =>
            log.EventType == RaceEventLogType.RunnerCheckpointPassed
            && log.BibNumber == "1024"
            && log.SourceType == RaceEventLogSource.CheckpointScan
            && log.OccurredAtUtc < log.RecordedAtUtc));
    }

    [Fact]
    public async Task Accepted_Scan_Carries_Checkpoint_And_Runner_Names()
    {
        var harness = Harness();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        RaceEventLog? stored = null;
        harness.Logs.When(logs => logs.Add(Arg.Any<RaceEventLog>()))
            .Do(call => stored = call.Arg<RaceEventLog>());
        RaceEventLogNotification? published = null;
        harness.Publisher.When(publisher => publisher.Publish(Arg.Any<RaceEventLogNotification>()))
            .Do(call => published = call.Arg<RaceEventLogNotification>());

        await harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None);

        Assert.NotNull(stored);
        var metadata = RaceEventLogMapper.ReadMetadata(stored!.Metadata);
        Assert.Equal("RFID", metadata.ScanMethod);
        Assert.Equal("Checkpoint 1 (KM 5)", metadata.CheckpointName);
        Assert.Equal("Nguyễn Văn A", metadata.RunnerName);
        Assert.NotNull(published);
        Assert.Equal("Checkpoint 1 (KM 5)", published!.CheckpointName);
        Assert.Equal("Nguyễn Văn A", published.RunnerName);
        Assert.Equal("RFID", published.ScanMethod);
    }

    [Fact]
    public async Task Rfid_Uses_The_Same_Path_As_Manual()
    {
        var harness = Harness();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        await harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None);

        harness.Scans.Received(1).Add(Arg.Is<CheckpointScan>(scan => scan.ScanMethod == ScanMethod.RFID));
        harness.Publisher.Received(1).Publish(Arg.Any<RaceEventLogNotification>());
    }

    [Fact]
    public async Task Second_Pass_Of_The_Same_Checkpoint_Is_Another_Scan()
    {
        var harness = Harness();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var first = Sample(ScanMethod.Manual);
        var second = first with { ScanId = Guid.NewGuid(), ScannedAtUtc = first.ScannedAtUtc.AddMinutes(20) };

        await harness.Recorder.RecordAsync(first, CancellationToken.None);
        await harness.Recorder.RecordAsync(second, CancellationToken.None);

        harness.Scans.Received(2).Add(Arg.Any<CheckpointScan>());
        harness.Logs.Received(2).Add(Arg.Any<RaceEventLog>());
    }

    [Fact]
    public async Task Duplicate_Scan_Id_Does_Not_Publish()
    {
        var harness = Harness();
        var scan = Sample(ScanMethod.Manual);
        harness.Scans.GetByIdAsync(scan.ScanId, Arg.Any<CancellationToken>())
            .Returns(CheckpointScan.Create(scan.RegistrationId, scan.CheckpointId, scan.ScanMethod, scan.ScannedAtUtc, scan.ScanId));

        var result = await harness.Recorder.RecordAsync(scan, CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.DuplicateOutcome, result.Outcome);
        harness.Scans.DidNotReceive().Add(Arg.Any<CheckpointScan>());
        await harness.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        harness.Publisher.DidNotReceive().Publish(Arg.Any<RaceEventLogNotification>());
    }

    [Fact]
    public async Task Concurrent_Unique_Conflict_Does_Not_Publish()
    {
        var harness = Harness();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(0);

        var result = await harness.Recorder.RecordAsync(Sample(ScanMethod.Manual), CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.DuplicateOutcome, result.Outcome);
        harness.Publisher.DidNotReceive().Publish(Arg.Any<RaceEventLogNotification>());
    }

    [Fact]
    public async Task Sse_Failure_Keeps_The_Accepted_Result()
    {
        var harness = Harness();
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        harness.Publisher.When(publisher => publisher.Publish(Arg.Any<RaceEventLogNotification>()))
            .Do(_ => throw new InvalidOperationException("sse down"));

        var result = await harness.Recorder.RecordAsync(Sample(ScanMethod.Manual), CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.AcceptedOutcome, result.Outcome);
    }

    [Fact]
    public async Task Rejected_Registration_Does_Not_Persist()
    {
        var harness = Harness(status: "PendingApproval");

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            harness.Recorder.RecordAsync(Sample(ScanMethod.Manual), CancellationToken.None));

        Assert.Equal("Chỉ VĐV confirmed hoặc finished mới ghi nhận qua checkpoint.", ex.Message);
        harness.Scans.DidNotReceive().Add(Arg.Any<CheckpointScan>());
        await harness.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Checkpoint_On_Another_Distance_Does_Not_Persist()
    {
        var harness = Harness(checkpointDistanceId: Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None));

        Assert.Equal("Checkpoint không thuộc cự ly của VĐV.", ex.Message);
        harness.Logs.DidNotReceive().Add(Arg.Any<RaceEventLog>());
    }

    private static CheckpointScanRecord Sample(ScanMethod scanMethod) => new(
        Guid.NewGuid(),
        EventId,
        RegistrationId,
        CheckpointId,
        scanMethod,
        new DateTime(2026, 10, 27, 5, 18, 35, DateTimeKind.Utc));

    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid RegistrationId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid CheckpointId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid DistanceId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Theory]
    [InlineData("Start", 1)]
    [InlineData("start", 1)]
    [InlineData("Water", 0)]
    [InlineData(null, 0)]
    public async Task Start_checkpoint_scan_records_the_runner_chip_start(string? checkpointType, int expectedCalls)
    {
        var chipStarts = Substitute.For<IRegistrationChipStartRecorder>();
        var harness = Harness(checkpointType: checkpointType, chipStartRecorder: chipStarts);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var scan = Sample(ScanMethod.RFID);

        var result = await harness.Recorder.RecordAsync(scan, CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.AcceptedOutcome, result.Outcome);
        await chipStarts.Received(expectedCalls)
            .RecordAsync(RegistrationId, EventId, scan.ScannedAtUtc, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Chip_start_failure_does_not_fail_the_saved_scan()
    {
        var chipStarts = Substitute.For<IRegistrationChipStartRecorder>();
        chipStarts.RecordAsync(default, default, default, default)
            .ReturnsForAnyArgs<Task<bool>>(_ => throw new InvalidOperationException("db down"));
        var harness = Harness(checkpointType: "Start", chipStartRecorder: chipStarts);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);

        var result = await harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.AcceptedOutcome, result.Outcome);
    }

    [Theory]
    [InlineData("Finish", 1)]
    [InlineData("finish", 1)]
    [InlineData("Start", 1)] // A delayed start also reconciles an already saved finish.
    [InlineData("Water", 0)]
    public async Task Timing_checkpoint_reconciles_result_from_saved_timestamps(string type, int calls)
    {
        var finishes = Substitute.For<IRegistrationChipFinishRecorder>();
        var harness = Harness(checkpointType: type, chipFinishRecorder: finishes);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var start = Sample(ScanMethod.RFID).ScannedAtUtc;
        var finish = start.AddHours(1);
        harness.Scans.GetFirstPassageAtAsync(RegistrationId, Arg.Any<IReadOnlyCollection<Guid>>(), null,
            Arg.Any<CancellationToken>()).Returns(start);
        harness.Scans.GetFirstPassageAtAsync(RegistrationId, Arg.Any<IReadOnlyCollection<Guid>>(), start,
            Arg.Any<CancellationToken>()).Returns(finish);

        await harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None);

        await finishes.Received(calls).RecordAsync(RegistrationId, EventId, start, finish, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_after_result_write_failure_repairs_without_duplicate_logs()
    {
        var finishes = Substitute.For<IRegistrationChipFinishRecorder>();
        var harness = Harness(checkpointType: "Finish", chipFinishRecorder: finishes);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var scan = Sample(ScanMethod.RFID);
        var start = scan.ScannedAtUtc.AddHours(-1);
        harness.Scans.GetFirstPassageAtAsync(RegistrationId, Arg.Any<IReadOnlyCollection<Guid>>(), null,
            Arg.Any<CancellationToken>()).Returns(start);
        harness.Scans.GetFirstPassageAtAsync(RegistrationId, Arg.Any<IReadOnlyCollection<Guid>>(), start,
            Arg.Any<CancellationToken>()).Returns(scan.ScannedAtUtc);
        finishes.RecordAsync(RegistrationId, EventId, start, scan.ScannedAtUtc, Arg.Any<CancellationToken>())
            .Returns(_ => throw new InvalidOperationException("temporary write failure"), _ => true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => harness.Recorder.RecordAsync(scan, CancellationToken.None));
        harness.Scans.GetByIdAsync(scan.ScanId, Arg.Any<CancellationToken>()).Returns(
            CheckpointScan.Create(RegistrationId, CheckpointId, ScanMethod.RFID, scan.ScannedAtUtc, scan.ScanId));
        var retry = await harness.Recorder.RecordAsync(scan, CancellationToken.None);

        Assert.Equal(CheckpointScanRecorder.DuplicateOutcome, retry.Outcome);
        harness.Scans.Received(1).Add(Arg.Any<CheckpointScan>());
        harness.Logs.Received(1).Add(Arg.Any<RaceEventLog>());
        await finishes.Received(2).RecordAsync(RegistrationId, EventId, start, scan.ScannedAtUtc, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Start_without_saved_finish_does_not_finalize_result()
    {
        var finishes = Substitute.For<IRegistrationChipFinishRecorder>();
        var harness = Harness(checkpointType: "Start", chipFinishRecorder: finishes);
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        await harness.Recorder.RecordAsync(Sample(ScanMethod.RFID), CancellationToken.None);
        await finishes.DidNotReceiveWithAnyArgs().RecordAsync(default, default, default, default, default);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Three_scans_only_finalize_when_start_and_finish_are_saved(bool finishUploadedFirst)
    {
        var finishes = Substitute.For<IRegistrationChipFinishRecorder>();
        var harness = Harness(chipFinishRecorder: finishes, chipStartRecorder: Substitute.For<IRegistrationChipStartRecorder>());
        var startId = Guid.NewGuid();
        var finishId = Guid.NewGuid();
        var otherDistanceFinishId = Guid.NewGuid();
        var course = new[]
        {
            new EventCheckpointInfo(startId, EventId, DistanceId, "Start", Type: "Start"),
            new EventCheckpointInfo(CheckpointId, EventId, DistanceId, "Water", Type: "Water"),
            new EventCheckpointInfo(finishId, EventId, DistanceId, "Finish", Type: "Finish"),
            new EventCheckpointInfo(otherDistanceFinishId, EventId, Guid.NewGuid(), "Other finish", Type: "Finish"),
        };
        foreach (var checkpoint in course)
            harness.Checkpoints.GetAsync(checkpoint.CheckpointId, Arg.Any<CancellationToken>()).Returns(checkpoint);
        harness.Checkpoints.ListByEventAsync(EventId, Arg.Any<CancellationToken>()).Returns(course);

        var saved = new List<CheckpointScan>();
        harness.Scans.When(repository => repository.Add(Arg.Any<CheckpointScan>()))
            .Do(call => saved.Add(call.Arg<CheckpointScan>()));
        harness.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        harness.Scans.GetFirstPassageAtAsync(RegistrationId, Arg.Any<IReadOnlyCollection<Guid>>(),
            Arg.Any<DateTime?>(), Arg.Any<CancellationToken>()).Returns(call =>
                saved.Where(scan => call.ArgAt<IReadOnlyCollection<Guid>>(1).Contains(scan.CheckpointId)
                        && (!call.ArgAt<DateTime?>(2).HasValue || scan.ScannedAtUtc >= call.ArgAt<DateTime?>(2)))
                    .Select(scan => (DateTime?)scan.ScannedAtUtc).Min());

        var start = Sample(ScanMethod.RFID) with { CheckpointId = startId };
        var middle = Sample(ScanMethod.RFID) with { ScannedAtUtc = start.ScannedAtUtc.AddMinutes(30) };
        var finish = Sample(ScanMethod.RFID) with { CheckpointId = finishId, ScannedAtUtc = start.ScannedAtUtc.AddHours(1) };
        // A scan at another distance must not be selected as this runner's finish.
        saved.Add(CheckpointScan.Create(RegistrationId, otherDistanceFinishId, ScanMethod.RFID, start.ScannedAtUtc.AddSeconds(1)));

        await harness.Recorder.RecordAsync(finishUploadedFirst ? finish : start, default);
        await harness.Recorder.RecordAsync(middle, default);
        await finishes.DidNotReceive().RecordAsync(RegistrationId, EventId, start.ScannedAtUtc, finish.ScannedAtUtc, default);
        await harness.Recorder.RecordAsync(finishUploadedFirst ? start : finish, default);

        await finishes.Received(1).RecordAsync(RegistrationId, EventId, start.ScannedAtUtc, finish.ScannedAtUtc, default);
        harness.Logs.Received(3).Add(Arg.Any<RaceEventLog>());
        harness.Publisher.Received(3).Publish(Arg.Any<RaceEventLogNotification>());
    }

    private static HarnessState Harness(string status = "Confirmed", Guid? checkpointDistanceId = null,
        string? checkpointType = null, IRegistrationChipStartRecorder? chipStartRecorder = null,
        IRegistrationChipFinishRecorder? chipFinishRecorder = null)
    {
        var registrations = Substitute.For<IEventRegistrationRaceQuery>();
        registrations.GetByIdAsync(RegistrationId, Arg.Any<CancellationToken>())
            .Returns(new EventRegistrationRaceInfo(RegistrationId, EventId, DistanceId, "1024", status, "Nguyễn Văn A"));
        var checkpoints = Substitute.For<IEventCheckpointQuery>();
        checkpoints.GetAsync(CheckpointId, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(CheckpointId, EventId, checkpointDistanceId ?? DistanceId, "Checkpoint 1 (KM 5)",
                Type: checkpointType));
        checkpoints.ListByEventAsync(EventId, Arg.Any<CancellationToken>()).Returns(new[]
        {
            new EventCheckpointInfo(Guid.NewGuid(), EventId, DistanceId, "Start", Type: "Start"),
            new EventCheckpointInfo(Guid.NewGuid(), EventId, DistanceId, "Finish", Type: "Finish"),
        });
        var scans = Substitute.For<ICheckpointScanRepository>();
        var logs = Substitute.For<IRaceEventLogRepository>();
        var unitOfWork = Substitute.For<IRaceMonitoringUnitOfWork>();
        var publisher = Substitute.For<IRaceEventLogPublisher>();
        var recorder = new CheckpointScanRecorder(
            registrations,
            checkpoints,
            scans,
            logs,
            unitOfWork,
            publisher,
            new RaceEventLogChipStarts(checkpoints, logs),
            Substitute.For<ICutoffWarningPassageResolver>(),
            NullLogger<CheckpointScanRecorder>.Instance,
            chipStartRecorder,
            chipFinishRecorder);
        return new HarnessState(recorder, scans, logs, unitOfWork, publisher, checkpoints);
    }

    private sealed record HarnessState(
        CheckpointScanRecorder Recorder,
        ICheckpointScanRepository Scans,
        IRaceEventLogRepository Logs,
        IRaceMonitoringUnitOfWork UnitOfWork,
        IRaceEventLogPublisher Publisher,
        IEventCheckpointQuery Checkpoints);
}
