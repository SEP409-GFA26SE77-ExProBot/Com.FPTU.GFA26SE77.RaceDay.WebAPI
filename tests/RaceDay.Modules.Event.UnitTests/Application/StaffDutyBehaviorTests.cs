using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class StaffDutyBehaviorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Kit_photos_require_staff_attendance_but_keep_runners_own_access(bool resolution)
    {
        var runnerId = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Duty", "Da Nang", DateOnly.FromDateTime(DateTime.UtcNow),
            new GeoPoint(16, 108), OrganizerInfo.Create("BTC", "org@test.vn", "0900000000"), 10);
        var registration = EventRegistration.Create(race.Id, Guid.NewGuid(), runnerId, "Runner", "runner@test.vn", "0901234567",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        var registrations = Substitute.For<IEventRegistrationRepository>();
        registrations.GetByIdAsync(registration.Id, default).Returns(registration);
        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, default).Returns(race);
        var current = Substitute.For<ICurrentUserAccessor>();
        var duty = Substitute.For<IStaffDutyQuery>();
        var behavior = new StaffDutyBehavior<GetKitPhotoQuery, string>(duty, current, events, registrations);
        var request = new GetKitPhotoQuery(registration.Id, resolution);
        current.UserId.Returns(runnerId);
        Assert.Equal("photo", await behavior.Handle(request, () => Task.FromResult("photo"), default));
        await duty.DidNotReceiveWithAnyArgs().GetCheckedInAtAsync(default, default, default);
        current.UserId.Returns(staffId);
        await Assert.ThrowsAsync<DomainException>(() => behavior.Handle(request, () => Task.FromResult("photo"), default));
        duty.GetCheckedInAtAsync(race.Id, staffId, default).Returns(DateTimeOffset.UtcNow);
        Assert.Equal("photo", await behavior.Handle(request, () => Task.FromResult("photo"), default));
    }

    [Theory]
    [InlineData("preview")]
    [InlineData("check-in")]
    [InlineData("kit")]
    [InlineData("roster")]
    [InlineData("profiles")]
    [InlineData("emergency")]
    [InlineData("support")]
    [InlineData("resolve")]
    public async Task Operational_requests_lock_before_attendance_and_after_checkout(string kind)
    {
        var organizer = Guid.NewGuid();
        var staffId = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(organizer, "Duty", "Da Nang", DateOnly.FromDateTime(DateTime.UtcNow),
            new GeoPoint(16, 108), OrganizerInfo.Create("BTC", "org@test.vn", "0900000000"), 10);
        var duty = Substitute.For<IStaffDutyQuery>();
        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, default).Returns(race);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(staffId);
        var behavior = new StaffDutyBehavior<object, string>(duty, current, events, Substitute.For<IEventRegistrationRepository>());
        object request = kind switch {
            "preview" => new PreviewCheckInQuery(race.Id, "001", null),
            "check-in" => new CheckInRegistrationCommand(race.Id, "001", null),
            "kit" => new ConfirmKitCollectedCommand(race.Id, Guid.NewGuid()),
            "roster" => new ListEventCheckInsQuery(race.Id),
            "profiles" => new ListEventRegistrationsQuery(race.Id),
            "emergency" => new LookupEmergencyContactQuery(race.Id, "001", null),
            "support" => new ListKitSupportQuery(race.Id),
            _ => new ResolveKitSupportCommand(race.Id, Guid.NewGuid(), "verified", null)
        };
        var calls = 0;
        Task<string> Next() { calls++; return Task.FromResult("allowed"); }
        var blocked = await Assert.ThrowsAsync<DomainException>(() => behavior.Handle(request, Next, default));
        Assert.Equal("STAFF_CHECK_IN_REQUIRED", blocked.Code);
        Assert.Equal(0, calls);
        duty.GetCheckedInAtAsync(race.Id, staffId, default).Returns(DateTimeOffset.UtcNow);
        Assert.Equal("allowed", await behavior.Handle(request, Next, default));
        duty.GetCheckedInAtAsync(race.Id, staffId, default).Returns((DateTimeOffset?)null);
        await Assert.ThrowsAsync<DomainException>(() => behavior.Handle(request, Next, default));
        Assert.Equal(1, calls);
        current.UserId.Returns(organizer);
        Assert.Equal("allowed", await behavior.Handle(request, Next, default));
        current.UserId.Returns(staffId);
        current.IsAdmin.Returns(true);
        Assert.Equal("allowed", await behavior.Handle(request, Next, default));
    }
}
