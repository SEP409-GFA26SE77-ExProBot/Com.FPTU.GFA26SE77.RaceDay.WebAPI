using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.CheckpointScans;
using RaceDay.Modules.RaceMonitoring.Application.CutoffWarnings;
using RaceDay.Modules.RaceMonitoring.Application.RaceEventLogs;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.RfidGateway.Staff;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

public sealed class StaffClientIngestTests
{
    private static readonly Guid EventId = Guid.Parse("b8fdd6c9-c6a6-44d9-9958-a98c8094fba8");
    private static readonly Guid CheckpointId = Guid.Parse("f1d10000-0000-4000-8000-000000000001");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-dddd-4ddd-8ddd-ddddddddd000");
    private static readonly Guid DistanceId = Guid.Parse("3b89c7a3-7345-47b4-b7c9-50f1bbc28fa1");
    private const string ReaderId = "ypd-202-192.168.1.1";
    private const string Epc = "E200470833106026A8490109";
    private static readonly DateTime ObservedAt = new(2026, 11, 19, 4, 18, 0, DateTimeKind.Utc);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Lost_response_retries_the_same_read_id_through_the_real_handler()
    {
        var registrations = Substitute.For<IEventRegistrationRaceQuery>();
        registrations.GetByIdAsync(RegistrationId, Arg.Any<CancellationToken>())
            .Returns(new EventRegistrationRaceInfo(RegistrationId, EventId, DistanceId, "50001", "Confirmed"));
        var checkpoints = Substitute.For<IEventCheckpointQuery>();
        checkpoints.GetAsync(CheckpointId, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(CheckpointId, EventId, DistanceId, "Checkpoint"));
        var scans = Substitute.For<ICheckpointScanRepository>();
        CheckpointScan? stored = null;
        scans.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(_ => stored);
        scans.When(repository => repository.Add(Arg.Any<CheckpointScan>()))
            .Do(call => stored = call.Arg<CheckpointScan>());
        var logs = Substitute.For<IRaceEventLogRepository>();
        var unitOfWork = Substitute.For<IRaceMonitoringUnitOfWork>();
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var handler = new IngestTimingReadCommandHandler(
            new TimingReadResolver(DemoOptions(), new EmptyTagAssignments()),
            new CheckpointScanRecorder(
                registrations,
                checkpoints,
                scans,
                logs,
                unitOfWork,
                Substitute.For<IRaceEventLogPublisher>(),
                new RaceEventLogChipStarts(checkpoints, logs),
                Substitute.For<ICutoffWarningPassageResolver>(),
                NullLogger<CheckpointScanRecorder>.Instance),
            NullLogger<IngestTimingReadCommandHandler>.Instance);

        var drop = true;
        var transport = new Handler(async (request, _) =>
        {
            var text = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
            var body = JsonSerializer.Deserialize<TimingReadRequest>(text, Json)!;
            var result = await handler.Handle(new IngestTimingReadCommand(body), CancellationToken.None);
            if (drop)
            {
                drop = false;
                throw new HttpRequestException("Phản hồi bị mất sau khi đã ghi.");
            }

            var payload = JsonSerializer.Serialize(new
            {
                outcome = result.Outcome,
                readId = result.ReadId,
                eventId = result.EventId,
                checkpointId = result.CheckpointId
            }, Json);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
        });
        using var api = new StaffApiClient("http://127.0.0.1:9", transport);
        var queue = new StaffTimingQueue(Path.Combine(Path.GetTempPath(), "raceday-staff-" + Guid.NewGuid().ToString("N")));
        var clock = new ManualTime { Utc = ObservedAt };
        var user = Guid.NewGuid();
        var controller = new StaffWorkstationController(api, queue, clock);
        var scope = new StaffQueueScope(api.BaseUrl, user, EventId, DistanceId, CheckpointId, ReaderId);
        controller.State.AccessToken = "token";
        controller.State.UserId = user;
        controller.State.SessionOpen = true;
        controller.State.SessionId = Guid.NewGuid();
        controller.State.SessionSecret = "secret";
        controller.State.BoundScope = scope;
        controller.State.LastStatusUtc = ObservedAt;
        controller.State.CollectUntilUtc = ObservedAt.AddMinutes(10);
        controller.State.JwtExpiresAtUtc = ObservedAt.AddHours(1);
        var saved = queue.TryAppend(scope, Epc, ObservedAt);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(StaffLapStatus.Pending, queue.List(scope).Single().Status);
        Assert.Equal(saved.Lap!.ReadId, queue.List(scope).Single().ReadId);

        clock.Utc = ObservedAt.AddSeconds(30);
        await controller.FlushAsync(CancellationToken.None);
        Assert.Equal(StaffLapStatus.Sent, queue.List(scope).Single().Status);
        Assert.Equal(saved.Lap.ReadId, stored!.Id);
        scans.Received(1).Add(Arg.Any<CheckpointScan>());
        logs.Received(1).Add(Arg.Any<RaceEventLog>());
    }

    private static RfidGatewayOptions DemoOptions() => new()
    {
        ServiceKey = "dev-rfid-gateway-key",
        Readers =
        [
            new RfidReaderBinding { ReaderId = ReaderId, EventId = EventId, CheckpointId = CheckpointId }
        ],
        Tags =
        [
            new RfidTagBinding { EventId = EventId, TagScheme = "EPC", TagId = Epc, RegistrationId = RegistrationId }
        ]
    };

    private sealed class EmptyTagAssignments : IRfidTagAssignmentRepository
    {
        public Task<RfidTagAssignment?> FindByTagAsync(Guid eventId, string tagScheme, string tagId, CancellationToken cancellationToken = default)
            => Task.FromResult<RfidTagAssignment?>(null);

        public Task<RfidTagAssignment?> FindByRegistrationAsync(Guid eventId, Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult<RfidTagAssignment?>(null);

        public void Add(RfidTagAssignment assignment)
        {
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTime Utc { get; set; }
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Utc, DateTimeKind.Utc));
    }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => send(request, cancellationToken);
    }
}
