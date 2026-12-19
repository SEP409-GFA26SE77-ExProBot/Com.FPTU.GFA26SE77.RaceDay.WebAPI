using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Events.Update;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Tên giải là duy nhất trên toàn hệ thống.</summary>
public sealed class RaceEventNameUniquenessTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();

    private static CreateRaceEventCommand Create(string name) => new(
        name, null, null, "Hà Nội", new DateOnly(2027, 5, 1), null, null, 100,
        new OrganizerDto("BTC", "btc@example.com", "0901234567", null, null, false, null),
        null,
        [new CreateDistanceInput("10KM", 10, 100, 200_000)],
        null,
        SubmitForApproval: false);

    [Fact]
    public async Task Create_Throws_WhenNameTaken()
    {
        _currentUser.UserId.Returns(Guid.NewGuid());
        _events.NameExistsAsync("Hanoi Marathon", null, Arg.Any<CancellationToken>()).Returns(true);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            new CreateRaceEventCommandHandler(_events, _currentUser, _uow, Substitute.For<IEventBus>())
                .Handle(Create("Hanoi Marathon"), default));

        Assert.Contains("đã được sử dụng", ex.Message);
        await _events.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Create_Succeeds_WhenNameFree()
    {
        _currentUser.UserId.Returns(Guid.NewGuid());

        var dto = await new CreateRaceEventCommandHandler(_events, _currentUser, _uow, Substitute.For<IEventBus>())
            .Handle(Create("Giải mới"), default);

        Assert.Equal("Giải mới", dto.Name);
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateName_ChecksOtherEvents_AndThrowsWhenTaken()
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Giải A", "Hanoi", new DateOnly(2027, 3, 1),
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@example.com", "0900000000"), 100);
        _currentUser.UserId.Returns(race.OrganizerUserId);
        _events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        _events.NameExistsAsync("Giải B", race.Id, Arg.Any<CancellationToken>()).Returns(true);
        var notifier = new StaffNotifier(Substitute.For<IEmailSender>(), new ConfigurationBuilder().Build(),
            Substitute.For<IMediator>(), NullLogger<StaffNotifier>.Instance);
        var handler = new UpdateDraftRaceEventCommandHandler(_events, _currentUser, _uow,
            Substitute.For<IEventStaffMemberRepository>(), Substitute.For<IOrganizerStaffRepository>(), notifier);

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new UpdateDraftRaceEventCommand(race.Id, "Giải B", null, null, null, null, null, null, null, null, null), default));
        Assert.Equal("Giải A", race.Name);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);

        // Giữ nguyên tên của chính giải (excludeEventId = race.Id) thì không báo trùng.
        await handler.Handle(
            new UpdateDraftRaceEventCommand(race.Id, "Giải A", null, null, null, null, null, null, null, null, null), default);
        await _events.Received().NameExistsAsync("Giải A", race.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MakeUnique_AppendsSuffix_ForPackageDraft()
    {
        _events.NameExistsAsync("VietTrail", null, Arg.Any<CancellationToken>()).Returns(true);
        _events.NameExistsAsync("VietTrail (2)", null, Arg.Any<CancellationToken>()).Returns(true);

        var name = await RaceEventNames.MakeUniqueAsync(_events, " VietTrail ", default);

        Assert.Equal("VietTrail (3)", name);
    }
}
