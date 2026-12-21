using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Reports;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Reports;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public class EventReportTests
{
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly IEventReportRepository _reports = Substitute.For<IEventReportRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly Guid _runnerId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventRegistration _reg;
    private sealed class FixedClock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(2026, 11, 29, 3, 0, 0, TimeSpan.Zero); }

    public EventReportTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Hanoi Run", "Hà Nội", new DateOnly(2026, 12, 20),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        var d = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _race.ReplaceDistances([d]);
        _reg = EventRegistration.Create(_race.Id, d.Id, _runnerId, "Nguyễn Văn A", "a@test.vn", "0900000000",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        _events.GetByIdAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _registrations.ListByRunnerAsync(_runnerId, Arg.Any<CancellationToken>()).Returns(new[] { _reg });
        _user.UserId.Returns(_runnerId);
    }

    private CreateEventReportCommandHandler Create() => new(_events, _registrations, _reports, _user, _uow, _bus, new FixedClock());
    private CreateEventReportCommand Command(string category = "fraud") =>
        new(_race.Id, category, "Thu phí ngoài", "BTC thu thêm 200k khi nhận kit", ["https://x.vn/bill"]);

    [Fact]
    public async Task UnconfirmedRegistration_CannotReport()
    {
        await Assert.ThrowsAsync<DomainException>(() => Create().Handle(Command(), default));
        var mine = await new GetMyEventReportsQueryHandler(_events, _registrations, _reports, _user)
            .Handle(new GetMyEventReportsQuery(_race.Id), default);
        Assert.False(mine.CanReport);
        Assert.NotNull(mine.CannotReportReason);
    }

    [Fact]
    public async Task ConfirmedRunner_Reports_SnapshotsName_AndAudits_WithoutReporterInRunnerDto()
    {
        _reg.Confirm("1001");
        var dto = await Create().Handle(Command(), default);

        await _reports.Received(1).AddAsync(Arg.Is<EventReport>(r =>
            r.ReporterName == "Nguyễn Văn A" && r.RegistrationId == _reg.Id && r.Category == EventReportCategory.Fraud),
            Arg.Any<CancellationToken>());
        await _bus.Received(1).PublishAsync(Arg.Any<EventReportSubmittedIntegrationEvent>(), Arg.Any<CancellationToken>());
        Assert.Equal("open", dto.Status);
        Assert.Null(dto.ReporterName);
    }

    [Fact]
    public async Task OpenReportLimit_AndUnknownCategory_AreRefused()
    {
        _reg.Confirm("1001");
        await Assert.ThrowsAsync<DomainException>(() => Create().Handle(Command("spam"), default));
        _reports.CountOpenAsync(_race.Id, _runnerId, Arg.Any<CancellationToken>()).Returns(EventReport.MaxOpenPerUserAndEvent);
        await Assert.ThrowsAsync<DomainException>(() => Create().Handle(Command(), default));
    }

    [Fact]
    public async Task Manager_Handles_OnlyOnce_WithNote()
    {
        var report = EventReport.Create(_race.Id, _runnerId, _reg.Id, "A", "a@test.vn", EventReportCategory.Safety,
            "Thiếu nước", "Trạm km 5 hết nước", null, DateTime.UtcNow);
        _reports.GetByIdAsync(report.Id, Arg.Any<CancellationToken>()).Returns(report);
        var managerId = Guid.NewGuid();
        _user.UserId.Returns(managerId);
        var handler = new HandleEventReportCommandHandler(_reports, _events, _user, _uow, _bus, new FixedClock());

        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(report.Id, "open", "x"), default));
        var dto = await handler.Handle(new(report.Id, "resolved", "Đã yêu cầu BTC bổ sung trạm"), default);
        Assert.Equal("resolved", dto.Status);
        Assert.Equal("A", dto.ReporterName);
        Assert.Equal(managerId, report.HandledByUserId);
        await Assert.ThrowsAsync<DomainException>(() => handler.Handle(new(report.Id, "dismissed", "Lần hai"), default));
    }

    [Fact]
    public void Report_RejectsNonHttpLinks_AndTooMany()
    {
        Assert.Throws<DomainException>(() => EventReport.Create(_race.Id, _runnerId, _reg.Id, "A", "a", EventReportCategory.Other,
            "T", "C", ["ftp://x"], DateTime.UtcNow));
        Assert.Throws<DomainException>(() => EventReport.Create(_race.Id, _runnerId, _reg.Id, "A", "a", EventReportCategory.Other,
            "T", "C", Enumerable.Range(0, 6).Select(i => $"https://x.vn/{i}"), DateTime.UtcNow));
    }
}
