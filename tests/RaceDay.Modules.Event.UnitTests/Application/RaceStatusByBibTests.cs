using MediatR;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class RaceStatusByBibTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IRaceStatusChangeRepository _changes = Substitute.For<IRaceStatusChangeRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventRegistration _reg;

    public RaceStatusByBibTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hanoi", new(2026, 11, 3),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC Run", "org@test.vn", "0900000000"), 100);
        var distance = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _race.ReplaceDistances([distance]);
        _reg = EventRegistration.Create(_race.Id, distance.Id, Guid.NewGuid(),
            "Nguyen Van A", "runner@test.vn", "0900000000", null, null, null, null, null,
            null, null, null, null, null, null, "[]", null, null, true);
        _reg.Confirm("1001");
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _registrations.GetByEventAndBibAsync(_race.Id, "1001", Arg.Any<CancellationToken>()).Returns(_reg);
        _user.UserId.Returns(_userId);
    }

    private void AssignRaceStaff(EventStaffRole role = EventStaffRole.RaceStaff)
    {
        var member = TestStaff.Member(_race.Id, role, "Tran Staff", "staff@test.vn");
        member.LinkUser(_userId);
        _staff.ListActiveByUserIdAsync(_userId, Arg.Any<CancellationToken>()).Returns(new[] { member });
        _staff.GetDisplayNameAsync(member.Id, Arg.Any<CancellationToken>()).Returns("Tran Staff");
    }

    private LookupRaceStatusRunnerQueryHandler Lookup() => new(_events, _registrations, _staff, _user);
    private RecordRaceStatusByBibCommandHandler Record() => new(_events, _registrations, _staff, _user, _sender);
    private ListEventRaceStatusQueryHandler List() => new(_events, _staff, _changes, _user);

    [Fact]
    public async Task Lookup_ReturnsBibDashFullName()
    {
        AssignRaceStaff();
        var dto = await Lookup().Handle(new LookupRaceStatusRunnerQuery(_race.Id, " 1001 "), default);
        Assert.Equal("1001-Nguyen Van A", dto.Label);
        Assert.Equal("not_started", dto.RaceStatus);
    }

    [Fact]
    public async Task Lookup_UnknownBib_IsRefused()
    {
        AssignRaceStaff();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            Lookup().Handle(new LookupRaceStatusRunnerQuery(_race.Id, "9999"), default));
        Assert.Contains("9999", ex.Message);
    }

    [Fact]
    public async Task Lookup_UnconfirmedRegistration_IsNotFound()
    {
        AssignRaceStaff();
        var pending = EventRegistration.Create(_race.Id, _race.Distances.First().Id, Guid.NewGuid(),
            "Pending", "p@test.vn", "0900000000", null, null, null, null, null,
            null, null, null, null, null, null, "[]", null, null, true);
        _registrations.GetByEventAndBibAsync(_race.Id, "2002", Arg.Any<CancellationToken>()).Returns(pending);
        await Assert.ThrowsAsync<DomainException>(() =>
            Lookup().Handle(new LookupRaceStatusRunnerQuery(_race.Id, "2002"), default));
    }

    [Theory]
    [InlineData(EventStaffRole.Photographer)]
    public async Task OtherStaffRoles_CannotLookupRecordOrList(EventStaffRole role)
    {
        AssignRaceStaff(role);
        await Assert.ThrowsAsync<DomainException>(() =>
            Lookup().Handle(new LookupRaceStatusRunnerQuery(_race.Id, "1001"), default));
        await Assert.ThrowsAsync<DomainException>(() =>
            Record().Handle(new RecordRaceStatusByBibCommand(_race.Id, "1001", "dq", "x"), default));
        await Assert.ThrowsAsync<DomainException>(() =>
            List().Handle(new ListEventRaceStatusQuery(_race.Id), default));
        await _sender.DidNotReceiveWithAnyArgs().Send(default(ChangeRaceStatusCommand)!, default);
    }

    [Fact]
    public async Task Record_ResolvesBib_AndDelegatesToRegistrationCommand()
    {
        AssignRaceStaff();
        var now = DateTime.UtcNow;
        _sender.Send(Arg.Any<ChangeRaceStatusCommand>(), Arg.Any<CancellationToken>())
            .Returns(new RaceStatusChangeDto(_reg.Id, _race.Id, "1001", "not_started", "dq", "Cut course", now, _userId));

        var dto = await Record().Handle(new RecordRaceStatusByBibCommand(_race.Id, "1001", "dq", "Cut course"), default);

        await _sender.Received(1).Send(Arg.Is<ChangeRaceStatusCommand>(x => x.EventId == _race.Id
            && x.RegistrationId == _reg.Id && x.Status == "dq" && x.Reason == "Cut course"), Arg.Any<CancellationToken>());
        Assert.Equal("1001-Nguyen Van A", dto.Label);
        Assert.Equal("dq", dto.RaceStatus);
        Assert.Equal("manual", dto.Source);
        Assert.True(dto.ChangedByMe);
        Assert.Equal("Tran Staff", dto.ChangedByName);
    }

    [Fact]
    public async Task List_MapsSourceAndActorNames()
    {
        _user.IsAdmin.Returns(true);
        var manualReg = _reg;
        var manual = manualReg.ChangeRaceStatus(RaceStatus.DQ, "Cut course", _userId, DateTime.UtcNow, null);
        var autoReg = EventRegistration.Create(_race.Id, _race.Distances.First().Id, Guid.NewGuid(),
            "Le Thi B", "b@test.vn", "0900000000", null, null, null, null, null,
            null, null, null, null, null, null, "[]", null, null, true);
        autoReg.Confirm("1002");
        var auto = autoReg.MarkAutoDns(DateTime.UtcNow)!;
        _changes.ListByEventAsync(_race.Id, Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(new[]
        {
            new RaceStatusChangeRow(manual, "1001", "Nguyen Van A", "Tran Staff"),
            new RaceStatusChangeRow(auto, "1002", "Le Thi B", null),
        });

        var rows = await List().Handle(new ListEventRaceStatusQuery(_race.Id), default);

        Assert.Equal(2, rows.Count);
        Assert.Equal(("1001-Nguyen Van A", "dq", "manual", "Tran Staff", true),
            (rows[0].Label, rows[0].RaceStatus, rows[0].Source, rows[0].ChangedByName, rows[0].ChangedByMe));
        Assert.Equal(("1002-Le Thi B", "dns", "auto", (string?)null, false),
            (rows[1].Label, rows[1].RaceStatus, rows[1].Source, rows[1].ChangedByName, rows[1].ChangedByMe));
    }
}
