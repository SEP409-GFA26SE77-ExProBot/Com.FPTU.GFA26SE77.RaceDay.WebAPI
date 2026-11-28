using MediatR;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events.Suspensions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class SuspensionAppealTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventSuspensionRepository _suspensions = Substitute.For<IEventSuspensionRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly Guid _organizerId = Guid.NewGuid();
    private readonly Guid _managerId = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 11, 29, 3, 0, 0, DateTimeKind.Utc);
    private readonly RaceEvent _race;

    public SuspensionAppealTests()
    {
        _race = RaceEvent.CreateDraft(_organizerId, "Hanoi Run", "Hà Nội", new DateOnly(2026, 12, 20),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(_race, RaceEventStatus.RegistrationOpen);
        _events.GetByIdAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
    }

    private sealed class FixedClock(DateTime now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static readonly TimeProvider Clock = new FixedClock(Now);

    private EventSuspension Suspend()
    {
        var s = EventSuspension.Create(_race.Id, _race.SuspendByManager("Vi phạm"), "Vi phạm", _managerId, Now);
        _suspensions.GetActiveByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(s);
        return s;
    }

    [Fact]
    public async Task Suspend_StoresRecordWithPreviousStatus_AndAudits()
    {
        _user.UserId.Returns(_managerId);
        await new SuspendRaceEventCommandHandler(_events, _suspensions, _user, _uow, _bus, Clock)
            .Handle(new SuspendRaceEventCommand(_race.Id, "  Thu phí sai  "), default);

        Assert.Equal(RaceEventStatus.Suspended, _race.Status);
        await _suspensions.Received(1).AddAsync(Arg.Is<EventSuspension>(s =>
            s.EventId == _race.Id && s.PreviousStatus == RaceEventStatus.RegistrationOpen && s.Reason == "Thu phí sai"
            && s.SuspendedByUserId == _managerId), Arg.Any<CancellationToken>());
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        await _bus.Received(1).PublishAsync(Arg.Is<RaceEventSuspendedIntegrationEvent>(e => e.SuspendedByUserId == _managerId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Organizer_SeesPackageExpiredKind_WhenNoManagerRecord()
    {
        _user.UserId.Returns(_organizerId);
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(_race, RaceEventStatus.Suspended);
        var dto = await new GetOrganizerSuspensionQueryHandler(_events, _suspensions, _user)
            .Handle(new GetOrganizerSuspensionQuery(_race.Id), default);
        Assert.True(dto.Suspended);
        Assert.Equal("package-expired", dto.Kind);
        Assert.False(dto.CanAppeal);
    }

    [Fact]
    public async Task Organizer_CanAppealManagerSuspension_OnlyOwnEvent()
    {
        Suspend();
        _user.UserId.Returns(_organizerId);
        var dto = await new GetOrganizerSuspensionQueryHandler(_events, _suspensions, _user)
            .Handle(new GetOrganizerSuspensionQuery(_race.Id), default);
        Assert.Equal("manager", dto.Kind);
        Assert.Equal("Vi phạm", dto.Reason);
        Assert.True(dto.CanAppeal);

        _user.UserId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() =>
            new SubmitSuspensionAppealCommandHandler(_events, _suspensions, _user, _uow, _bus, Clock, _sender)
                .Handle(new SubmitSuspensionAppealCommand(_race.Id, "Giải trình", null), default));
    }

    [Fact]
    public async Task SubmitAppeal_AddsPendingAppeal_AndBlocksSecondUntilDecided()
    {
        var s = Suspend();
        _user.UserId.Returns(_organizerId);
        var handler = new SubmitSuspensionAppealCommandHandler(_events, _suspensions, _user, _uow, _bus, Clock, _sender);
        await handler.Handle(new SubmitSuspensionAppealCommand(_race.Id, "Đã khắc phục", ["https://drive.google.com/a"]), default);

        _suspensions.Received(1).AddAppeal(Arg.Is<EventSuspensionAppeal>(a => a.OrganizerUserId == _organizerId));
        await _bus.Received(1).PublishAsync(Arg.Any<RaceEventSuspensionAppealedIntegrationEvent>(), Arg.Any<CancellationToken>());
        Assert.NotNull(s.PendingAppeal);
        await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new SubmitSuspensionAppealCommand(_race.Id, "Lần hai", null), default));
    }

    [Fact]
    public void Appeal_RejectsBadLinks_AndTooLongMessage()
    {
        var s = Suspend();
        Assert.Throws<DomainException>(() => s.SubmitAppeal(_organizerId, "x", ["javascript:alert(1)"], Now));
        Assert.Throws<DomainException>(() => s.SubmitAppeal(_organizerId, new string('x', 2001), null, Now));
        Assert.Throws<DomainException>(() => s.SubmitAppeal(_organizerId, "  ", null, Now));
    }

    [Fact]
    public async Task Decline_KeepsSuspension_AllowsReAppeal_ThenApproveRestoresStatus()
    {
        var s = Suspend();
        var first = s.SubmitAppeal(_organizerId, "Lần 1", null, Now);
        _suspensions.GetByAppealIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(s);
        _user.UserId.Returns(_managerId);
        var decide = new DecideSuspensionAppealCommandHandler(_events, _suspensions, _user, _uow, _bus, Clock, _sender);

        Assert.Throws<DomainException>(() => s.DeclineAppeal(first.Id, _managerId, " ", Now));
        await decide.Handle(new DecideSuspensionAppealCommand(first.Id, false, "Thiếu minh chứng"), default);
        Assert.Equal(SuspensionAppealStatus.Declined, first.Status);
        Assert.Equal(RaceEventStatus.Suspended, _race.Status);
        await _bus.Received(1).PublishAsync(Arg.Is<RaceEventSuspensionAppealDecidedIntegrationEvent>(e => !e.Approved),
            Arg.Any<CancellationToken>());

        var second = s.SubmitAppeal(_organizerId, "Lần 2", null, Now);
        await decide.Handle(new DecideSuspensionAppealCommand(second.Id, true, null), default);
        Assert.Equal(RaceEventStatus.RegistrationOpen, _race.Status);
        Assert.Equal(EventSuspensionStatus.Lifted, s.Status);
        Assert.Equal(_managerId, s.LiftedByUserId);
        await Assert.ThrowsAsync<DomainException>(() =>
            decide.Handle(new DecideSuspensionAppealCommand(second.Id, true, null), default));
    }

    [Fact]
    public void Approve_Refused_WhenPackageExpired()
    {
        _race.SetPackageInfo(Guid.NewGuid(), Now.AddDays(-1));
        var s = Suspend();
        var a = s.SubmitAppeal(_organizerId, "Xin gỡ", null, Now);
        var restore = s.ApproveAppeal(a.Id, _managerId, null, Now);
        Assert.Throws<DomainException>(() => _race.LiftSuspension(restore, Now));
    }

    [Fact]
    public void DecideValidator_RequiresNoteOnDecline()
    {
        var v = new DecideSuspensionAppealCommandValidator();
        Assert.False(v.Validate(new DecideSuspensionAppealCommand(Guid.NewGuid(), false, null)).IsValid);
        Assert.True(v.Validate(new DecideSuspensionAppealCommand(Guid.NewGuid(), true, null)).IsValid);
    }
}
