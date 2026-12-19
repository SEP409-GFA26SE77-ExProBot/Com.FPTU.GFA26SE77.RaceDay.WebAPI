using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Positioning.Application;

namespace RaceDay.Modules.Positioning.UnitTests;

public sealed class StaffCheckInStatusTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid OrganizerId = Guid.NewGuid();

    [Fact]
    public async Task Organizer_SeesOnlyCheckedInStaff()
    {
        var checkedIn = Guid.NewGuid();
        var notYet = Guid.NewGuid();
        var at = DateTimeOffset.Parse("2026-12-20T05:00:00Z");
        var (handler, store) = Build(checkedIn, notYet);
        store.GetAsync(EventId, checkedIn, Arg.Any<CancellationToken>()).Returns(at);
        store.GetAsync(EventId, notYet, Arg.Any<CancellationToken>()).Returns((DateTimeOffset?)null);

        var result = await handler.Handle(new ListStaffCheckInsQuery(EventId, OrganizerId), CancellationToken.None);

        var only = Assert.Single(result!);
        Assert.Equal(checkedIn, only.UserId);
        Assert.Equal(at, only.CheckedInAtUtc);
    }

    [Fact]
    public async Task NonOrganizer_GetsNull()
    {
        var (handler, _) = Build(Guid.NewGuid());

        Assert.Null(await handler.Handle(new ListStaffCheckInsQuery(EventId, Guid.NewGuid()), CancellationToken.None));
    }

    private static (ListStaffCheckInsQueryHandler, IStaffCheckInStore) Build(params Guid[] staffUserIds)
    {
        var organizers = Substitute.For<IEventOrganizerAccessQuery>();
        organizers.GetAsync(EventId, Arg.Any<CancellationToken>())
            .Returns(new EventOrganizerAccessInfo(EventId, OrganizerId, "Approved", "Race"));
        var staff = Substitute.For<IEventPositioningAccessQuery>();
        staff.ListActiveAsync(EventId, null, Arg.Any<CancellationToken>()).Returns(staffUserIds
            .Select(id => new PositioningStaffAssignment(Guid.NewGuid(), id, "Staff", "race-staff", []))
            .ToArray());
        var store = Substitute.For<IStaffCheckInStore>();
        return (new ListStaffCheckInsQueryHandler(organizers, staff, store), store);
    }
}
