using NSubstitute;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Positioning.Application;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Positioning.UnitTests;

public sealed class StaffDutyTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-30T00:00:00Z");
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void Common_window_has_both_bounds_and_does_not_require_race_start(int minutes, bool allowed)
    {
        var race = new EventOrganizerAccessInfo(Guid.NewGuid(), Guid.NewGuid(), "Approved", "Race",
            StartsAtUtc: Now.AddDays(5), StaffCheckInOpensAtUtc: Now, StaffCheckInClosesAtUtc: Now.AddHours(1));
        if (allowed) StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutes));
        else Assert.Throws<DomainException>(() => StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutes)));
    }
    [Theory]
    [InlineData(-72 * 60 - 1, false)]
    [InlineData(-72 * 60, true)]
    [InlineData(-60, true)]
    [InlineData(48 * 60, true)]
    public void Attendance_opens_three_days_before_the_start_and_has_no_closing_time(int minutesFromStart, bool allowed)
    {
        // The runner window is long over or not open yet: it must not close staff attendance.
        var race = new EventOrganizerAccessInfo(Guid.NewGuid(), Guid.NewGuid(), "Approved", "Race",
            StartsAtUtc: Now, StaffCheckInOpensAtUtc: Now.AddHours(-3), StaffCheckInClosesAtUtc: Now);
        if (allowed) StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutesFromStart));
        else Assert.Throws<DomainException>(() => StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutesFromStart)));
    }
    [Theory]
    [InlineData(0, true)]
    [InlineData(61, false)]
    [InlineData(120, true)]
    [InlineData(180, true)]
    [InlineData(181, false)]
    public void Own_window_of_a_distance_opens_attendance_beside_the_common_window(int minutes, bool allowed)
    {
        var race = new EventOrganizerAccessInfo(Guid.NewGuid(), Guid.NewGuid(), "InProgress", "Race",
            StaffCheckInOpensAtUtc: Now, StaffCheckInClosesAtUtc: Now.AddHours(1),
            DistanceCheckIns: [new EventCheckInWindow(Now.AddHours(2), Now.AddHours(3))]);
        if (allowed) StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutes));
        else Assert.Throws<DomainException>(() => StaffCheckInRules.EnsureOpen(race, Now.AddMinutes(minutes)));
    }
    [Theory]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    [InlineData("Suspended")]
    public void Common_window_never_reopens_terminal_events(string status)
    {
        var race = new EventOrganizerAccessInfo(Guid.NewGuid(), Guid.NewGuid(), status, "Race",
            StaffCheckInOpensAtUtc: Now, StaffCheckInClosesAtUtc: Now.AddHours(1),
            DistanceCheckIns: [new EventCheckInWindow(Now, Now.AddHours(1))]);
        Assert.Throws<DomainException>(() => StaffCheckInRules.EnsureOpen(race, Now));
    }
    [Fact]
    public async Task Duty_is_event_scoped_requires_assignment_and_expires_or_revokes()
    {
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var organizers = Substitute.For<IEventOrganizerAccessQuery>();
        organizers.GetAsync(eventId, default).Returns(new EventOrganizerAccessInfo(eventId, Guid.NewGuid(), "Approved", "Race"));
        var staff = Substitute.For<IEventPositioningAccessQuery>();
        staff.ListActiveAsync(eventId, userId, default).Returns([new PositioningStaffAssignment(Guid.NewGuid(), userId, "Staff", "race-staff", [])]);
        var store = Substitute.For<IStaffCheckInStore>();
        var duty = new StaffDutyQuery(new PositioningAccess(organizers, staff), store, new Clock());
        Assert.Null(await duty.GetCheckedInAtAsync(eventId, userId, default));
        store.GetAsync(eventId, userId, default).Returns(Now.AddMinutes(-10));
        Assert.NotNull(await duty.GetCheckedInAtAsync(eventId, userId, default));
        Assert.Null(await duty.GetCheckedInAtAsync(Guid.NewGuid(), userId, default));
        store.GetAsync(eventId, userId, default).Returns(Now.AddHours(-24));
        Assert.Null(await duty.GetCheckedInAtAsync(eventId, userId, default));
        store.GetAsync(eventId, userId, default).Returns(Now.AddMinutes(1));
        Assert.Null(await duty.GetCheckedInAtAsync(eventId, userId, default));
        store.GetAsync(eventId, userId, default).Returns(Now);
        staff.ListActiveAsync(eventId, userId, default).Returns([]);
        Assert.Null(await duty.GetCheckedInAtAsync(eventId, userId, default));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Own_status_returns_the_same_event_and_user_attendance(bool active)
    {
        var query = NSubstitute.Substitute.For<RaceDay.Shared.Application.Abstractions.IStaffDutyQuery>();
        var eventId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        query.GetCheckedInAtAsync(eventId, userId, default).Returns(active ? Now : (DateTimeOffset?)null);
        var status = await new GetMyStaffDutyQueryHandler(query).Handle(new(eventId, userId), default);
        Assert.Equal(active, status.CheckedIn);
        Assert.Equal(active ? Now : (DateTimeOffset?)null, status.CheckedInAtUtc);
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => Now; }
}
