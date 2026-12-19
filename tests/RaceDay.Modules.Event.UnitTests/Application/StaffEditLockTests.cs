using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Giải đã bắt đầu thì không thêm / đổi vị trí / gỡ nhân sự, không sửa hồ sơ hay xoá nhân sự đang làm.</summary>
public sealed class StaffEditLockTests
{
    private readonly IRaceCourseReadQuery _courses = Substitute.For<IRaceCourseReadQuery>();
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IOrganizerStaffRepository _profiles = Substitute.For<IOrganizerStaffRepository>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IMediator _mediator = Substitute.For<IMediator>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly StaffNotifier _notifier;
    private readonly Guid _organizer = Guid.NewGuid();
    private readonly CancellationToken _ct = CancellationToken.None;

    public StaffEditLockTests()
    {
        _currentUser.UserId.Returns(_organizer);
        _staff.ListScheduleConflictsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<StaffScheduleConflict>());
        _notifier = new StaffNotifier(Substitute.For<IEmailSender>(), new ConfigurationBuilder().Build(), _mediator,
            NullLogger<StaffNotifier>.Instance);
    }

    private static DateOnly TodayVn => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private RaceEvent Race(DateOnly date, TimeOnly? start = null)
    {
        var race = RaceEvent.CreateDraft(_organizer, "Race", "Hanoi", date,
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@example.com", "0900000000"), 100, startTime: start);
        _events.GetByIdAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        return race;
    }

    private OrganizerStaff Profile()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: _organizer, userId: Guid.NewGuid());
        _profiles.GetByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
        return profile;
    }

    private EventStaffMember Member(RaceEvent race, OrganizerStaff profile)
    {
        var member = TestStaff.Member(race.Id, profile, "duty:broom");
        _staff.GetByIdAsync(member.Id, Arg.Any<CancellationToken>()).Returns(member);
        return member;
    }

    private static async Task AssertLocked(Func<Task> act)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(act);
        Assert.Equal(StaffEditLock.ErrorCode, ex.Code);
    }

    // ---------- Thời điểm bắt đầu ----------

    [Fact]
    public void HasStarted_FromEarliestGunTime_VietnamTime()
    {
        var date = new DateOnly(2027, 3, 1);
        var gun = new TimeOnly(5, 30);
        // 05:30 giờ VN = 22:30 UTC hôm trước.
        var startUtc = new DateTime(2027, 2, 28, 22, 30, 0, DateTimeKind.Utc);

        Assert.Equal(startUtc, StaffEditLock.StartsAtUtc(date, gun));
        Assert.False(StaffEditLock.HasStarted(RaceEventStatus.Closed, date, gun, startUtc.AddSeconds(-1)));
        Assert.True(StaffEditLock.HasStarted(RaceEventStatus.Closed, date, gun, startUtc));
    }

    [Fact]
    public void HasStarted_NoStartTime_UsesMidnight_AndCompletedAlwaysLocked()
    {
        var date = new DateOnly(2027, 3, 1);
        Assert.True(StaffEditLock.HasStarted(RaceEventStatus.Closed, date, null, new DateTime(2027, 2, 28, 17, 0, 0, DateTimeKind.Utc)));
        Assert.True(StaffEditLock.HasStarted(RaceEventStatus.Completed, date, null, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task LockQuery_ReportsLockedAfterStart_AndOpenBefore()
    {
        var started = Race(TodayVn.AddDays(-1));
        var upcoming = Race(TodayVn.AddDays(10), new TimeOnly(6, 0));
        var handler = new GetEventStaffLockQueryHandler(_events, _currentUser);

        var lockedDto = await handler.Handle(new(started.Id), _ct);
        var openDto = await handler.Handle(new(upcoming.Id), _ct);

        Assert.True(lockedDto.Locked);
        Assert.NotNull(lockedDto.Reason);
        Assert.False(openDto.Locked);
        Assert.Null(openDto.Reason);
    }

    // ---------- Phân công trong giải ----------

    [Fact]
    public async Task Assign_ChangeStation_Revoke_BlockedOnceStarted()
    {
        var race = Race(TodayVn.AddDays(-1));
        var profile = Profile();
        var member = Member(race, Profile());

        await AssertLocked(() => new AssignEventStaffCommandHandler(_courses, _events, _staff, _profiles, _uow, _mediator, _currentUser, _notifier)
            .Handle(new(race.Id, new AssignEventStaffRequest(profile.Id, null, null)), _ct));
        await AssertLocked(() => new AssignEventStaffStationCommandHandler(_courses, _events, _staff, _profiles, _uow, _mediator, _currentUser, _notifier)
            .Handle(new(race.Id, member.Id, new AssignEventStaffStationRequest(null, null)), _ct));
        await AssertLocked(() => new RevokeEventStaffCommandHandler(_events, _staff, _profiles, _uow, _currentUser, _notifier)
            .Handle(new(race.Id, member.Id), _ct));

        Assert.Equal("duty:broom", member.StationId);
        Assert.NotEqual(EventStaffStatus.Revoked, member.Status);
        await _uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Revoke_AllowedBeforeStart()
    {
        var race = Race(TodayVn.AddDays(10), new TimeOnly(6, 0));
        var member = Member(race, Profile());

        await new RevokeEventStaffCommandHandler(_events, _staff, _profiles, _uow, _currentUser, _notifier)
            .Handle(new(race.Id, member.Id), _ct);

        Assert.Equal(EventStaffStatus.Revoked, member.Status);
    }

    [Fact]
    public async Task LockUsesEarliestDistanceStart_WhenDistancesLoaded()
    {
        // Ngày thi đấu là hôm nay, giờ của giải 23:59 nhưng cự ly xuất phát 00:00 → đã bắt đầu.
        var race = Race(TodayVn, new TimeOnly(23, 59));
        race.ReplaceDistances([EventDistance.Create(race.Id, "5K", 5, 100, 0m, startAt: TimeOnly.MinValue)]);
        _events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var dto = await new GetEventStaffLockQueryHandler(_events, _currentUser).Handle(new(race.Id), _ct);

        Assert.True(dto.Locked);
    }

    // ---------- Hồ sơ nhân sự đang làm ở giải đã bắt đầu ----------

    private StaffAssignmentWithEvent OnDuty(OrganizerStaff profile, RaceEventStatus status = RaceEventStatus.Closed)
        => new(TestStaff.Member(Guid.NewGuid(), profile), "Giải đang chạy", status, TodayVn, null, TimeOnly.MinValue);

    [Fact]
    public async Task UpdateAndRemoveProfile_BlockedWhileOnDuty()
    {
        var profile = Profile();
        var duty = new[] { OnDuty(profile) };
        _staff.ListOpenByProfilesWithEventsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(duty);
        _staff.ListByProfileWithEventsAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(duty);

        await AssertLocked(() => new UpdateOrganizerStaffCommandHandler(_profiles, _staff, _uow, _mediator, _currentUser)
            .Handle(new(profile.Id, new UpdateOrganizerStaffRequest("Tên mới", null)), _ct));
        await AssertLocked(() => new RemoveOrganizerStaffCommandHandler(_profiles, _staff, _uow, _mediator, _currentUser,
                NullLogger<RemoveOrganizerStaffCommandHandler>.Instance)
            .Handle(new(profile.Id), _ct));

        Assert.False(profile.IsRemoved);
        Assert.NotEqual("Tên mới", profile.FullName);
    }

    [Theory]
    [InlineData(RaceEventStatus.Cancelled)]
    [InlineData(RaceEventStatus.Completed)]
    public void IsOnDuty_IgnoresCancelledAndCompletedEvents(RaceEventStatus status)
    {
        Assert.False(StaffEditLock.IsOnDuty(OnDuty(Profile(), status), DateTime.UtcNow));
        Assert.True(StaffEditLock.IsOnDuty(OnDuty(Profile()), DateTime.UtcNow));
    }
}
