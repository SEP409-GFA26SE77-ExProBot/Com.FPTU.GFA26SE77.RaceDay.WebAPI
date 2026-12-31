using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Ngày xuất phát và ngày cut-off riêng của từng cự ly.</summary>
public sealed class DistanceDatesTests
{
    private static readonly DateOnly First = new(2027, 6, 1);
    private static readonly DateOnly Last = new(2027, 6, 3);

    private static RaceEvent Race(DateOnly? endDate = null)
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", First, new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 500);
        race.UpdateDraftProfile(null, null, null, null, null, null, null, null, null, null, endDate: endDate);
        race.ReplaceDocuments(
        [
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        return race;
    }

    private static EventDistance Distance(RaceEvent race, TimeOnly? startAt, TimeOnly? endAt, DateOnly? startDate = null, DateOnly? endDate = null)
    {
        var distance = EventDistance.Create(race.Id, "10K", 10, 100, 100_000,
            startAt: startAt, endAt: endAt, startDate: startDate, endDate: endDate);
        distance.SetBibConfig("10", 1, 100);
        return distance;
    }

    [Theory]
    [InlineData(null, 6, 1, 1)]
    [InlineData(null, 22, 1, 2)]
    [InlineData(2, 6, 2, 2)]
    [InlineData(2, 22, 2, 3)]
    public void EndsOn_WithoutOwnCutoffDay_IsTheNextDayOnlyWhenTheCutoffPassesMidnight(
        int? startDay, int startHour, int expectedStart, int expectedEnd)
    {
        var distance = Distance(Race(), null, null);

        distance.RescheduleStart(Day(startDay), new TimeOnly(startHour, 0));

        Assert.Equal((Day(expectedStart), Day(expectedEnd)),
            ((DateOnly?)distance.StartsOn(First), (DateOnly?)distance.EndsOn(First)));
    }

    [Fact]
    public void ReplaceDistances_OwnDaysInsideTheEvent_AreAccepted()
    {
        var race = Race(Last);

        race.ReplaceDistances([Distance(race, new TimeOnly(22, 0), new TimeOnly(1, 0), Day(2), Day(3))]);

        var saved = Assert.Single(race.Distances);
        Assert.Equal((Day(2), Day(3)), (saved.StartDate, saved.EndDate));
        Assert.Equal(Day(3), saved.EndsOn(First));
        race.SubmitForApproval();
        Assert.Equal(RaceEventStatus.PendingApproval, race.Status);
    }

    [Theory]
    [InlineData(4, null)]
    [InlineData(null, 4)]
    [InlineData(3, 4)]
    public void ReplaceDistances_OwnDayOutsideTheEvent_NamesTheDistanceAndTheEventDays(int? startDay, int? endDay)
    {
        var race = Race(Last);

        var ex = Assert.Throws<DomainException>(() => race.ReplaceDistances(
            [Distance(race, new TimeOnly(6, 0), new TimeOnly(9, 0), Day(startDay), Day(endDay))]));

        Assert.Contains("10K", ex.Message);
        Assert.Contains("01/06/2027 đến 03/06/2027", ex.Message);
    }

    [Theory]
    [InlineData(3, 2, 6, 9)]
    [InlineData(2, 2, 6, 6)]
    [InlineData(2, 3, 23, 23)]
    public void ReplaceDistances_CutoffDay_IsCheckedTogetherWithTheTime(int startDay, int endDay, int startHour, int endHour)
    {
        var race = Race(Last);
        var distance = Distance(race, new TimeOnly(startHour, 0), new TimeOnly(endHour, 0), Day(startDay), Day(endDay));

        if (endDay > startDay)
        {
            race.ReplaceDistances([distance]);
            Assert.Single(race.Distances);
            return;
        }

        Assert.Contains("10K", Assert.Throws<DomainException>(() => race.ReplaceDistances([distance])).Message);
    }

    [Fact]
    public void SubmitForApproval_EventDayMovedAwayFromTheDistanceDay_IsRefused()
    {
        var race = Race(Last);
        race.ReplaceDistances([Distance(race, new TimeOnly(6, 0), new TimeOnly(9, 0), Day(2))]);
        race.UpdateDraftProfile(null, null, null, new DateOnly(2027, 7, 1), null, null, null, null, null, null);

        var ex = Assert.Throws<DomainException>(race.SubmitForApproval);

        Assert.Contains("Thông tin cơ bản", ex.Message);
        Assert.Equal(RaceEventStatus.Draft, race.Status);
    }

    private static DateOnly? Day(int? day) => day is { } value ? new DateOnly(2027, 6, value) : null;
}
