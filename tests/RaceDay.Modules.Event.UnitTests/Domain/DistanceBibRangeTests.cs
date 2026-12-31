using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

/// <summary>Dải BIB đi theo số slot của cự ly và khoá sau khi gửi duyệt.</summary>
public sealed class DistanceBibRangeTests
{
    private static EventDistance Distance(string name, int capacity)
        => EventDistance.Create(Guid.NewGuid(), name, 10, capacity, 100_000);

    private static (string? Prefix, int? Start, int? End) Range(EventDistance d) => (d.BibPrefix, d.BibRangeStart, d.BibRangeEnd);

    [Fact]
    public void FitBibRanges_DistanceGrows_KeepsItsStartAndPushesTheNextRange()
    {
        var (five, ten, far) = (Distance("5K", 150), Distance("10K", 100), Distance("21K", 50));

        RaceEvent.FitBibRanges([(far, "21", 1001), (ten, "10", 101), (five, "5", 1)]);

        Assert.Equal(("5", 1, 150), Range(five));
        Assert.Equal(("10", 151, 250), Range(ten));
        Assert.Equal(("21", 1001, 1050), Range(far));
    }

    [Fact]
    public void FitBibRanges_DistanceShrinks_OtherRangesStayWhereTheyWere()
    {
        var (five, ten) = (Distance("5K", 40), Distance("10K", 100));

        RaceEvent.FitBibRanges([(five, null, 1), (ten, null, 101)]);

        Assert.Equal((null, 1, 40), Range(five));
        Assert.Equal((null, 101, 200), Range(ten));
    }

    [Fact]
    public void FitBibRanges_EndsAfter9999_PacksEveryRangeFrom0001()
    {
        var (five, ten) = (Distance("5K", 300), Distance("10K", 1000));

        RaceEvent.FitBibRanges([(five, "5", 9000), (ten, "10", 9100)]);

        Assert.Equal(("5", 1, 300), Range(five));
        Assert.Equal(("10", 301, 1300), Range(ten));
    }

    [Fact]
    public void FitBibRanges_MoreSlotsThanBibNumbers_ClearsOnlyTheRangeWithoutRoom()
    {
        var (five, ten, far) = (Distance("5K", 6000), Distance("10K", 5000), Distance("21K", 1000));

        RaceEvent.FitBibRanges([(five, "5", 1), (ten, "10", 6001), (far, "21", 9000)]);

        Assert.Equal(("5", 1, 6000), Range(five));
        Assert.False(ten.HasBibRange);
        Assert.Null(ten.BibPrefix);
        Assert.Equal(("21", 6001, 7000), Range(far));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(150, false)]
    public void UpdateDetails_KeepsTheRange_OnlyWhenTheSlotsStayTheSame(int capacity, bool kept)
    {
        var distance = Distance("10K", 100);
        distance.SetBibConfig("10", 1, 100);

        distance.UpdateDetails("10K", 10, capacity, 100_000, null, null, null, null);

        Assert.Equal(kept, distance.HasBibRange);
        Assert.Equal(capacity, distance.Capacity);
    }

    [Theory]
    [InlineData(RaceEventStatus.Draft, true)]
    [InlineData(RaceEventStatus.Rejected, true)]
    [InlineData(RaceEventStatus.PendingApproval, false)]
    [InlineData(RaceEventStatus.Approved, false)]
    [InlineData(RaceEventStatus.RegistrationOpen, false)]
    [InlineData(RaceEventStatus.Closed, false)]
    [InlineData(RaceEventStatus.InProgress, false)]
    [InlineData(RaceEventStatus.Completed, false)]
    public void ApplyDistanceBibConfigs_IsAllowed_OnlyBeforeSubmission(RaceEventStatus status, bool allowed)
    {
        var (race, distance) = ReadyRace();
        typeof(RaceEvent).GetProperty(nameof(RaceEvent.Status))!.SetValue(race, status);
        void Save() => race.ApplyDistanceBibConfigs([(distance.Id, "X", 201, 300)]);

        if (allowed) Save();
        else Assert.Throws<DomainException>(Save);

        Assert.Equal(allowed ? ("X", 201, 300) : ("10", 1, 100), Range(distance));
    }

    [Fact]
    public void SubmitForApproval_RangeDoesNotMatchTheSlots_NamesTheDistance()
    {
        var (race, distance) = ReadyRace();
        typeof(EventDistance).GetProperty(nameof(EventDistance.BibRangeEnd))!.SetValue(distance, 80);

        var ex = Assert.Throws<DomainException>(race.SubmitForApproval);

        Assert.Contains("10K", ex.Message);
        Assert.Contains("Cấu hình BIB", ex.Message);
        Assert.Equal(RaceEventStatus.Draft, race.Status);
        distance.SetBibConfig("10", 1, 100);
        race.SubmitForApproval();
        Assert.Equal(RaceEventStatus.PendingApproval, race.Status);
    }

    private static (RaceEvent Race, EventDistance Distance) ReadyRace()
    {
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Run", "Hà Nội", new DateOnly(2027, 6, 1), new GeoPoint(21, 105),
            OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 500);
        var distance = EventDistance.Create(race.Id, "10K", 10, 100, 100_000);
        distance.SetBibConfig("10", 1, 100);
        race.ReplaceDistances([distance]);
        race.ReplaceDocuments(
        [
            EventDocument.Create(race.Id, "official-letter", "Official letter", "a.pdf", "/a.pdf", true),
            EventDocument.Create(race.Id, "security", "Security", "b.pdf", "/b.pdf", true)
        ]);
        return (race, distance);
    }
}
