using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events.Update;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Đổi ngày giải nháp: gỡ nhân sự trùng lịch với giải khác, báo tên, gửi email sau khi lưu.</summary>
public sealed class StaffDateChangeTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly ICurrentUserAccessor _currentUser = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IOrganizerStaffRepository _profiles = Substitute.For<IOrganizerStaffRepository>();
    private readonly IEmailSender _email = Substitute.For<IEmailSender>();
    private readonly RaceEvent _race;
    private readonly UpdateDraftRaceEventCommandHandler _handler;

    public StaffDateChangeTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Giải A", "Hanoi", new DateOnly(2027, 3, 1),
            new GeoPoint(21, 105), OrganizerInfo.Create("Organizer", "org@example.com", "0900000000"), 100);
        _currentUser.UserId.Returns(_race.OrganizerUserId);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        var notifier = new StaffNotifier(_email, new ConfigurationBuilder().Build(), Substitute.For<IMediator>(),
            NullLogger<StaffNotifier>.Instance);
        _handler = new UpdateDraftRaceEventCommandHandler(_events, _currentUser, _uow, _staff, _profiles, notifier);
    }

    private static UpdateDraftRaceEventCommand Patch(Guid eventId, DateOnly? date = null, string? name = null)
        => new(eventId, name, null, null, date, null, null, null, null, null, null);

    [Fact]
    public async Task DateChange_RevokesConflictingStaff_ReportsNames_AndEmailsAfterSave()
    {
        var profile = TestStaff.Profile(EventStaffRole.RaceStaff, "Trần Bình", "binh@test.vn", _race.OrganizerUserId, Guid.NewGuid());
        var member = TestStaff.Member(_race.Id, profile);
        var otherEvent = Guid.NewGuid();
        var newDate = new DateOnly(2027, 3, 5);
        _staff.ListEventScheduleConflictsAsync(_race.Id, newDate, newDate, Arg.Any<CancellationToken>())
            .Returns(new[] { (member, new StaffScheduleConflict(profile.Id, otherEvent, "Giải B", newDate, new DateOnly(2027, 3, 6))) });
        _profiles.ListByIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(new[] { profile });

        var dto = await _handler.Handle(Patch(_race.Id, date: newDate), default);

        Assert.Equal(EventStaffStatus.Revoked, member.Status);
        var removed = Assert.Single(dto.RemovedStaff!);
        Assert.Equal("Trần Bình", removed.FullName);
        Assert.Equal("Giải B", removed.ConflictEventName);
        Assert.Equal(otherEvent, removed.ConflictEventId);
        Received.InOrder(() =>
        {
            _uow.SaveChangesAsync(Arg.Any<CancellationToken>());
            _email.SendAsync(Arg.Is<EmailMessage>(m => m.To == "binh@test.vn" && m.HtmlBody.Contains("Giải B")), Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task NoDateChange_DoesNotCheckStaff()
    {
        var dto = await _handler.Handle(Patch(_race.Id, name: "Giải A mới"), default);

        Assert.Null(dto.RemovedStaff);
        await _staff.DidNotReceiveWithAnyArgs().ListEventScheduleConflictsAsync(default, default, default, default);
        await _email.DidNotReceiveWithAnyArgs().SendAsync(default!, default);
    }

    [Fact]
    public async Task DateChange_WithoutConflicts_ReturnsNoRemovedStaff()
    {
        var newDate = new DateOnly(2027, 3, 8);
        _staff.ListEventScheduleConflictsAsync(_race.Id, newDate, newDate, Arg.Any<CancellationToken>())
            .Returns(Array.Empty<(EventStaffMember, StaffScheduleConflict)>());

        var dto = await _handler.Handle(Patch(_race.Id, date: newDate), default);

        Assert.Null(dto.RemovedStaff);
        await _uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
