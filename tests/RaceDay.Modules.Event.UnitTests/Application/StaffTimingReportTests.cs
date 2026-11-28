using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Complaints;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class StaffTimingReportTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventStaffMemberRepository _staff = Substitute.For<IEventStaffMemberRepository>();
    private readonly IEventComplaintRepository _complaints = Substitute.For<IEventComplaintRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly Guid _staffId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventDistance _distance;

    public StaffTimingReportTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        _distance = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _race.ReplaceDistances([_distance]);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _user.UserId.Returns(_staffId);
    }

    private CreateStaffTimingReportCommandHandler Handler() => new(_events, _staff, _complaints, _user, _uow);
    private CreateStaffTimingReportCommand Command() =>
        new(_race.Id, _distance.Id, " 1001 ", "Sai giờ CP2", "Thảm CP2 chạy chậm 2 phút từ 07:10", null);

    private void Assign(EventStaffRole role)
    {
        var member = EventStaffMember.AddDirect(_race.Id, role, "Staff", "staff@test.vn", null, null, null);
        member.LinkUser(_staffId);
        _staff.ListActiveByUserIdAsync(_staffId, Arg.Any<CancellationToken>()).Returns(new[] { member });
    }

    [Fact]
    public async Task RaceStaff_SendsReport_WithoutEvidence_ToOrganizerComplaints()
    {
        Assign(EventStaffRole.RaceStaff);
        var dto = await Handler().Handle(Command(), default);

        Assert.Equal("race-staff", dto.Source);
        Assert.Equal("1001", dto.BibNumber);
        Assert.Empty(dto.EvidenceLinks);
        await _complaints.Received(1).AddAsync(Arg.Is<EventComplaint>(c =>
            c.Source == ComplaintSource.RaceStaff && c.UserId == _staffId && c.EventId == _race.Id), Arg.Any<CancellationToken>());
        Assert.True(new CreateStaffTimingReportCommandValidator().Validate(Command()).IsValid);
    }

    [Fact]
    public async Task Photographer_OrUnassignedUser_IsRefused()
    {
        Assign(EventStaffRole.Photographer);
        await Assert.ThrowsAsync<DomainException>(() => Handler().Handle(Command(), default));
        _staff.ListActiveByUserIdAsync(_staffId, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventStaffMember>());
        await Assert.ThrowsAsync<DomainException>(() => Handler().Handle(Command(), default));
        await _complaints.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public void RunnerComplaint_StillRequiresEvidence_AndDefaultsToRunnerSource()
    {
        Assert.False(new CreateComplaintCommandValidator().Validate(
            new CreateComplaintCommand(_race.Id, _distance.Id, "T", "C", null)).IsValid);
        var c = EventComplaint.Create(_race.Id, _distance.Id, Guid.NewGuid(), "T", "C", ["https://x.vn"]);
        Assert.Equal(ComplaintSource.Runner, c.Source);
        Assert.Throws<DomainException>(() =>
            EventComplaint.CreateTimingReport(_race.Id, _distance.Id, _staffId, new string('9', 21), "T", "C", null));
    }
}
