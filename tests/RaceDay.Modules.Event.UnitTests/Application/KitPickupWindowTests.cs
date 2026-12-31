using MediatR;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.KitPickup;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Khung check-in của từng cự ly: khung riêng, rồi khung chung BTC đặt, rồi 3 giờ trước giờ xuất phát của cự ly đó.</summary>
public sealed class KitPickupWindowTests
{
    private static readonly DateOnly Day = new(2027, 6, 1);
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly ICurrentUserAccessor _current = Substitute.For<ICurrentUserAccessor>();
    private readonly RaceEvent _race;
    private readonly EventDistance _five;
    private readonly EventDistance _ten;

    public KitPickupWindowTests()
    {
        _race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", Day, new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 300);
        _race.UpdateDraftProfile(null, null, null, null, null, null, null, null, null, null, endDate: Day.AddDays(1));
        _five = EventDistance.Create(_race.Id, "5K", 5, 100, 0, startAt: new TimeOnly(6, 0), endAt: new TimeOnly(8, 0));
        _ten = EventDistance.Create(_race.Id, "10K", 10, 100, 0, startAt: new TimeOnly(5, 0), endAt: new TimeOnly(8, 0),
            startDate: Day.AddDays(1));
        _race.ReplaceDistances([_five, _ten]);
        _events.GetByIdAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _current.UserId.Returns(_race.OrganizerUserId);
    }

    private static DateTime At(int day, int hour) => new(2027, 6, day, hour, 0, 0);

    private (DateTime Opens, DateTime Closes) Window(EventDistance distance)
    {
        var window = KitPickupPolicy.Resolve(_race, distance);
        return (window.OpensAtUtc!.Value.AddHours(7), window.ClosesAtUtc!.Value.AddHours(7));
    }

    [Fact]
    public void Resolve_OwnWindow_ThenCommonWindow_ThenThreeHoursBeforeTheStartOfThatDistance()
    {
        Assert.Equal((At(1, 3), At(1, 6)), Window(_five));
        Assert.Equal((At(2, 2), At(2, 5)), Window(_ten));

        _race.SetKitPickup(At(1, 1), At(1, 9), "Bàn kit");
        Assert.Equal((At(1, 1), At(1, 9)), Window(_five));
        Assert.Equal((At(1, 1), At(1, 9)), Window(_ten));

        _race.SetDistanceCheckInWindow(_ten.Id, At(2, 3), At(2, 4));
        Assert.Equal((At(1, 1), At(1, 9)), Window(_five));
        Assert.Equal((At(2, 3), At(2, 4)), Window(_ten));
        Assert.Equal("Bàn kit", KitPickupPolicy.Resolve(_race, _ten).Location);

        _race.SetDistanceCheckInWindow(_ten.Id, null, null);
        Assert.Equal((At(1, 1), At(1, 9)), Window(_ten));
    }

    [Fact]
    public void EnsureWithinWindow_OutsideTheWindowOfTheDistance_NamesItAndItsHours()
    {
        var inFiveOnly = KitPickupPolicy.LocalToUtc(At(1, 4));
        KitPickupPolicy.EnsureWithinWindow(_race, _five, inFiveOnly, "check-in");

        var ex = Assert.Throws<DomainException>(() => KitPickupPolicy.EnsureWithinWindow(_race, _ten, inFiveOnly, "check-in"));

        Assert.Equal(KitPickupPolicy.OutsideWindowCode, ex.Code);
        Assert.Contains("«10K» (2027-06-02 02:00 → 2027-06-02 05:00)", ex.Message);
    }

    [Fact]
    public async Task UpdateKitPickup_ListedDistance_ChangesAlone_AndCanFollowTheCommonWindowAgain()
    {
        var handler = Handler();

        await handler.Handle(Command(new(_five.Id, "2027-06-01T02:00", "2027-06-01T05:30"), new(_ten.Id, "2027-06-02T01:00", "2027-06-02T04:00")), default);
        await handler.Handle(Command(new DistanceCheckInWindowInput(_ten.Id, null, null)), default);
        await handler.Handle(new UpdateKitPickupCommand(_race.Id, new("2027-06-01T01:00", "2027-06-01T09:00", null)), default);

        var info = await new GetKitPickupQueryHandler(_events, Substitute.For<IEventStaffMemberRepository>(), _current)
            .Handle(new GetKitPickupQuery(_race.Id), default);
        Assert.Equal(
            [("5K", "2027-06-01T02:00", "2027-06-01T05:30", "2027-06-01T02:00"), ("10K", "2027-06-01T01:00", "2027-06-01T09:00", null)],
            info.Distances.Select(d => (d.Name, d.OpensAtLocal, d.ClosesAtLocal, d.ConfiguredOpensAt)));
    }

    [Theory]
    [InlineData("2027-06-01T02:00", null)]
    [InlineData("2027-06-01T05:00", "2027-06-01T05:00")]
    [InlineData("2027-06-01T06:00", "2027-06-01T05:00")]
    public async Task UpdateKitPickup_IncompleteOrReversedHours_NamesTheDistance(string opens, string? closes)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(
            () => Handler().Handle(Command(new DistanceCheckInWindowInput(_five.Id, opens, closes)), default));

        Assert.Contains("«5K»", ex.Message);
    }

    [Fact]
    public async Task UpdateKitPickup_DistanceOfAnotherEvent_IsRefused()
        => await Assert.ThrowsAsync<DomainException>(() => Handler().Handle(
            Command(new DistanceCheckInWindowInput(Guid.NewGuid(), "2027-06-01T02:00", "2027-06-01T05:00")), default));

    private UpdateKitPickupCommand Command(params DistanceCheckInWindowInput[] distances)
        => new(_race.Id, new UpdateKitPickupRequest(null, null, null, distances));

    private UpdateKitPickupCommandHandler Handler()
        => new(_events, Substitute.For<IEventUnitOfWork>(), _current, Substitute.For<ISender>());
}
