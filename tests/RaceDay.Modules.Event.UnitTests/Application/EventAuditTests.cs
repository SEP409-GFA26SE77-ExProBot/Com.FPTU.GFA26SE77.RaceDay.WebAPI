using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Messaging;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class EventAuditTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly IEventPrizeRepository _prizes = Substitute.For<IEventPrizeRepository>();
    private readonly IEventPrizeAwardRepository _awards = Substitute.For<IEventPrizeAwardRepository>();
    private readonly Guid _organizerId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventDistance _distance;

    public EventAuditTests()
    {
        _race = RaceEvent.CreateDraft(_organizerId, "Run", "Hà Nội", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        _distance = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _race.ReplaceDistances([_distance]);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventRegistration>());
        _user.UserId.Returns(_organizerId);
        _prizes.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventPrize>());
        _awards.ListByDistanceAsync(_distance.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventPrizeAward>());
    }

    [Theory]
    [InlineData(true, "ResultsPublished")]
    [InlineData(false, "ResultsUnpublished")]
    public async Task PublishToggle_IsAudited_AfterSave(bool publish, string action)
    {
        var closeOut = new DistanceCloseOut(Substitute.For<IRaceStatusChangeRepository>(), Substitute.For<IStartScanExistsQuery>());
        await new SetDistanceResultsPublishedCommandHandler(
                _events, _registrations, _prizes, _awards, _uow, _user, _bus, closeOut)
            .Handle(new SetDistanceResultsPublishedCommand(_race.Id, _distance.Id, publish), default);

        Received.InOrder(() =>
        {
            _uow.SaveChangesAsync(Arg.Any<CancellationToken>());
            _bus.PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e =>
                e.Action == action && e.ActorUserId == _organizerId && e.ResourceId == _distance.Id.ToString()
                && e.PayloadJson.Contains("10K")), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task ResultUpdate_IsAudited_WithPreviousAndNewSeconds()
    {
        var reg = EventRegistration.Create(_race.Id, _distance.Id, Guid.NewGuid(), "A", "a@test.vn", "0900000000",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.Confirm("1001");
        var start = new DateTimeOffset(2026, 12, 5, 23, 0, 0, TimeSpan.Zero);
        reg.SetLeaderboardResult(start.UtcDateTime, start.AddSeconds(3600).UtcDateTime, 3600);
        _registrations.GetByEventDistanceAndUserAsync(_race.Id, _distance.Id, reg.UserId, Arg.Any<CancellationToken>()).Returns(reg);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(new[] { reg });

        await new UpdateLeaderboardResultCommandHandler(_events, _registrations, _user, _uow, _bus)
            .Handle(new UpdateLeaderboardResultCommand(_race.Id, _distance.Id, reg.UserId, "01:00:30", start, start.AddSeconds(3630)), default);

        await _bus.Received(1).PublishAsync(Arg.Is<AuditRecordIntegrationEvent>(e =>
            e.Action == "ResultUpdated" && e.PayloadJson.Contains("\"previousSeconds\":3600") && e.PayloadJson.Contains("\"resultSeconds\":3630")),
            Arg.Any<CancellationToken>());
    }
}
