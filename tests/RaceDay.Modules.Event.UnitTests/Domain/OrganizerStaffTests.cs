using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

public class OrganizerStaffTests
{
    private static readonly Guid OrganizerA = Guid.NewGuid();
    private static readonly Guid OrganizerB = Guid.NewGuid();

    [Fact]
    public void Create_NormalizesEmail_StartsInvited()
    {
        var profile = OrganizerStaff.Create(OrganizerA, "  An.Nguyen@Gmail.COM ", EventStaffRole.Photographer, " An ", " 0900 ");

        Assert.Equal("an.nguyen@gmail.com", profile.Email);
        Assert.Equal(OrganizerStaffStatus.Invited, profile.Status);
        Assert.Equal(EventStaffRole.Photographer, profile.Role);
        Assert.Equal("An", profile.FullName);
        Assert.Null(profile.UserId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("local.abc@staff.raceday.local")]
    public void Create_RejectsMissingOrInternalEmail(string email)
    {
        Assert.Throws<DomainException>(() => OrganizerStaff.Create(OrganizerA, email, EventStaffRole.RaceStaff, "An", null));
    }

    [Fact]
    public void Activate_OnlyFromInvited_KeepsFirstActivation()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, active: false);
        var first = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.True(profile.Activate(first));
        Assert.False(profile.Activate(first.AddDays(1)));
        Assert.Equal(OrganizerStaffStatus.Active, profile.Status);
        Assert.Equal(first, profile.ActivatedAtUtc);
    }

    [Fact]
    public void Remove_ThenRestore_ReturnsToActiveWhenActivatedBefore()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, userId: Guid.NewGuid());

        profile.Remove(DateTime.UtcNow);
        Assert.True(profile.IsRemoved);
        Assert.NotNull(profile.RemovedAtUtc);
        Assert.Throws<DomainException>(() => profile.UpdateProfile("X", null));

        profile.Restore();
        Assert.Equal(OrganizerStaffStatus.Active, profile.Status);
        Assert.Null(profile.RemovedAtUtc);
    }

    [Fact]
    public void Restore_NeverActivated_GoesBackToInvited()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, active: false);
        profile.Remove(DateTime.UtcNow);

        profile.Restore();

        Assert.Equal(OrganizerStaffStatus.Invited, profile.Status);
        Assert.Throws<DomainException>(() => profile.Restore());
    }

    [Fact]
    public void CreateFromReleased_ReusesAccountAndRole()
    {
        var userId = Guid.NewGuid();
        var released = TestStaff.Profile(EventStaffRole.Photographer, "Cũ", "x@test.vn", OrganizerA, userId);
        released.Remove(DateTime.UtcNow);

        var profile = OrganizerStaff.CreateFromReleased(OrganizerB, released, "Mới", "0911");

        Assert.Equal(OrganizerB, profile.OrganizerUserId);
        Assert.Equal(userId, profile.UserId);
        Assert.Equal(EventStaffRole.Photographer, profile.Role);
        Assert.Equal("x@test.vn", profile.Email);
        Assert.Equal("Mới", profile.FullName);
        Assert.Equal(OrganizerStaffStatus.Active, profile.Status);
        Assert.Equal(released.ActivatedAtUtc, profile.ActivatedAtUtc);
        Assert.NotEqual(released.Id, profile.Id);
    }

    [Fact]
    public void CreateFromReleased_NeverLoggedIn_StaysInvited()
    {
        var released = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: OrganizerA, userId: Guid.NewGuid(), active: false);
        released.Remove(DateTime.UtcNow);

        var profile = OrganizerStaff.CreateFromReleased(OrganizerB, released, "Mới", null);

        Assert.Equal(OrganizerStaffStatus.Invited, profile.Status);
    }

    [Fact]
    public void CreateFromReleased_RejectsSameOrganizerOrNotRemovedOrNoAccount()
    {
        var active = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: OrganizerA, userId: Guid.NewGuid());
        Assert.Throws<DomainException>(() => OrganizerStaff.CreateFromReleased(OrganizerB, active, "Mới", null));

        active.Remove(DateTime.UtcNow);
        Assert.Throws<DomainException>(() => OrganizerStaff.CreateFromReleased(OrganizerA, active, "Mới", null));

        var noAccount = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: OrganizerA);
        noAccount.Remove(DateTime.UtcNow);
        Assert.Throws<DomainException>(() => OrganizerStaff.CreateFromReleased(OrganizerB, noAccount, "Mới", null));
    }

    [Fact]
    public void UpdateProfile_ChangesEmailOnlyForPlaceholder()
    {
        var real = TestStaff.Profile(EventStaffRole.RaceStaff, email: "real@test.vn");
        Assert.Throws<DomainException>(() => real.UpdateProfile("An", null, "other@test.vn"));
        real.UpdateProfile("An Mới", "0900", "REAL@test.vn");
        Assert.Equal("real@test.vn", real.Email);
        Assert.Equal("An Mới", real.FullName);

        var legacy = TestStaff.Profile(EventStaffRole.RaceStaff);
        typeof(OrganizerStaff).GetProperty(nameof(OrganizerStaff.Email))!
            .SetValue(legacy, "conflict.123@staff.raceday.local");
        Assert.True(legacy.HasConflictEmail);
        Assert.Throws<DomainException>(() => legacy.UpdateProfile("An", null, "local.1@staff.raceday.local"));
        legacy.UpdateProfile("An", null, "fixed@test.vn");
        Assert.Equal("fixed@test.vn", legacy.Email);
        Assert.False(legacy.HasPlaceholderEmail);
    }

    [Theory]
    [InlineData(true, EventStaffStatus.Active)]
    [InlineData(false, EventStaffStatus.Invited)]
    public void Assign_TakesRoleUserAndStatusFromProfile(bool active, EventStaffStatus expected)
    {
        var userId = Guid.NewGuid();
        var profile = TestStaff.Profile(EventStaffRole.Photographer, userId: userId, active: active);

        var member = EventStaffMember.Assign(Guid.NewGuid(), profile);

        Assert.Equal(profile.Id, member.OrganizerStaffId);
        Assert.Equal(EventStaffRole.Photographer, member.Role);
        Assert.Equal(userId, member.UserId);
        Assert.Equal(expected, member.Status);
    }

    [Fact]
    public void Assign_RejectsRemovedProfile()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff);
        profile.Remove(DateTime.UtcNow);

        Assert.Throws<DomainException>(() => EventStaffMember.Assign(Guid.NewGuid(), profile));
    }

    [Theory]
    [InlineData(EventStaffRole.RaceStaff)]
    [InlineData(EventStaffRole.Photographer)]
    public void Assign_AllowsAtMostOneStation(EventStaffRole role)
    {
        var profile = TestStaff.Profile(role);

        Assert.Throws<DomainException>(() => EventStaffMember.Assign(Guid.NewGuid(), profile,
            [new StaffStationAssignment("map:a:cp1", "CP1"), new StaffStationAssignment("map:a:cp2", "CP2")]));

        var member = EventStaffMember.Assign(Guid.NewGuid(), profile, [new StaffStationAssignment("map:a:cp1", "CP1")]);
        Assert.Equal("map:a:cp1", member.StationId);
    }

    [Theory]
    // Giải A 10/01–12/01 so với giải B
    [InlineData("2027-01-12", null, true)]           // chạm ngày cuối
    [InlineData("2027-01-09", "2027-01-10", true)]   // chạm ngày đầu
    [InlineData("2027-01-11", null, true)]           // nằm trong
    [InlineData("2027-01-08", "2027-01-15", true)]   // bao trùm
    [InlineData("2027-01-13", "2027-01-14", false)]  // sau
    [InlineData("2027-01-07", "2027-01-09", false)]  // trước
    public void Schedule_OverlapIsInclusive(string bStart, string? bEnd, bool expected)
    {
        var aStart = new DateOnly(2027, 1, 10);
        DateOnly? aEnd = new DateOnly(2027, 1, 12);
        var start = DateOnly.Parse(bStart);
        DateOnly? end = bEnd is null ? null : DateOnly.Parse(bEnd);

        Assert.Equal(expected, StaffSchedule.Overlaps(aStart, aEnd, start, end));
        Assert.Equal(expected, StaffSchedule.Overlaps(start, end, aStart, aEnd));
    }

    [Fact]
    public void Schedule_NotEndedUsesLastDay()
    {
        var today = new DateOnly(2027, 1, 11);

        Assert.True(StaffSchedule.NotEnded(new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 11), today));
        Assert.True(StaffSchedule.NotEnded(new DateOnly(2027, 1, 11), null, today));
        Assert.False(StaffSchedule.NotEnded(new DateOnly(2027, 1, 10), null, today));
        Assert.Equal(new DateOnly(2027, 1, 10), StaffSchedule.LastDay(new DateOnly(2027, 1, 10), null));
        Assert.False(StaffSchedule.BlocksSchedule(RaceEventStatus.Cancelled));
        Assert.True(StaffSchedule.BlocksSchedule(RaceEventStatus.Rejected));
    }
}
