using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Application.Events.Update;
using RaceDay.Modules.Event.Application.Staff;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Map.Contracts.Courses;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class DistancePricingWindowValidationTests
{
    private static readonly Guid OrganizerId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    // Vietnam time: 2027-02-01 08:00 (+07) -> 2027-02-01 01:00 UTC
    private static readonly DateTime RegOpensUtc = new(2027, 2, 1, 1, 0, 0, DateTimeKind.Utc);
    // Ngày thi đấu 2027-04-01 → hạn đăng ký tự tính là 23:59:59 ngày 2027-03-31 (+07).

    private static RaceEvent CreateDraftEvent(bool withWindow = true)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId,
            "RaceDay Pricing Window Test",
            "Đà Nẵng",
            new DateOnly(2027, 4, 1),
            new GeoPoint(16.05, 108.2),
            OrganizerInfo.Create("BTC", "btc@raceday.vn", "0901234567"),
            totalRunnersCap: 200);

        if (withWindow)
        {
            race.SetRegistrationOpensAt(RegOpensUtc);
        }

        return race;
    }

    private static object BuildPricingPayload(
        string earlyFrom,
        string earlyTo,
        string regularFrom,
        string regularTo,
        string? lateFrom = null,
        string? lateTo = null)
    {
        var types = new List<object>
        {
            new { key = "regular", name = "Regular", dateFrom = regularFrom, dateTo = regularTo, price = 500_000m },
            new { key = "early_bird", name = "Early Bird", dateFrom = earlyFrom, dateTo = earlyTo, price = 350_000m }
        };
        if (lateFrom is not null && lateTo is not null)
        {
            types.Add(new { key = "late", name = "Late", dateFrom = lateFrom, dateTo = lateTo, price = 650_000m });
        }

        return new
        {
            byDistanceName = new Dictionary<string, object>
            {
                ["10K"] = new { basePrice = 500_000m, types }
            }
        };
    }

    [Fact]
    public async Task ReplaceEventDistances_Blocks_When_RegistrationWindow_Not_Configured()
    {
        var race = CreateDraftEvent(withWindow: false);
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var handler = new ReplaceEventDistancesCommandHandler(repo, current);
        var cmd = new ReplaceEventDistancesCommand(
            race.Id,
            [new ReplaceDistanceInput("10K", 10, 100, 500_000m)],
            BuildPricingPayload("2027-02-01", "2027-02-15", "2027-02-16", "2027-03-31"));

        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(cmd, CancellationToken.None));
        Assert.Contains("thời điểm mở đăng ký", ex.Message);
    }

    [Fact]
    public async Task ReplaceEventDistances_Blocks_PriceType_Outside_RegistrationWindow()
    {
        var race = CreateDraftEvent(withWindow: true);
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var handler = new ReplaceEventDistancesCommandHandler(repo, current);

        // Early starts on 2027-01-31 (before 2027-02-01)
        var beforeCmd = new ReplaceEventDistancesCommand(
            race.Id,
            [new ReplaceDistanceInput("10K", 10, 100, 500_000m)],
            BuildPricingPayload("2027-01-31", "2027-02-15", "2027-02-16", "2027-03-31"));
        var ex1 = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(beforeCmd, CancellationToken.None));
        Assert.Contains("ngoài thời gian mở bán vé", ex1.Message);

        // Late ends on 2027-04-01 (after 2027-03-31)
        var afterCmd = new ReplaceEventDistancesCommand(
            race.Id,
            [new ReplaceDistanceInput("10K", 10, 100, 500_000m)],
            BuildPricingPayload("2027-02-01", "2027-02-15", "2027-02-16", "2027-03-20", "2027-03-21", "2027-04-01"));
        var ex2 = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(afterCmd, CancellationToken.None));
        Assert.Contains("ngoài thời gian mở bán vé", ex2.Message);
    }

    [Fact]
    public async Task ReplaceEventDistances_Succeeds_When_All_PriceTypes_Inside_RegistrationWindow()
    {
        var race = CreateDraftEvent(withWindow: true);
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var handler = new ReplaceEventDistancesCommandHandler(repo, current);
        var cmd = new ReplaceEventDistancesCommand(
            race.Id,
            [new ReplaceDistanceInput("10K", 10, 100, 500_000m)],
            BuildPricingPayload("2027-02-01", "2027-02-15", "2027-02-16", "2027-03-20", "2027-03-21", "2027-03-31"));

        var result = await handler.Handle(cmd, CancellationToken.None);
        Assert.Equal(race.Id, result.Id);
        await repo.Received(1).PersistDistanceReplaceAsync(
            race.Id,
            Arg.Any<IReadOnlyList<EventDistance>>(),
            Arg.Is<string?>(s => !string.IsNullOrWhiteSpace(s)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void SetRegistrationOpensAt_Clears_Pricing_Dates_When_Open_Date_Changes_And_Blocks_Clearing()
    {
        var race = CreateDraftEvent(withWindow: true);
        const string pricing =
            """{"byDistanceName":{"10K":{"basePrice":500000,"types":[{"key":"regular","name":"Regular","dateFrom":"2027-02-16","dateTo":"2027-03-31","price":500000},{"key":"early_bird","name":"Early Bird","dateFrom":"2027-02-01","dateTo":"2027-02-15","price":350000}]}}}""";
        race.SetTicketPricingJson(pricing);

        // Changing the open date clears ticket dates so the organizer can re-enter them for the new window.
        race.SetRegistrationOpensAt(new DateTime(2027, 2, 5, 1, 0, 0, DateTimeKind.Utc));
        Assert.DoesNotContain("dateFrom", race.TicketPricingJson, StringComparison.Ordinal);
        Assert.DoesNotContain("dateTo", race.TicketPricingJson, StringComparison.Ordinal);

        race.SetTicketPricingJson(
            """{"byDistanceName":{"10K":{"basePrice":500000,"types":[{"key":"regular","name":"Regular","dateFrom":"2027-02-16","dateTo":"2027-03-31","price":500000},{"key":"early_bird","name":"Early Bird","dateFrom":"2027-02-05","dateTo":"2027-02-15","price":350000}]}}}""");

        // Clearing window when dated pricing exists is blocked
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(null));

        // Dời ngày thi đấu sớm hơn → hạn đăng ký sớm theo, vé Regular (tới 31/03) nằm ngoài lịch mới nên bị chặn.
        race.UpdateDraftProfile(null, null, null, new DateOnly(2027, 3, 20), null, null, null, null, null, null);
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(race.RegistrationOpensAtUtc));

        // Mở đăng ký sớm hơn thì được.
        race.UpdateDraftProfile(null, null, null, new DateOnly(2027, 4, 16), null, null, null, null, null, null);
        race.SetRegistrationOpensAt(new DateTime(2027, 1, 20, 1, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void SetRegistrationOpensAt_Is_Locked_After_Submit_And_Approval_And_Open()
    {
        var race = CreateDraftEvent(withWindow: true);
        // OpenRegistration so hạn đăng ký với giờ máy thật.
        race.UpdateDraftProfile(null, null, null, new DateOnly(2099, 4, 1), null, null, null, null, null, null);
        var dist = EventDistance.Create(race.Id, "10K", 10, 100, 500_000m);
        dist.SetBibConfig("10", 1, 100);
        race.ReplaceDistances([dist]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);

        // PendingApproval -> locked
        race.SubmitForApproval();
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(RegOpensUtc));

        // Rejected -> unlocked again
        race.Reject("Cần bổ sung hồ sơ");
        race.SetRegistrationOpensAt(RegOpensUtc);

        // Re-submit -> Approved -> locked
        race.SubmitForApproval();
        race.Approve();
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(RegOpensUtc));

        // RegistrationOpen -> locked
        race.OpenRegistration();
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(RegOpensUtc));

        // Closed -> locked
        race.CloseRegistration();
        Assert.Throws<DomainException>(() => race.SetRegistrationOpensAt(RegOpensUtc));
    }

    [Fact]
    public async Task SubmitRaceEventCommand_Requires_RegistrationWindow()
    {
        var race = CreateDraftEvent(withWindow: false);
        var dist = EventDistance.Create(race.Id, "10K", 10, 100, 500_000m);
        dist.SetBibConfig("10", 1, 100);
        race.ReplaceDistances([dist]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);

        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var handler = new SubmitRaceEventCommandHandler(
            repo, current, Substitute.For<IEventUnitOfWork>(), Substitute.For<IEventBus>(), Substitute.For<IEventCoursesReadQuery>());

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new SubmitRaceEventCommand(race.Id), CancellationToken.None));
        Assert.Contains("thời điểm mở đăng ký", ex.Message);
    }

    private static RaceEvent CreateReadyDraftEvent()
    {
        var race = CreateDraftEvent(withWindow: true);
        var dist = EventDistance.Create(race.Id, "10K", 10, 100, 500_000m);
        dist.SetBibConfig("10", 1, 100);
        race.ReplaceDistances([dist]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        return race;
    }

    [Fact]
    public async Task SubmitRaceEventCommand_Requires_Both_RaceStaff_And_Photographer()
    {
        var race = CreateReadyDraftEvent();
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        var staffRepo = Substitute.For<IEventStaffMemberRepository>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var raceStaffOnly = TestStaff.Member(race.Id, EventStaffRole.RaceStaff, "NV A", "a@test.vn");
        var revokedPhotographer = TestStaff.Member(race.Id, EventStaffRole.Photographer, "Photo Revoked", "p0@test.vn");
        revokedPhotographer.Revoke();
        staffRepo.ListByEventAsync(race.Id, null, Arg.Any<CancellationToken>())
            .Returns([raceStaffOnly, revokedPhotographer]);

        var handler = new SubmitRaceEventCommandHandler(
            repo, current, Substitute.For<IEventUnitOfWork>(), Substitute.For<IEventBus>(),
            Substitute.For<IEventCoursesReadQuery>(), staffRepo);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new SubmitRaceEventCommand(race.Id), CancellationToken.None));
        Assert.Contains("Photographer", ex.Message);
    }

    [Fact]
    public async Task SubmitRaceEventCommand_Succeeds_When_RaceStaff_And_Photographer_Exist()
    {
        var race = CreateReadyDraftEvent();
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        var staffRepo = Substitute.For<IEventStaffMemberRepository>();
        var uow = Substitute.For<IEventUnitOfWork>();
        var courses = Substitute.For<IEventCoursesReadQuery>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        var distanceId = race.Distances.Single().Id;
        courses.ListAsync(race.Id, Arg.Any<CancellationToken>()).Returns([Route(race.Id, distanceId, 10.2)]);
        var raceStaff = TestStaff.Member(race.Id, EventStaffRole.RaceStaff, "NV A", "a@test.vn");
        raceStaff.AssignStations([], distanceId);
        var photographer = TestStaff.Member(race.Id, EventStaffRole.Photographer, "Photo A", "p@test.vn", active: false);
        photographer.AssignStations([new StaffStationAssignment("duty:float", null)], distanceId);
        staffRepo.ListByEventAsync(race.Id, null, Arg.Any<CancellationToken>())
            .Returns([raceStaff, photographer]);

        var handler = new SubmitRaceEventCommandHandler(
            repo, current, uow, Substitute.For<IEventBus>(), courses, staffRepo);

        var result = await handler.Handle(new SubmitRaceEventCommand(race.Id), CancellationToken.None);
        Assert.Equal("pending", result.Status);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SubmitRaceEventCommand_Requires_Staff_And_Photographer_In_Every_Distance()
    {
        var race = CreateDraftEvent(withWindow: true);
        var d10 = EventDistance.Create(race.Id, "10K", 10, 100, 500_000m);
        d10.SetBibConfig("10", 1, 100);
        var d21 = EventDistance.Create(race.Id, "21K", 21, 100, 700_000m);
        d21.SetBibConfig("21", 1, 100);
        race.ReplaceDistances([d10, d21]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        var staffRepo = Substitute.For<IEventStaffMemberRepository>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);

        // 10K đủ; 21K chỉ có Race staff; một Photographer chưa gán cự ly không được tính.
        var s10 = TestStaff.Member(race.Id, EventStaffRole.RaceStaff, "NV 10", "s10@test.vn");
        s10.AssignStations([], d10.Id);
        var p10 = TestStaff.Member(race.Id, EventStaffRole.Photographer, "Photo 10", "p10@test.vn");
        p10.AssignStations([], d10.Id);
        var s21 = TestStaff.Member(race.Id, EventStaffRole.RaceStaff, "NV 21", "s21@test.vn");
        s21.AssignStations([], d21.Id);
        var floating = TestStaff.Member(race.Id, EventStaffRole.Photographer, "Photo X", "px@test.vn");
        staffRepo.ListByEventAsync(race.Id, null, Arg.Any<CancellationToken>())
            .Returns([s10, p10, s21, floating]);

        var handler = new SubmitRaceEventCommandHandler(
            repo, current, Substitute.For<IEventUnitOfWork>(), Substitute.For<IEventBus>(),
            Substitute.For<IEventCoursesReadQuery>(), staffRepo);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new SubmitRaceEventCommand(race.Id), CancellationToken.None));
        Assert.Equal(StaffCoverage.ErrorCode, ex.Code);
        Assert.Contains("21K: cần 1 Photographer", ex.Message);
        Assert.DoesNotContain("10K", ex.Message);
    }

    [Fact]
    public async Task SubmitRaceEventCommand_Requires_A_Finished_Map_In_Every_Distance()
    {
        var race = CreateDraftEvent(withWindow: true);
        var distances = new[] { (Name: "5K", Km: 5d), (Name: "10K", Km: 10d), (Name: "21K", Km: 21d), (Name: "42K", Km: 42d) }
            .Select(x => EventDistance.Create(race.Id, x.Name, x.Km, 100, 500_000m)).ToList();
        for (var i = 0; i < distances.Count; i++)
        {
            distances[i].SetBibConfig((i + 1).ToString(), 1, 100);
        }

        race.ReplaceDistances(distances);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        var repo = Substitute.For<IRaceEventRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        var uow = Substitute.For<IEventUnitOfWork>();
        var courses = Substitute.For<IEventCoursesReadQuery>();
        current.UserId.Returns(OrganizerId);
        repo.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        // 5K vẽ đúng; 10K đã mở trang bản đồ nhưng chưa vẽ (dòng trống); 21K dài hơn 300 m; 42K chưa có dòng nào.
        courses.ListAsync(race.Id, Arg.Any<CancellationToken>()).Returns([
            Route(race.Id, distances[0].Id, 4.8),
            new RaceCourseSnapshot(race.Id, distances[1].Id, "10K", 0, [], []),
            Route(race.Id, distances[2].Id, 21.3)
        ]);
        var handler = new SubmitRaceEventCommandHandler(repo, current, uow, Substitute.For<IEventBus>(), courses);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            handler.Handle(new SubmitRaceEventCommand(race.Id), CancellationToken.None));

        Assert.Equal(SubmitRaceEventCommandHandler.MapNotReadyCode, ex.Code);
        Assert.DoesNotContain("5K", ex.Message);
        Assert.Contains("10K: chưa có lộ trình", ex.Message);
        Assert.Contains("21K: lộ trình dài 21.3 km", ex.Message.Replace(',', '.'));
        Assert.Contains("42K: chưa có lộ trình", ex.Message);
        Assert.Equal(RaceEventStatus.Draft, race.Status);
        await uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private static RaceCourseSnapshot Route(Guid eventId, Guid distanceId, double km)
        => new(eventId, distanceId, "Route", km, [new RaceCoursePoint(16.05, 108.2), new RaceCoursePoint(16.06, 108.21)], []);
}
