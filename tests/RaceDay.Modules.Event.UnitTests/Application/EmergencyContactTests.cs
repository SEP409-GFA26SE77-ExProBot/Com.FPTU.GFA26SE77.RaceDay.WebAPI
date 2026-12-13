using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class EmergencyContactTests
{
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly Guid _eventId = Guid.NewGuid();

    private LookupEmergencyContactQueryHandler Handler(EventStaffRole role, Guid assignedEvent)
    {
        var staff = Substitute.For<IEventStaffMemberRepository>();
        var user = Substitute.For<ICurrentUserAccessor>();
        var id = Guid.NewGuid();
        user.UserId.Returns(id);
        var member = EventStaffMember.AddDirect(assignedEvent, role, "Staff", "staff@test.vn", null, null, null);
        member.LinkUser(id);
        staff.ListActiveByUserIdAsync(id, default).Returns(new[] { member });
        return new(staff, _registrations, user);
    }

    [Theory]
    [InlineData(EventStaffRole.Photographer, true)]
    [InlineData(EventStaffRole.RaceStaff, false)]
    public async Task DeniesAccessBeforeReadingContacts(EventStaffRole role, bool sameEvent)
    {
        var handler = Handler(role, sameEvent ? _eventId : Guid.NewGuid());
        var result = await handler.Handle(new(_eventId, "10025", null), default);
        Assert.Equal(ContactLookupStatus.Forbidden, result.Status);
        Assert.Empty(_registrations.ReceivedCalls());
    }

    [Theory]
    [InlineData(0, ContactLookupStatus.NotFound)]
    [InlineData(1, ContactLookupStatus.Found)]
    [InlineData(2, ContactLookupStatus.Ambiguous)]
    public async Task ReturnsContactOnlyForUniqueMatch(int count, ContactLookupStatus expected)
    {
        var handler = Handler(EventStaffRole.RaceStaff, _eventId);
        Guid? distance = count == 1 ? Guid.NewGuid() : null;
        var contact = new RunnerEmergencyContactDto("001", "Runner", "10K", "Parent", "0901234567", null, true);
        _registrations.LookupEmergencyContactsAsync(_eventId, "001", distance, default)
            .Returns(Enumerable.Repeat(contact, count).ToArray());
        var result = await handler.Handle(new(_eventId, " 001 ", distance), default);
        Assert.Equal(expected, result.Status);
        Assert.Equal(count == 1 ? contact : null, result.Contact);
    }
}
