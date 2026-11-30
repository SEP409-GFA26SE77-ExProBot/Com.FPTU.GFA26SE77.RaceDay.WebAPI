using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class LeaderboardRankingTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid DistanceId = Guid.NewGuid();
    private static readonly DateTime Gun = new(2026, 12, 6, 23, 0, 0, DateTimeKind.Utc);

    private static EventRegistration Finished(string bib, string? gender, int chipStartOffset, int chipSeconds,
        Guid? distanceId = null)
    {
        var reg = EventRegistration.Create(
            EventId, distanceId ?? DistanceId, Guid.NewGuid(),
            "VĐV " + bib, $"{bib}@raceday.vn", "0901111222", null, gender, null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm(bib);
        var start = Gun.AddSeconds(chipStartOffset);
        reg.SetLeaderboardResult(start, start.AddSeconds(chipSeconds), chipSeconds);
        return reg;
    }

    [Fact]
    public void Equal_chip_time_shares_rank_and_next_rank_skips()
    {
        var a = Finished("0003", "Male", 0, 3000);
        var b = Finished("0001", "Male", 30, 3100);
        var c = Finished("0002", "Male", 10, 3100);
        var d = Finished("0004", "Male", 0, 3200);

        var ranked = LeaderboardRanking.Rank([d, b, a, c], DistanceId);

        Assert.Equal([1, 2, 2, 4], ranked.Select(r => r.Rank));
        Assert.Same(a, ranked[0].Registration);
        // Same chip time: earlier finish-line crossing is listed first.
        Assert.Same(c, ranked[1].Registration);
        Assert.Same(b, ranked[2].Registration);
    }

    [Fact]
    public void Ranking_uses_chip_time_not_gun_time()
    {
        // Starts 5 minutes after the gun and runs faster: wins on chip time although it crosses the line later.
        var lateStarter = Finished("0010", "Female", 300, 2900);
        var gunStarter = Finished("0011", "Female", 0, 3000);

        var ranked = LeaderboardRanking.Rank([gunStarter, lateStarter], DistanceId);

        Assert.Same(lateStarter, ranked[0].Registration);
    }

    [Theory]
    [InlineData("Nam", "Male", true)]
    [InlineData("nữ", "Female", true)]
    [InlineData("Female", "Male", false)]
    [InlineData("Male", "All", true)]
    [InlineData(null, "", true)]
    [InlineData(null, "Male", false)]
    public void Gender_filter_accepts_stored_spellings(string? stored, string filter, bool expected)
        => Assert.Equal(expected, LeaderboardRanking.MatchesGender(stored, filter));

    [Fact]
    public void Gender_filter_ranks_inside_the_gender_and_ignores_other_distances()
    {
        var man = Finished("0020", "Nam", 0, 2800);
        var woman = Finished("0021", "Nữ", 0, 2900);
        var otherDistance = Finished("0022", "Nữ", 0, 1000, Guid.NewGuid());

        var ranked = LeaderboardRanking.Rank([man, woman, otherDistance], DistanceId, "Female");

        var only = Assert.Single(ranked);
        Assert.Same(woman, only.Registration);
        Assert.Equal(1, only.Rank);
    }

    [Fact]
    public void Chip_start_keeps_the_earliest_crossing_and_stops_after_a_result()
    {
        var reg = EventRegistration.Create(
            EventId, DistanceId, Guid.NewGuid(), "VĐV", "x@raceday.vn", "0901111222", null, "Male", null, null,
            null, null, null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm("0030");

        Assert.True(reg.RecordChipStart(Gun.AddSeconds(20)));
        Assert.True(reg.RecordChipStart(Gun.AddSeconds(5)));
        Assert.False(reg.RecordChipStart(Gun.AddSeconds(40)));
        Assert.Equal(Gun.AddSeconds(5), reg.StartedAtUtc);
        Assert.Equal(RaceStatus.Running, reg.RaceStatus);

        reg.SetLeaderboardResult(Gun.AddSeconds(5), Gun.AddSeconds(3005), 3000);
        Assert.False(reg.RecordChipStart(Gun));
        Assert.Equal(Gun.AddSeconds(5), reg.StartedAtUtc);
    }
}
