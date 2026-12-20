using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Iam.Application.Users.LockUser;
using RaceDay.Modules.Iam.Application.Users.ProvisionStaff;
using RaceDay.Modules.Iam.Application.Users.UnlockUser;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Time;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class OrganizerStaffHandlerTests
{
    private readonly IOrganizerStaffRepository _profiles = Substitute.For<IOrganizerStaffRepository>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IMediator _mediator = Substitute.For<IMediator>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly IEmailSender _email = Substitute.For<IEmailSender>();
    private readonly StaffNotifier _notifier;
    private readonly Guid _me = Guid.NewGuid();
    private readonly Guid _other = Guid.NewGuid();
    private readonly CancellationToken _ct = CancellationToken.None;

    public OrganizerStaffHandlerTests()
    {
        _currentUser.UserId.Returns(_me);
        _profiles.ListRemovedByEmailAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Array.Empty<OrganizerStaff>());
        _staff.ListOpenByProfilesWithEventsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<StaffAssignmentWithEvent>());
        _staff.ListByProfileWithEventsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<StaffAssignmentWithEvent>());
        _notifier = new StaffNotifier(_email, new ConfigurationBuilder().Build(), _mediator, NullLogger<StaffNotifier>.Instance);
    }

    private LookupOrganizerStaffQueryHandler Lookup() => new(_profiles, _staff, _events, _mediator, _currentUser);

    private CreateOrganizerStaffCommandHandler Create() => new(_profiles, _staff, _uow, _mediator, _currentUser, _notifier,
        NullLogger<CreateOrganizerStaffCommandHandler>.Instance);

    private RemoveOrganizerStaffCommandHandler Remove() => new(_profiles, _staff, _uow, _mediator, _currentUser,
        NullLogger<RemoveOrganizerStaffCommandHandler>.Instance);

    private RestoreOrganizerStaffCommandHandler Restore() => new(_profiles, _staff, _uow, _mediator, _currentUser,
        NullLogger<RestoreOrganizerStaffCommandHandler>.Instance);

    private OrganizerStaff Removed(Guid organizerId, string email, Guid? userId, bool registered = true)
    {
        var profile = TestStaff.Profile(EventStaffRole.Photographer, "Cũ", email, organizerId, userId);
        profile.Remove(DateTime.UtcNow);
        if (registered)
        {
            _profiles.GetByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
        }

        return profile;
    }

    private static CreateOrganizerStaffRequest Body(string email = "x@test.vn", string role = "race-staff")
        => new(email, "Nguyễn Văn X", "0900000000", role);

    private static InvalidOperationException UniqueViolation()
        => new("save failed", new FakePostgresException("23505"));

    // ---------- Lookup ----------

    [Fact]
    public async Task Lookup_Found_WhenMine()
    {
        var mine = TestStaff.Profile(EventStaffRole.RaceStaff, email: "x@test.vn", organizerUserId: _me);
        _profiles.GetHolderByEmailAsync("x@test.vn", _ct).Returns(mine);

        var result = await Lookup().Handle(new(" X@Test.vn ", null), _ct);

        Assert.Equal("found", result.Status);
        Assert.Equal(mine.Id, result.Staff!.Id);
        Assert.Equal("race-staff", result.Role);
    }

    [Fact]
    public async Task Lookup_Found_ReportsAlreadyInEventAndConflicts()
    {
        var race = RaceEvent.CreateDraft(_me, "Race", "Hanoi", new DateOnly(2027, 1, 1),
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@example.com", "0900000000"), 100);
        _events.GetByIdAsync(race.Id, _ct).Returns(race);
        var mine = TestStaff.Profile(EventStaffRole.RaceStaff, email: "x@test.vn", organizerUserId: _me);
        _profiles.GetHolderByEmailAsync("x@test.vn", _ct).Returns(mine);
        _staff.ListScheduleConflictsAsync(mine.Id, race.Id, race.EventDate, race.EventDate, _ct)
            .Returns(new[] { new StaffScheduleConflict(mine.Id, Guid.NewGuid(), "Giải khác", race.EventDate, null) });

        var result = await Lookup().Handle(new("x@test.vn", race.Id), _ct);

        Assert.Equal("found", result.Status);
        Assert.False(result.AlreadyInEvent);
        Assert.Equal("Giải khác", Assert.Single(result.Conflicts).EventName);
    }

    [Fact]
    public async Task Lookup_Taken_WhenHeldByAnotherOrganizer_HidesProfile()
    {
        _profiles.GetHolderByEmailAsync("x@test.vn", _ct)
            .Returns(TestStaff.Profile(EventStaffRole.RaceStaff, email: "x@test.vn", organizerUserId: _other));

        var result = await Lookup().Handle(new("x@test.vn", null), _ct);

        Assert.Equal("taken", result.Status);
        Assert.Null(result.Staff);
        Assert.Null(result.Role);
    }

    [Fact]
    public async Task Lookup_Removed_WhenMyRemovedProfile()
    {
        var mine = Removed(_me, "x@test.vn", Guid.NewGuid());
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { mine });

        var result = await Lookup().Handle(new("x@test.vn", null), _ct);

        Assert.Equal("removed", result.Status);
        Assert.Equal(mine.Id, result.Staff!.Id);
    }

    [Fact]
    public async Task Lookup_Released_WhenAnotherOrganizerRemovedIt()
    {
        var released = Removed(_other, "x@test.vn", Guid.NewGuid());
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { released });

        var result = await Lookup().Handle(new("x@test.vn", null), _ct);

        Assert.Equal("released", result.Status);
        Assert.Null(result.Staff);
        Assert.Equal("photographer", result.Role);
    }

    [Fact]
    public async Task Lookup_NotFound_WhenRemovedAccountIsHeldElsewhereOrMissing()
    {
        var userId = Guid.NewGuid();
        var released = Removed(_other, "x@test.vn", userId);
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { released });
        _profiles.GetHolderByUserIdAsync(userId, _ct)
            .Returns(TestStaff.Profile(EventStaffRole.Photographer, organizerUserId: Guid.NewGuid(), userId: userId));

        Assert.Equal("not_found", (await Lookup().Handle(new("x@test.vn", null), _ct)).Status);
        Assert.Equal("not_found", (await Lookup().Handle(new("new@test.vn", null), _ct)).Status);
        await Assert.ThrowsAsync<DomainException>(() => Lookup().Handle(new("not-an-email", null), _ct));
    }

    // ---------- Create ----------

    [Fact]
    public async Task Create_Released_ReusesAccountAndAlwaysUnlocks()
    {
        var userId = Guid.NewGuid();
        var released = Removed(_other, "x@test.vn", userId);
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { released });

        var result = await Create().Handle(new(Body(role: "race-staff")), _ct);

        Assert.True(result.Reused);
        Assert.Null(result.Password);
        Assert.Equal("photographer", result.Staff.Role);
        Assert.Equal(userId, result.Staff.UserId);
        await _profiles.Received(1).AddAsync(
            Arg.Is<OrganizerStaff>(p => p.OrganizerUserId == _me && p.UserId == userId && p.Role == EventStaffRole.Photographer), _ct);
        await _mediator.DidNotReceive().Send(Arg.Any<ProvisionStaffAccountCommand>(), Arg.Any<CancellationToken>());
        await _mediator.Received(1).Send(Arg.Is<UnlockUserCommand>(c => c.UserId == userId), Arg.Any<CancellationToken>());
        await _email.Received(1).SendAsync(Arg.Is<EmailMessage>(m => m.To == "x@test.vn"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_Released_UnlockFailureDoesNotFailRequest()
    {
        var userId = Guid.NewGuid();
        var removedProfile = Removed(_other, "x@test.vn", userId);
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { removedProfile });
        _mediator.Send(Arg.Any<UnlockUserCommand>(), Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("iam down"));

        var result = await Create().Handle(new(Body()), _ct);

        Assert.True(result.Reused);
        await _uow.Received(1).SaveChangesAsync(_ct);
    }

    [Fact]
    public async Task Create_EmailHeldByAnotherOrganizer_IsConflict()
    {
        _profiles.GetHolderByEmailAsync("x@test.vn", _ct)
            .Returns(TestStaff.Profile(EventStaffRole.RaceStaff, email: "x@test.vn", organizerUserId: _other));

        var ex = await Assert.ThrowsAsync<StaffConflictException>(() => Create().Handle(new(Body()), _ct));

        Assert.Equal(StaffErrorCodes.EmailTaken, ex.Code);
        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Create_MyRemovedProfile_AsksToRestore()
    {
        var removedProfile = Removed(_me, "x@test.vn", Guid.NewGuid());
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { removedProfile });

        var ex = await Assert.ThrowsAsync<DomainException>(() => Create().Handle(new(Body()), _ct));

        Assert.Equal(StaffErrorCodes.Removed, ex.Code);
    }

    [Fact]
    public async Task Create_New_ProvisionsWithoutIamEmail_ThenSendsAccountEmail()
    {
        var userId = Guid.NewGuid();
        _mediator.Send(Arg.Any<ProvisionStaffAccountCommand>(), Arg.Any<CancellationToken>())
            .Returns(new ProvisionStaffAccountResult(userId, "staff.x", "staff.x@staff.raceday.local", "Secret@123", true, false));

        var result = await Create().Handle(new(Body(role: "photographer")), _ct);

        Assert.False(result.Reused);
        Assert.Equal("Secret@123", result.Password);
        Assert.True(result.PasswordSentByEmail);
        await _mediator.Received(1).Send(
            Arg.Is<ProvisionStaffAccountCommand>(c => !c.SendEmail && c.StaffRoleName == "Photographer" && c.NotifyEmail == "x@test.vn"),
            Arg.Any<CancellationToken>());
        await _profiles.Received(1).AddAsync(Arg.Is<OrganizerStaff>(p => p.UserId == userId && p.Status == OrganizerStaffStatus.Invited), _ct);
        await _email.Received(1).SendAsync(Arg.Is<EmailMessage>(m => m.To == "x@test.vn"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_New_UniqueViolation_Is409AndLocksOrphanAccount()
    {
        var userId = Guid.NewGuid();
        _mediator.Send(Arg.Any<ProvisionStaffAccountCommand>(), Arg.Any<CancellationToken>())
            .Returns(new ProvisionStaffAccountResult(userId, "staff.x", "staff.x@staff.raceday.local", "Secret@123", true, false));
        _uow.SaveChangesAsync(_ct).ThrowsAsync(UniqueViolation());

        var ex = await Assert.ThrowsAsync<StaffConflictException>(() => Create().Handle(new(Body()), _ct));

        Assert.Equal(StaffErrorCodes.EmailTaken, ex.Code);
        await _mediator.Received(1).Send(Arg.Is<LockUserCommand>(c => c.UserId == userId), Arg.Any<CancellationToken>());
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task Create_Released_UniqueViolation_Is409WithoutUnlock()
    {
        var userId = Guid.NewGuid();
        var removedProfile = Removed(_other, "x@test.vn", userId);
        _profiles.ListRemovedByEmailAsync("x@test.vn", _ct).Returns(new[] { removedProfile });
        _uow.SaveChangesAsync(_ct).ThrowsAsync(UniqueViolation());

        await Assert.ThrowsAsync<StaffConflictException>(() => Create().Handle(new(Body()), _ct));

        await _mediator.DidNotReceive().Send(Arg.Any<UnlockUserCommand>(), Arg.Any<CancellationToken>());
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    // ---------- Remove ----------

    [Fact]
    public async Task Remove_RevokesOnlyNotEndedAssignments_ThenLocksAccount()
    {
        var userId = Guid.NewGuid();
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: _me, userId: userId);
        _profiles.GetByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);
        var today = RaceLocalTime.Today(DateTime.UtcNow);
        var past = TestStaff.Member(Guid.NewGuid(), profile);
        var todayEvent = TestStaff.Member(Guid.NewGuid(), profile);
        var future = TestStaff.Member(Guid.NewGuid(), profile);
        _staff.ListByProfileWithEventsAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(new[]
        {
            new StaffAssignmentWithEvent(past, "Cũ", RaceEventStatus.Completed, today.AddDays(-3), today.AddDays(-1), null),
            // Giải đã bắt đầu thì chặn xoá (StaffEditLock), nên giải gần nhất ở đây là ngày mai.
            new StaffAssignmentWithEvent(todayEvent, "Ngày mai", RaceEventStatus.Closed, today.AddDays(1), today.AddDays(2), null),
            new StaffAssignmentWithEvent(future, "Sắp tới", RaceEventStatus.RegistrationOpen, today.AddDays(10), null, null)
        });

        var result = await Remove().Handle(new(profile.Id), _ct);

        Assert.Equal(2, result.RevokedAssignments);
        Assert.Equal(EventStaffStatus.Active, past.Status);
        Assert.Equal(EventStaffStatus.Revoked, todayEvent.Status);
        Assert.Equal(EventStaffStatus.Revoked, future.Status);
        Assert.True(profile.IsRemoved);
        await _uow.Received(1).SaveChangesAsync(_ct);
        await _mediator.Received(1).Send(Arg.Is<LockUserCommand>(c => c.UserId == userId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Remove_ProfileOfAnotherOrganizer_NotFound()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, organizerUserId: _other);
        _profiles.GetByIdAsync(profile.Id, Arg.Any<CancellationToken>()).Returns(profile);

        await Assert.ThrowsAsync<DomainException>(() => Remove().Handle(new(profile.Id), _ct));

        Assert.False(profile.IsRemoved);
    }

    // ---------- Restore ----------

    [Fact]
    public async Task Restore_AlwaysUnlocksAccount()
    {
        var userId = Guid.NewGuid();
        var profile = Removed(_me, "x@test.vn", userId);

        var dto = await Restore().Handle(new(profile.Id), _ct);

        Assert.Equal("active", dto.Status);
        await _uow.Received(1).SaveChangesAsync(_ct);
        await _mediator.Received(1).Send(Arg.Is<UnlockUserCommand>(c => c.UserId == userId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_EmailOrAccountAlreadyHeld_IsConflict()
    {
        var userId = Guid.NewGuid();
        var byEmail = Removed(_me, "x@test.vn", userId);
        _profiles.GetHolderByEmailAsync("x@test.vn", _ct)
            .Returns(TestStaff.Profile(EventStaffRole.Photographer, email: "x@test.vn", organizerUserId: _other));
        await Assert.ThrowsAsync<StaffConflictException>(() => Restore().Handle(new(byEmail.Id), _ct));

        var accountId = Guid.NewGuid();
        var byAccount = Removed(_me, "y@test.vn", accountId);
        _profiles.GetHolderByUserIdAsync(accountId, _ct)
            .Returns(TestStaff.Profile(EventStaffRole.Photographer, organizerUserId: _other, userId: accountId));
        await Assert.ThrowsAsync<StaffConflictException>(() => Restore().Handle(new(byAccount.Id), _ct));

        await _uow.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
        await _mediator.DidNotReceive().Send(Arg.Any<UnlockUserCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_UniqueViolationOnSave_Is409WithoutUnlock()
    {
        var profile = Removed(_me, "x@test.vn", Guid.NewGuid());
        _uow.SaveChangesAsync(_ct).ThrowsAsync(UniqueViolation());

        var ex = await Assert.ThrowsAsync<StaffConflictException>(() => Restore().Handle(new(profile.Id), _ct));

        Assert.Equal(StaffErrorCodes.EmailTaken, ex.Code);
        await _mediator.DidNotReceive().Send(Arg.Any<UnlockUserCommand>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Restore_OtherSaveError_IsNotTurnedInto409()
    {
        var profile = Removed(_me, "x@test.vn", Guid.NewGuid());
        _uow.SaveChangesAsync(_ct).ThrowsAsync(new InvalidOperationException("db down"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Restore().Handle(new(profile.Id), _ct));
    }
}
