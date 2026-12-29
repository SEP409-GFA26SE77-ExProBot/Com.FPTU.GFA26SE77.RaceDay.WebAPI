using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class LeaderboardRankingTests
{
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid DistanceId = Guid.NewGuid();
    private static readonly DateTime Gun = new(2026, 12, 6, 23, 0, 0, DateTimeKind.Utc);

    private static EventRegistration Finished(string bib, string? gender, int chipStartOffset, decimal chipSeconds,
        Guid? distanceId = null)
    {
        var reg = EventRegistration.Create(
            EventId, distanceId ?? DistanceId, Guid.NewGuid(),
            "VĐV " + bib, $"{bib}@raceday.vn", "0901111222", null, gender, null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm(bib);
        var start = Gun.AddSeconds(chipStartOffset);
        reg.SetLeaderboardResult(start, ResultTime.AddTo(start, chipSeconds), chipSeconds);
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
    public void Hundredths_decide_the_rank_and_only_equal_hundredths_tie()
    {
        var a = Finished("0001", "Male", 0, 2712.34m);
        var b = Finished("0002", "Male", 0, 2712.35m);
        var c = Finished("0003", "Male", 5, 2712.35m);
        var d = Finished("0004", "Male", 0, 2712.40m);

        var ranked = LeaderboardRanking.Rank([d, c, b, a], DistanceId);

        Assert.Equal([1, 2, 2, 4], ranked.Select(r => r.Rank));
        Assert.Equal(["0001", "0002", "0003", "0004"], ranked.Select(r => r.Registration.BibNumber));
    }

    [Theory]
    [InlineData(2712.344, "00:45:12.34")]
    [InlineData(2712.345, "00:45:12.35")]
    [InlineData(59.996, "00:01:00.00")]
    [InlineData(90061.5, "25:01:01.50")]
    public void Result_time_rounds_and_prints_hundredths(double elapsed, string expected)
        => Assert.Equal(expected, ResultTime.Format(ResultTime.RoundElapsed(elapsed)));

    [Theory]
    [InlineData("00:45:12", 2712.0, "00:45:12.00")]
    [InlineData("00:45:12.3", 2712.3, "00:45:12.30")]
    [InlineData("00:45:12.34", 2712.3412, "00:45:12.34")]
    public async Task Manual_result_accepts_hundredths(string totalTime, double elapsed, string expected)
    {
        var saved = await UpdateManually(totalTime, elapsed);

        Assert.Equal(expected, saved.TotalTime);
        Assert.Equal(1, saved.Rank);
    }

    [Theory]
    [InlineData("00:45:12", 2712.3)]
    [InlineData("00:45:12.345", 2712.345)]
    [InlineData("00:00:01", -1)]
    public Task Manual_result_rejects_a_mismatch_or_finer_input(string totalTime, double elapsed)
        => Assert.ThrowsAsync<DomainException>(() => UpdateManually(totalTime, elapsed));

    private static Task<LeaderboardItemDto> UpdateManually(string totalTime, double elapsed)
    {
        var organizer = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(organizer, "Run", "Hà Nội", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        var distance = EventDistance.Create(race.Id, "10K", 10, 100, 0);
        race.ReplaceDistances([distance]);
        var reg = EventRegistration.Create(
            race.Id, distance.Id, Guid.NewGuid(), "VĐV", "a@raceday.vn", "0901111222", null, "Male", null, null, null, null,
            null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm("0001");

        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        var registrations = Substitute.For<IEventRegistrationRepository>();
        registrations.GetByEventDistanceAndUserAsync(race.Id, distance.Id, reg.UserId, Arg.Any<CancellationToken>()).Returns(reg);
        registrations.ListByEventAsync(race.Id, Arg.Any<CancellationToken>()).Returns([reg]);
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(organizer);

        var start = new DateTimeOffset(Gun);
        return new UpdateLeaderboardResultCommandHandler(
                events, registrations, user, Substitute.For<IEventUnitOfWork>(), Substitute.For<IEventBus>())
            .Handle(new(race.Id, distance.Id, reg.UserId, totalTime, start,
                start.AddTicks((long)(elapsed * TimeSpan.TicksPerSecond))), CancellationToken.None);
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
