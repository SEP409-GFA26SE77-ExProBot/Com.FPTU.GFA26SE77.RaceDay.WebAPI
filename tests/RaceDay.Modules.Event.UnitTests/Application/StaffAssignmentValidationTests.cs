using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class StaffAssignmentValidationTests
{
    private readonly IRaceCourseReadQuery _courses = Substitute.For<IRaceCourseReadQuery>();
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IOrganizerStaffRepository _profiles = Substitute.For<IOrganizerStaffRepository>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IMediator _mediator = Substitute.For<IMediator>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly IEmailSender _email = Substitute.For<IEmailSender>();
    private readonly StaffNotifier _notifier;
    private readonly CancellationToken _ct = CancellationToken.None;
    private readonly Guid _distanceId = Guid.NewGuid();
    private readonly RaceEvent _event;

    public StaffAssignmentValidationTests()
    {
        _event = RaceEvent.CreateDraft(Guid.NewGuid(), "Race", "Hanoi", new DateOnly(2027, 1, 1),
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@example.com", "0900000000"), 100);
        _currentUser.UserId.Returns(_event.OrganizerUserId);
        _events.GetByIdAsync(_event.Id, _ct).Returns(_event);
        _courses.GetAsync(_event.Id, _distanceId, _ct).Returns(new RaceCourseSnapshot(
            _event.Id, _distanceId, "10K", 10, [],
            [new("checkpoint", "Checkpoint 1", 2, 21, 105, "cp"), new("aid", "Aid station", 5, 21, 105, "aid")]));
        _staff.ListScheduleConflictsAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateOnly>(), Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<StaffScheduleConflict>());
        _notifier = new StaffNotifier(_email, new ConfigurationBuilder().Build(), _mediator, NullLogger<StaffNotifier>.Instance);
    }

    private AssignEventStaffCommandHandler AssignHandler()
        => new(_courses, _events, _staff, _profiles, _uow, _mediator, _currentUser, _notifier);

    private AssignEventStaffStationCommandHandler StationHandler()
        => new(_courses, _events, _staff, _profiles, _uow, _mediator, _currentUser, _notifier);

    private OrganizerStaff Profile(EventStaffRole role, Guid? organizerId = null, bool active = true)
    {
        var profile = TestStaff.Profile(role, organizerUserId: organizerId ?? _event.OrganizerUserId, userId: Guid.NewGuid(), active: active);
        _profiles.GetByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
        return profile;
    }

    private static AssignEventStaffRequest Body(OrganizerStaff profile, params string[] stationIds)
        => new(profile.Id, null, null, stationIds.Select(id => new StaffStationItemDto(id, null)).ToList());

    [Theory]
    [InlineData(EventStaffRole.RaceStaff, "duty:broom")]
    [InlineData(EventStaffRole.Photographer, "duty:float")]
    [InlineData(EventStaffRole.RaceStaff, null)]
    public async Task Assign_AcceptsRoleDutyAndUnassigned(EventStaffRole role, string? stationId)
    {
        var profile = Profile(role);
        var stations = stationId is null ? Array.Empty<string>() : [stationId];

        var result = await AssignHandler().Handle(new(_event.Id, Body(profile, stations)), _ct);

        Assert.Equal(stationId, result.StationId);
        Assert.Equal(profile.Id, result.OrganizerStaffId);
        Assert.Equal(profile.FullName, result.FullName);
        await _staff.Received(1).AddAsync(Arg.Is<EventStaffMember>(m => m.OrganizerStaffId == profile.Id && m.Role == role), _ct);
        await _uow.Received(1).SaveChangesAsync(_ct);
        await _email.Received(1).SendAsync(Arg.Is<EmailMessage>(m => m.To == profile.Email), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(EventStaffRole.RaceStaff, "duty:float")]
    [InlineData(EventStaffRole.RaceStaff, "duty:ops")]
    [InlineData(EventStaffRole.RaceStaff, "duty:checkin")]
    [InlineData(EventStaffRole.RaceStaff, "duty:kit")]
    [InlineData(EventStaffRole.Photographer, "duty:broom")]
    [InlineData(EventStaffRole.Photographer, "duty:static")]
    public async Task Assign_RejectsDisallowedDutyBeforeSaving(EventStaffRole role, string stationId)
    {
        var profile = Profile(role);

        await Assert.ThrowsAsync<DomainException>(() => AssignHandler().Handle(new(_event.Id, Body(profile, stationId)), _ct));

        await _staff.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Theory]
    [InlineData(EventStaffRole.RaceStaff)]
    [InlineData(EventStaffRole.Photographer)]
    public async Task Assign_RejectsMoreThanOneStation(EventStaffRole role)
    {
        var profile = Profile(role);
        var checkpoint = $"map:{_distanceId}:checkpoint";
        var duty = role == EventStaffRole.Photographer ? "duty:float" : "duty:broom";

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            AssignHandler().Handle(new(_event.Id, Body(profile, checkpoint, duty)), _ct));

        // Race staff: đúng 1 vị trí. Photographer: vị trí phụ chỉ được là checkpoint.
        Assert.Contains(role == EventStaffRole.Photographer ? "Vị trí phụ" : "1 vị trí", ex.Message);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Theory]
    [InlineData(true, EventStaffStatus.Active)]
    [InlineData(false, EventStaffStatus.Invited)]
    public async Task Assign_StatusFollowsProfile(bool profileActive, EventStaffStatus expected)
    {
        var profile = Profile(EventStaffRole.RaceStaff, active: profileActive);

        await AssignHandler().Handle(new(_event.Id, Body(profile)), _ct);

        await _staff.Received(1).AddAsync(Arg.Is<EventStaffMember>(m => m.Status == expected && m.UserId == profile.UserId), _ct);
    }

    [Fact]
    public async Task Assign_RejectsScheduleConflictWithEventName()
    {
        var profile = Profile(EventStaffRole.RaceStaff);
        _staff.ListScheduleConflictsAsync(profile.Id, _event.Id, _event.EventDate, _event.EventDate, Arg.Any<CancellationToken>())
            .Returns(new[] { new StaffScheduleConflict(profile.Id, Guid.NewGuid(), "Giải Đà Lạt", new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 1)) });

        var ex = await Assert.ThrowsAsync<DomainException>(() => AssignHandler().Handle(new(_event.Id, Body(profile)), _ct));

        Assert.Equal(StaffErrorCodes.ScheduleConflict, ex.Code);
        Assert.Contains("Giải Đà Lạt", ex.Message);
        Assert.Contains("31/12/2026 – 01/01/2027", ex.Message);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Assign_RejectsProfileOfAnotherOrganizer()
    {
        var profile = Profile(EventStaffRole.RaceStaff, organizerId: Guid.NewGuid());

        await Assert.ThrowsAsync<DomainException>(() => AssignHandler().Handle(new(_event.Id, Body(profile)), _ct));

        await _staff.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Assign_RejectsRemovedProfile()
    {
        var profile = Profile(EventStaffRole.RaceStaff);
        profile.Remove(DateTime.UtcNow);

        var ex = await Assert.ThrowsAsync<DomainException>(() => AssignHandler().Handle(new(_event.Id, Body(profile)), _ct));

        Assert.Equal(StaffErrorCodes.Removed, ex.Code);
    }

    [Fact]
    public async Task Assign_RejectsProfileAlreadyInEvent()
    {
        var profile = Profile(EventStaffRole.RaceStaff);
        _staff.GetOpenAssignmentAsync(_event.Id, profile.Id, Arg.Any<CancellationToken>())
            .Returns(TestStaff.Member(_event.Id, profile));

        var ex = await Assert.ThrowsAsync<DomainException>(() => AssignHandler().Handle(new(_event.Id, Body(profile)), _ct));

        Assert.Equal(StaffErrorCodes.AlreadyInEvent, ex.Code);
    }

    [Fact]
    public async Task Assign_UniqueViolationOnSave_IsConflict()
    {
        var profile = Profile(EventStaffRole.RaceStaff);
        _uow.SaveChangesAsync(_ct).ThrowsAsync(new InvalidOperationException("save", new FakePostgresException("23505")));

        var ex = await Assert.ThrowsAsync<StaffConflictException>(() => AssignHandler().Handle(new(_event.Id, Body(profile)), _ct));

        Assert.Equal(StaffErrorCodes.AlreadyInEvent, ex.Code);
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Theory]
    [InlineData(EventStaffRole.RaceStaff)]
    [InlineData(EventStaffRole.Photographer)]
    public async Task ChangeStation_AcceptsCheckpointAndRejectsSupportStation(EventStaffRole role)
    {
        var member = ExistingStaff(role);

        var checkpoint = $"map:{_distanceId}:checkpoint";
        var result = await StationHandler().Handle(new(_event.Id, member.Id, new(null, null, [new(checkpoint, "Checkpoint 1")])), _ct);
        Assert.Equal(checkpoint, result.StationId);

        var aid = $"map:{_distanceId}:aid";
        await Assert.ThrowsAsync<DomainException>(() => StationHandler().Handle(
            new(_event.Id, member.Id, new(null, null, [new(aid, "Aid station")])), _ct));
        Assert.Equal(checkpoint, member.StationId);
    }

    [Fact]
    public async Task ChangeStation_EmailsOnlyWhenStationChanges()
    {
        var member = ExistingStaff(EventStaffRole.RaceStaff, "duty:broom", "Xe quét");

        await StationHandler().Handle(new(_event.Id, member.Id, new("duty:broom", "Xe quét", null)), _ct);
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);

        var checkpoint = $"map:{_distanceId}:checkpoint";
        await StationHandler().Handle(new(_event.Id, member.Id, new(checkpoint, "Checkpoint 1", null)), _ct);
        await _email.Received(1).SendAsync(Arg.Any<EmailMessage>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChangeStation_KeepsLegacyStationWhenRejectingNewDuty()
    {
        var member = ExistingStaff(EventStaffRole.RaceStaff, "duty:ops", "Operations");

        await Assert.ThrowsAsync<DomainException>(() => StationHandler().Handle(
            new(_event.Id, member.Id, new(null, null, [new("duty:float", null)])), _ct));

        Assert.Equal("duty:ops", member.StationId);
        Assert.Equal("Operations", member.StationLabel);
    }

    private EventStaffMember ExistingStaff(EventStaffRole role, string? stationId = null, string? stationLabel = null)
    {
        var profile = Profile(role);
        var member = TestStaff.Member(_event.Id, profile, stationId, stationLabel);
        _staff.GetByIdAsync(member.Id, _ct).Returns(member);
        return member;
    }
}

/// <summary>Giả lập PostgresException: StaffDbErrors chỉ đọc thuộc tính SqlState.</summary>
internal sealed class FakePostgresException(string sqlState) : Exception("duplicate key value violates unique constraint")
{
    public string SqlState { get; } = sqlState;
}
