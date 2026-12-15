using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class EmergencyContactTests
{
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly Guid _eventId = Guid.NewGuid();

    private LookupEmergencyContactQueryHandler Handler(EventStaffRole role, Guid assignedEvent, bool revoked = false)
    {
        var staff = Substitute.For<IEventStaffMemberRepository>();
        var user = Substitute.For<ICurrentUserAccessor>();
        var id = Guid.NewGuid();
        user.UserId.Returns(id);
        var member = EventStaffMember.AddDirect(assignedEvent, role, "Staff", "staff@test.vn", null, null, null);
        member.LinkUser(id);
        if (revoked) member.Revoke();
        staff.ListActiveByUserIdAsync(id, default).Returns(new[] { member });
        return new(staff, _registrations, user);
    }

    [Theory]
    [InlineData(EventStaffRole.Photographer, true, false)]
    [InlineData(EventStaffRole.RaceStaff, false, false)]
    [InlineData(EventStaffRole.RaceStaff, true, true)]
    public async Task DeniesAccessBeforeReadingContacts(EventStaffRole role, bool sameEvent, bool revoked)
    {
        var handler = Handler(role, sameEvent ? _eventId : Guid.NewGuid(), revoked);
        var result = await handler.Handle(new(_eventId, "10025", null), default);
        Assert.Equal(ContactLookupStatus.Forbidden, result.Status);
        Assert.Empty(_registrations.ReceivedCalls());
    }

    private RunnerEmergencyContactDto Profile(string medicalJson)
    {
        var reg = EventRegistration.Create(_eventId, Guid.NewGuid(), Guid.NewGuid(), "Runner", "runner@test.vn",
            "0901234568", new DateOnly(1998, 3, 1), "male", "012345678901", 175, 68, "O+",
            "Parent", "0901234567", "tee", "M", "blue", medicalJson, "cert.pdf", "https://example.org/cert.pdf", true);
        reg.Confirm("001");
        return RunnerEmergencyContactDto.FromRegistration(reg, "10K", 10);
    }

    [Fact]
    public void MapsPersonalAndMedicalFields()
    {
        var profile = Profile("""["asthma","allergy"]""");
        Assert.Equal(new[] { "asthma", "allergy" }, profile.MedicalCodes);
        Assert.Equal("O+", profile.BloodType);
        Assert.Equal("0901234568", profile.Phone);
        Assert.Equal("0901234567", profile.EmergencyContactPhone);
        Assert.Equal("012345678901", profile.IdNumber);
        Assert.Equal("cert.pdf", profile.HealthCertFileName);
        Assert.True(profile.WaiverAccepted);
        Assert.Equal("confirmed", profile.Status);
    }

    [Fact]
    public void InvalidMedicalDeclarationPreservesContact()
    {
        var profile = Profile("invalid");
        Assert.Null(profile.MedicalCodes);
        Assert.Equal("0901234567", profile.EmergencyContactPhone);
    }

    [Theory]
    [InlineData(0, ContactLookupStatus.NotFound)]
    [InlineData(1, ContactLookupStatus.Found)]
    [InlineData(2, ContactLookupStatus.Ambiguous)]
    public async Task ReturnsContactOnlyForUniqueMatch(int count, ContactLookupStatus expected)
    {
        var handler = Handler(EventStaffRole.RaceStaff, _eventId);
        Guid? distance = count == 1 ? Guid.NewGuid() : null;
        var contact = Profile("[]");
        _registrations.LookupEmergencyContactsAsync(_eventId, "001", distance, default)
            .Returns(Enumerable.Repeat(contact, count).ToArray());
        var result = await handler.Handle(new(_eventId, " 001 ", distance), default);
        Assert.Equal(expected, result.Status);
        Assert.Equal(count == 1 ? contact : null, result.Contact);
    }
}
