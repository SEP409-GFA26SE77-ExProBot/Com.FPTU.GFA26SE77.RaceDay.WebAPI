using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.CheckpointScans;
using RaceDay.Modules.RaceMonitoring.Application.CutoffWarnings;
using RaceDay.Modules.RaceMonitoring.Application.RaceEventLogs;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Application;

public class RfidReaderRegistryTests
{
    private static readonly Guid EventA = Guid.Parse("b8fdd6c9-c6a6-44d9-9958-a98c8094fba8");
    private static readonly Guid EventB = Guid.Parse("aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
    private static readonly Guid DistanceA = Guid.Parse("3b89c7a3-7345-47b4-b7c9-50f1bbc28fa1");
    private static readonly Guid DistanceB = Guid.Parse("3b89c7a3-7345-47b4-b7c9-50f1bbc28fa2");
    private static readonly Guid StartId = Guid.Parse("f1d10000-0000-4000-8000-000000000010");
    private static readonly Guid Checkpoint1Id = Guid.Parse("f1d10000-0000-4000-8000-000000000011");
    private static readonly Guid FinishId = Guid.Parse("f1d10000-0000-4000-8000-000000000012");
    private static readonly Guid FinishBId = Guid.Parse("f1d10000-0000-4000-8000-000000000013");
    private static readonly Guid RegistrationId = Guid.Parse("44444444-dddd-4ddd-8ddd-ddddddddd000");
    private static readonly Guid OwnerA = Guid.Parse("11111111-1111-4111-8111-111111111111");
    private static readonly Guid OwnerB = Guid.Parse("22222222-2222-4222-8222-222222222222");
    private const string Bib = "50001";
    private const string Epc = "E200470833106026A8490109";
    private const string DemoReaderId = "ypd-202-192.168.1.1";
    private const string DemoKey = "dev-rfid-gateway-key";
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Pairing_accepts_start_checkpoint_and_finish_and_rejects_the_wrong_race_or_distance()
    {
        var fx = new Fixture();
        var start = await fx.Issue(EventA, DistanceA, StartId, OwnerA);
        var middle = await fx.Issue(EventA, DistanceA, Checkpoint1Id, OwnerA);
        var finish = await fx.Issue(EventA, DistanceA, FinishId, OwnerA);

        Assert.Equal(3, fx.Store.Rows.Count);
        Assert.Equal(StartId, start.CheckpointId);
        Assert.Equal(Checkpoint1Id, middle.CheckpointId);
        Assert.Equal(FinishId, finish.CheckpointId);
        Assert.Equal(["pending", "pending", "pending"], fx.Store.Rows.Select(RfidReaderCatalogStatus));
        Assert.All(fx.Store.Rows, row => Assert.True(RfidReader.IsIssuedReaderId(row.ReaderId)));
        Assert.Equal(3, new[] { start.ReaderId, middle.ReaderId, finish.ReaderId }.Distinct().Count());
        Assert.DoesNotContain(typeof(RfidReader).GetProperties(), property =>
            property.Name is "Host" or "Port" or "Model" or "IpAddress");

        var wrongEvent = await Assert.ThrowsAsync<DomainException>(() => fx.Issue(EventA, DistanceA, FinishId, OwnerB, eventOverride: EventB));
        var wrongDistance = await Assert.ThrowsAsync<DomainException>(() => fx.Issue(EventA, DistanceB, Checkpoint1Id, OwnerA));
        Assert.Equal("Checkpoint không thuộc giải này.", wrongEvent.Message);
        Assert.Equal("Checkpoint không thuộc cự ly này.", wrongDistance.Message);
        Assert.Equal(3, fx.Store.Rows.Count);
    }

    [Fact]
    public async Task Expired_and_reused_codes_return_the_same_message_and_reissue_kills_the_old_key()
    {
        var fx = new Fixture();
        var issued = await fx.Issue(EventA, DistanceA, StartId, OwnerA);
        fx.Clock.Now = fx.Clock.Now.AddMinutes(11);
        var expired = await Assert.ThrowsAsync<DomainException>(() => fx.Redeem(issued.PairingCode));
        Assert.Equal(RfidReaderSecrets.InvalidCodeMessage, expired.Message);
        Assert.DoesNotContain(issued.PairingCode, expired.Message);
        Assert.Equal(RfidReaderStatus.Pending, fx.Store.Rows.Single().Status);
        Assert.NotNull(fx.Store.Rows.Single().PairingCodeHash);

        fx.Clock.Now = Now;
        var again = await fx.Issue(EventA, DistanceA, Checkpoint1Id, OwnerA);
        var first = await fx.Redeem(again.PairingCode);
        var reused = await Assert.ThrowsAsync<DomainException>(() => fx.Redeem(again.PairingCode));
        Assert.Equal(expired.Message, reused.Message);
        Assert.True(await fx.Access.AllowsAsync(first.ReaderId, first.ServiceKey));

        var reissued = await fx.Reissue(first.ReaderId, OwnerA);
        Assert.Equal(first.ReaderId, reissued.ReaderId);
        Assert.Equal(Checkpoint1Id, reissued.CheckpointId);
        Assert.False(await fx.Access.AllowsAsync(first.ReaderId, first.ServiceKey));
        var rotated = await fx.Redeem(reissued.PairingCode);
        Assert.False(await fx.Access.AllowsAsync(rotated.ReaderId, first.ServiceKey));
        Assert.True(await fx.Access.AllowsAsync(rotated.ReaderId, rotated.ServiceKey));
        Assert.False(await fx.Access.AllowsAsync(rotated.ReaderId, DemoKey));
    }

    [Fact]
    public async Task Revoked_and_foreign_keys_are_rejected_and_lists_stay_inside_one_event()
    {
        var fx = new Fixture();
        var left = await fx.Pair(EventA, DistanceA, StartId, OwnerA);
        var right = await fx.Pair(EventB, DistanceB, FinishBId, OwnerB);
        await fx.Revoke(left.ReaderId, OwnerA);

        Assert.False(await fx.Access.AllowsAsync(left.ReaderId, left.ServiceKey));
        Assert.False(await fx.Access.AllowsAsync(left.ReaderId, DemoKey));
        Assert.False(await fx.Access.AllowsAsync(right.ReaderId, left.ServiceKey));
        Assert.True(await fx.Access.AllowsAsync(right.ReaderId, right.ServiceKey));
        Assert.True(await fx.Access.AllowsAsync(DemoReaderId, DemoKey));

        var revoked = await Assert.ThrowsAsync<DomainException>(() =>
            fx.Resolver.ResolveAsync(left.ReaderId, "EPC", Epc));
        Assert.Equal("Đầu đọc đã bị thu hồi.", revoked.Message);
        var assigned = await fx.Resolver.ResolveAsync(right.ReaderId, "EPC", Epc);
        Assert.Equal(EventB, assigned.EventId);
        Assert.Equal(FinishBId, assigned.CheckpointId);

        var own = await fx.List(EventA, OwnerA);
        var other = await fx.List(EventB, OwnerB);
        Assert.Contains(own, row => row.ReaderId == left.ReaderId && row.Status == "revoked" && row.DistanceId == DistanceA);
        Assert.Contains(own, row => row.ReaderId == DemoReaderId && row.Status == "configured" && row.DistanceId is null);
        Assert.DoesNotContain(own, row => row.ReaderId == right.ReaderId);
        Assert.DoesNotContain(other, row => row.ReaderId == left.ReaderId || row.ReaderId == DemoReaderId);
        Assert.Contains(other, row => row.ReaderId == right.ReaderId && row.EventId == EventB);
        var denied = await Assert.ThrowsAsync<DomainException>(() => fx.List(EventB, OwnerA));
        Assert.Equal("Bạn không phải chủ giải này.", denied.Message);

        var json = JsonSerializer.Serialize(own.Concat(other));
        Assert.DoesNotContain(left.ServiceKey, json);
        Assert.DoesNotContain(right.ServiceKey, json);
        Assert.DoesNotContain("PairingCode", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Pending_registry_reader_does_not_fall_through_to_the_demo_checkpoint()
    {
        var fx = new Fixture();
        var issued = await fx.Issue(EventA, DistanceA, StartId, OwnerA);
        fx.Options.Readers.Add(new RfidReaderBinding
        {
            ReaderId = issued.ReaderId,
            EventId = EventA,
            CheckpointId = FinishId
        });

        var pending = await Assert.ThrowsAsync<DomainException>(() => fx.Resolver.ResolveAsync(issued.ReaderId, "EPC", Epc));
        Assert.Equal("Đầu đọc chưa được ghép.", pending.Message);

        var paired = await fx.Redeem(issued.PairingCode);
        var resolved = await fx.Resolver.ResolveAsync(paired.ReaderId, "EPC", Epc);
        Assert.Equal(StartId, resolved.CheckpointId);
        Assert.Equal(EventA, resolved.EventId);
        Assert.NotEqual(FinishId, resolved.CheckpointId);
    }

    [Fact]
    public async Task Sequential_reads_of_one_bib_record_three_checkpoint_ids()
    {
        var fx = new Fixture();
        var start = await fx.Pair(EventA, DistanceA, StartId, OwnerA);
        var middle = await fx.Pair(EventA, DistanceA, Checkpoint1Id, OwnerA);
        var finish = await fx.Pair(EventA, DistanceA, FinishId, OwnerA);
        var logs = new List<RaceEventLog>();
        var logRepository = Substitute.For<IRaceEventLogRepository>();
        logRepository.When(repository => repository.Add(Arg.Any<RaceEventLog>()))
            .Do(call => logs.Add(call.Arg<RaceEventLog>()));
        logRepository.ListChipStartsAsync(
                Arg.Any<Guid>(),
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<IReadOnlyCollection<Guid>>(),
                Arg.Any<CancellationToken>())
            .Returns([]);
        var checkpoints = Substitute.For<IEventCheckpointQuery>();
        checkpoints.GetAsync(StartId, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(StartId, EventA, DistanceA, "START", Type: "Start"));
        checkpoints.GetAsync(Checkpoint1Id, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(Checkpoint1Id, EventA, DistanceA, "Checkpoint 1", Type: "Water", Km: 1));
        checkpoints.GetAsync(FinishId, Arg.Any<CancellationToken>())
            .Returns(new EventCheckpointInfo(FinishId, EventA, DistanceA, "FINISH", Type: "Finish"));
        checkpoints.ListByEventAsync(EventA, Arg.Any<CancellationToken>())
            .Returns(
            [
                new EventCheckpointInfo(StartId, EventA, DistanceA, "START", Type: "Start"),
                new EventCheckpointInfo(Checkpoint1Id, EventA, DistanceA, "Checkpoint 1", Type: "Water", Km: 1),
                new EventCheckpointInfo(FinishId, EventA, DistanceA, "FINISH", Type: "Finish")
            ]);
        var registrations = Substitute.For<IEventRegistrationRaceQuery>();
        registrations.GetByIdAsync(RegistrationId, Arg.Any<CancellationToken>())
            .Returns(new EventRegistrationRaceInfo(RegistrationId, EventA, DistanceA, Bib, "Confirmed", "Runner"));
        var scans = Substitute.For<ICheckpointScanRepository>();
        var unitOfWork = Substitute.For<IRaceMonitoringUnitOfWork>();
        unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(1);
        var recorder = new CheckpointScanRecorder(
            registrations,
            checkpoints,
            scans,
            logRepository,
            unitOfWork,
            Substitute.For<IRaceEventLogPublisher>(),
            new RaceEventLogChipStarts(checkpoints, logRepository),
            Substitute.For<ICutoffWarningPassageResolver>(),
            NullLogger<CheckpointScanRecorder>.Instance);
        var handler = new IngestTimingReadCommandHandler(fx.Resolver, recorder, NullLogger<IngestTimingReadCommandHandler>.Instance);
        var readers = new[] { start, middle, finish };
        var names = new[] { "START", "Checkpoint 1", "FINISH" };

        for (var index = 0; index < readers.Length; index++)
        {
            var result = await handler.Handle(
                new IngestTimingReadCommand(new TimingReadRequest(
                    Guid.NewGuid(),
                    readers[index].ReaderId,
                    "EPC",
                    Epc,
                    Now.AddMinutes(index),
                    "TestClock")),
                CancellationToken.None);
            Assert.Equal(CheckpointScanRecorder.AcceptedOutcome, result.Outcome);
            Assert.Equal(readers[index].CheckpointId, result.CheckpointId);
        }

        Assert.Equal([StartId, Checkpoint1Id, FinishId], logs.Select(log => log.CheckpointId));
        Assert.All(logs, log =>
        {
            Assert.Equal(RaceEventLogType.RunnerCheckpointPassed, log.EventType);
            Assert.Equal(Bib, log.BibNumber);
            Assert.Equal(RegistrationId, log.RegistrationId);
            Assert.Equal(RaceEventLogSource.CheckpointScan, log.SourceType);
            Assert.Contains("checkpointName", log.Metadata);
        });
        Assert.Contains("START", logs[0].Metadata);
        Assert.Contains("Checkpoint 1", logs[1].Metadata);
        Assert.Contains("FINISH", logs[2].Metadata);
        Assert.Equal(names.Length, logs.Count);
    }

    [Fact]
    public void Pairing_index_uses_only_the_stored_hash_and_redeem_checks_expiry_in_sql()
    {
        var options = new DbContextOptionsBuilder<RaceMonitoringDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=raceday_model_only")
            .Options;
        using var db = new RaceMonitoringDbContext(options);
        var index = db.Model.FindEntityType(typeof(RfidReader))!
            .GetIndexes()
            .Single(item => item.GetDatabaseName() == RfidReaderConfiguration.PairingCodeHashIndex);

        Assert.True(index.IsUnique);
        Assert.Equal(RfidReaderConfiguration.PairingCodeHashFilter, index.GetFilter());
        Assert.DoesNotContain("now()", index.GetFilter(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Expires", index.GetFilter(), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UPDATE", RfidReaderRepository.RedeemSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("RETURNING", RfidReaderRepository.RedeemSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Status\" = 'Paired'", RfidReaderRepository.RedeemSql);
        Assert.Contains("\"ServiceKeyHash\" = @key", RfidReaderRepository.RedeemSql);
        Assert.Contains("\"PairingCodeHash\" = NULL", RfidReaderRepository.RedeemSql);
        Assert.Contains("\"Status\" = 'Pending'", RfidReaderRepository.RedeemSql);
        Assert.Contains("\"ExpiresAtUtc\" > @now", RfidReaderRepository.RedeemSql);
        Assert.DoesNotContain("now()", RfidReaderRepository.RedeemSql, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unequal_key_lengths_do_not_throw_from_the_authenticator_or_FixedTimeEquals()
    {
        Assert.False(RfidGatewayAuthenticator.IsValid("x", DemoKey));
        Assert.False(RfidGatewayAuthenticator.IsValid(DemoKey, "x"));
        Assert.False(CryptographicOperations.FixedTimeEquals(new byte[] { 1, 2 }, new byte[] { 1, 2, 3 }));
    }

    private static string RfidReaderCatalogStatus(RfidReader row) => row.Status switch
    {
        RfidReaderStatus.Pending => "pending",
        RfidReaderStatus.Paired => "paired",
        RfidReaderStatus.Revoked => "revoked",
        _ => row.Status.ToString()
    };

    private sealed class Fixture
    {
        public MemoryRfidReaders Store { get; } = new();
        public ManualClock Clock { get; } = new(Now);
        public RfidGatewayOptions Options { get; }
        public RfidGatewayAccess Access { get; }
        public TimingReadResolver Resolver { get; }
        private readonly IEventCheckpointQuery _checkpoints = Substitute.For<IEventCheckpointQuery>();
        private readonly IEventOrganizerAccessQuery _access = Substitute.For<IEventOrganizerAccessQuery>();
        private readonly ListTagAssignments _assignments = new();

        public Fixture()
        {
            Options = new RfidGatewayOptions
            {
                ServiceKey = DemoKey,
                Readers =
                [
                    new RfidReaderBinding
                    {
                        ReaderId = DemoReaderId,
                        EventId = EventA,
                        CheckpointId = Guid.Parse("f1d10000-0000-4000-8000-000000000001")
                    }
                ]
            };
            Access = new RfidGatewayAccess(Options, Store);
            _assignments.Rows.Add(RfidTagAssignment.Create(EventA, RegistrationId, Epc, OwnerA, Now));
            _assignments.Rows.Add(RfidTagAssignment.Create(EventB, Guid.Parse("55555555-dddd-4ddd-8ddd-ddddddddd001"), Epc, OwnerB, Now));
            Resolver = new TimingReadResolver(Options, _assignments, Store);
            _access.GetAsync(EventA, Arg.Any<CancellationToken>())
                .Returns(new EventOrganizerAccessInfo(EventA, OwnerA, "RegistrationOpen", "A"));
            _access.GetAsync(EventB, Arg.Any<CancellationToken>())
                .Returns(new EventOrganizerAccessInfo(EventB, OwnerB, "RegistrationOpen", "B"));
            Register(StartId, EventA, DistanceA, "START", "Start");
            Register(Checkpoint1Id, EventA, DistanceA, "Checkpoint 1", "Water");
            Register(FinishId, EventA, DistanceA, "FINISH", "Finish");
            Register(FinishBId, EventB, DistanceB, "FINISH", "Finish");
        }

        public async Task<RfidPairingCodeDto> Issue(
            Guid eventId,
            Guid distanceId,
            Guid checkpointId,
            Guid ownerId,
            Guid? eventOverride = null)
        {
            var handler = new IssueRfidPairingCodeCommandHandler(
                Store, Store, _checkpoints, _access, User(ownerId), Clock);
            return await handler.Handle(
                new IssueRfidPairingCodeCommand(eventOverride ?? eventId, distanceId, checkpointId),
                CancellationToken.None);
        }

        public async Task<RfidRedeemedReaderDto> Redeem(string code)
        {
            var handler = new RedeemRfidPairingCodeCommandHandler(Store, Clock);
            return await handler.Handle(new RedeemRfidPairingCodeCommand(code), CancellationToken.None);
        }

        public async Task<PairedReader> Pair(Guid eventId, Guid distanceId, Guid checkpointId, Guid ownerId)
        {
            var issued = await Issue(eventId, distanceId, checkpointId, ownerId);
            var redeemed = await Redeem(issued.PairingCode);
            return new PairedReader(redeemed.ReaderId, redeemed.ServiceKey, checkpointId);
        }

        public Task<RfidPairingCodeDto> Reissue(string readerId, Guid ownerId) =>
            new ReissueRfidPairingCodeCommandHandler(Store, Store, _access, User(ownerId), Clock)
                .Handle(new ReissueRfidPairingCodeCommand(readerId), CancellationToken.None);

        public Task<RfidReaderRevocationDto> Revoke(string readerId, Guid ownerId) =>
            new RevokeRfidReaderCommandHandler(Store, Store, _access, User(ownerId))
                .Handle(new RevokeRfidReaderCommand(readerId), CancellationToken.None);

        public Task<IReadOnlyList<RfidReaderDto>> List(Guid eventId, Guid ownerId) =>
            new ListRfidReadersQueryHandler(new RfidReadRequestBoard(), Options, _access, User(ownerId), Store)
                .Handle(new ListRfidReadersQuery(eventId), CancellationToken.None);

        private void Register(Guid checkpointId, Guid eventId, Guid distanceId, string name, string type) =>
            _checkpoints.GetAsync(checkpointId, Arg.Any<CancellationToken>())
                .Returns(call =>
                {
                    var requested = call.Arg<Guid>();
                    return Task.FromResult<EventCheckpointInfo?>(
                        requested == checkpointId
                            ? new EventCheckpointInfo(checkpointId, eventId, distanceId, name, Type: type)
                            : null);
                });

        private static ICurrentUserAccessor User(Guid userId) => new TestUser(userId);
    }

    private sealed record PairedReader(string ReaderId, string ServiceKey, Guid CheckpointId);

    private sealed class ManualClock(DateTime now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(now, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class TestUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
        public bool IsInRole(string role) => false;
    }

    private sealed class ListTagAssignments : IRfidTagAssignmentRepository
    {
        public List<RfidTagAssignment> Rows { get; } = [];

        public Task<RfidTagAssignment?> FindByTagAsync(
            Guid eventId, string tagScheme, string tagId, CancellationToken cancellationToken = default)
            => Task.FromResult(Rows.FirstOrDefault(row =>
                row.EventId == eventId
                && string.Equals(row.TagScheme, tagScheme, StringComparison.OrdinalIgnoreCase)
                && string.Equals(row.TagId, tagId, StringComparison.OrdinalIgnoreCase)));

        public Task<RfidTagAssignment?> FindByRegistrationAsync(
            Guid eventId, Guid registrationId, CancellationToken cancellationToken = default)
            => Task.FromResult(Rows.FirstOrDefault(row => row.EventId == eventId && row.RegistrationId == registrationId));

        public void Add(RfidTagAssignment assignment) => Rows.Add(assignment);
    }
}

internal sealed class MemoryRfidReaders : IRfidReaderRepository, IRaceMonitoringUnitOfWork
{
    private readonly object _gate = new();
    private RfidReader? _pending;
    public List<RfidReader> Rows { get; } = [];

    public Task<RfidReader?> FindByReaderIdAsync(string readerId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult(Rows.FirstOrDefault(row => row.ReaderId == readerId.Trim()));
        }
    }

    public Task<IReadOnlyList<RfidReader>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<RfidReader> rows = Rows.Where(row => row.EventId == eventId).OrderBy(row => row.ReaderId).ToArray();
            return Task.FromResult(rows);
        }
    }

    public Task<IReadOnlyList<string>> ListReaderIdsAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            IReadOnlyList<string> ids = Rows.Select(row => row.ReaderId).ToArray();
            return Task.FromResult(ids);
        }
    }

    public void Add(RfidReader reader) => _pending = reader;

    public Task<RfidReaderRedeemed?> RedeemAsync(
        byte[] pairingCodeHash,
        byte[] serviceKeyHash,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            foreach (var row in Rows)
            {
                if (!row.TryRedeem(pairingCodeHash, serviceKeyHash, utcNow))
                {
                    continue;
                }

                return Task.FromResult<RfidReaderRedeemed?>(
                    new RfidReaderRedeemed(row.Id, row.ReaderId, row.EventId, row.DistanceId, row.CheckpointId));
            }

            return Task.FromResult<RfidReaderRedeemed?>(null);
        }
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var pending = _pending;
        _pending = null;
        if (pending is null)
        {
            return Task.FromResult(1);
        }

        lock (_gate)
        {
            var duplicateReader = Rows.Any(row => row.ReaderId == pending.ReaderId);
            var duplicateCode = pending.PairingCodeHash is not null && Rows.Any(row =>
                row.PairingCodeHash is not null && row.PairingCodeHash.AsSpan().SequenceEqual(pending.PairingCodeHash));
            if (duplicateReader || duplicateCode)
            {
                throw new DomainException("Không cấp được mã ghép. Hãy thử lại.");
            }

            Rows.Add(pending);
        }

        return Task.FromResult(1);
    }
}
