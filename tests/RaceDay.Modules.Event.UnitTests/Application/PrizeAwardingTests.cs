using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.RaceMonitoring.Contracts.CheckpointScans;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class PrizeAwardingTests
{
    private static readonly DateTime Gun = new(2026, 12, 6, 23, 0, 0, DateTimeKind.Utc);
    private readonly IRaceEventRepository _events = Substitute.For<IRaceEventRepository>();
    private readonly IEventRegistrationRepository _registrations = Substitute.For<IEventRegistrationRepository>();
    private readonly IEventPrizeRepository _prizes = Substitute.For<IEventPrizeRepository>();
    private readonly IEventPrizeAwardRepository _awards = Substitute.For<IEventPrizeAwardRepository>();
    private readonly ICurrentUserAccessor _user = Substitute.For<ICurrentUserAccessor>();
    private readonly IEventUnitOfWork _uow = Substitute.For<IEventUnitOfWork>();
    private readonly IEventBus _bus = Substitute.For<IEventBus>();
    private readonly Guid _organizerId = Guid.NewGuid();
    private readonly RaceEvent _race;
    private readonly EventDistance _distance;

    public PrizeAwardingTests()
    {
        _race = RaceEvent.CreateDraft(_organizerId, "Run", "Hà Nội", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        _distance = EventDistance.Create(_race.Id, "10K", 10, 100, 0);
        _race.ReplaceDistances([_distance]);
        _events.GetByIdWithDetailsAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(_race);
        _user.UserId.Returns(_organizerId);
    }

    private EventRegistration Finished(string bib, string gender, int chipSeconds)
    {
        var reg = EventRegistration.Create(
            _race.Id, _distance.Id, Guid.NewGuid(), "VĐV " + bib, $"{bib}@raceday.vn", "0901111222", null, gender,
            null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm(bib);
        reg.SetLeaderboardResult(Gun, Gun.AddSeconds(chipSeconds), chipSeconds);
        return reg;
    }

    private EventPrize Prize(PrizeGender gender, int rank, decimal amount)
        => EventPrize.Create(_race.Id, _distance.Id, gender, rank, EventPrize.DefaultTitle(rank), amount,
            amount == 0 ? "Huy chương" : null, Gun);

    [Fact]
    public void Compute_gives_tied_runners_the_full_prize_and_splits_by_gender()
    {
        var m1 = Finished("0001", "Male", 3000);
        var m2a = Finished("0002", "Male", 3100);
        var m2b = Finished("0003", "Male", 3100);
        var m4 = Finished("0004", "Male", 3200);
        var f1 = Finished("0005", "Nữ", 3500);
        var prizes = new[]
        {
            Prize(PrizeGender.Male, 1, 3_000_000), Prize(PrizeGender.Male, 2, 2_000_000), Prize(PrizeGender.Male, 3, 1_000_000),
            Prize(PrizeGender.Female, 1, 0)
        };

        var awards = PrizeAwarding.Compute(_distance.Id, prizes, [m4, m2b, f1, m1, m2a], Gun);

        Assert.Equal(4, awards.Count);
        Assert.Equal(2, awards.Count(a => a.Rank == 2 && a.Amount == 2_000_000));
        Assert.DoesNotContain(awards, a => a.Rank == 3);
        Assert.DoesNotContain(awards, a => a.RegistrationId == m4.Id);
        var female = Assert.Single(awards, a => a.Gender == PrizeGender.Female);
        Assert.Equal(f1.Id, female.RegistrationId);
        Assert.Equal(PrizeAwardStatus.Received, female.Status);
    }

    /// <summary>Vé nhóm do <paramref name="leaderId"/> mua; <paramref name="runnerId"/> đã nhận vé (null = chưa ai nhận).</summary>
    private EventRegistration FinishedGroupTicket(Guid leaderId, Guid? runnerId)
    {
        var reg = EventRegistration.Create(
            _race.Id, _distance.Id, leaderId, "VĐV nhóm", "member@raceday.vn", "0901111222", null, "Male",
            null, null, null, null, null, null, null, null, null, "[]", null, null, true,
            Guid.NewGuid(), isProxy: true);
        reg.RequireTicketClaim("member@raceday.vn");
        reg.MarkPaidPendingApproval();
        reg.Confirm("0009");
        if (runnerId is { } id) reg.ClaimTicket(id, Gun);
        reg.SetLeaderboardResult(Gun, Gun.AddSeconds(3000), 3000);
        return reg;
    }

    [Fact]
    public async Task Claimed_group_ticket_prize_belongs_to_the_runner_not_the_buyer()
    {
        var leaderId = Guid.NewGuid();
        var runnerId = Guid.NewGuid();
        var reg = FinishedGroupTicket(leaderId, runnerId);

        var award = Assert.Single(PrizeAwarding.Compute(
            _distance.Id, [Prize(PrizeGender.Male, 1, 1_000_000)], [reg], Gun));
        _distance.PublishResults(Gun);

        Assert.Equal(runnerId, award.RunnerUserId);
        var dto = PrizeApi.ForRegistration(reg, _distance, award);
        Assert.Equal("notified", dto!.Status);
        Assert.True(dto.CanSubmitBankAccount);

        _registrations.GetByIdAsync(reg.Id, Arg.Any<CancellationToken>()).Returns(reg);
        _awards.GetByRegistrationIdAsync(reg.Id, Arg.Any<CancellationToken>()).Returns(award);
        var submit = new SubmitPrizeBankAccountCommandHandler(
            _registrations, _awards, _user, _uow, _bus, TimeProvider.System);
        var command = new SubmitPrizeBankAccountCommand(reg.Id, "ACB", "123456789", "NGUYEN VAN A");

        _user.UserId.Returns(leaderId);
        var denied = await Assert.ThrowsAsync<DomainException>(() => submit.Handle(command, default));
        Assert.Equal("PRIZE_ACCESS_DENIED", denied.Code);
        Assert.Null(award.BankAccountNumber);

        _user.UserId.Returns(runnerId);
        var saved = await submit.Handle(command, default);
        Assert.Equal("123456789", saved.BankAccountNumber);
    }

    [Fact]
    public void Prize_falls_back_to_the_buyer_for_single_and_unclaimed_tickets()
    {
        var single = Finished("0001", "Male", 2900);
        var leaderId = Guid.NewGuid();
        var unclaimed = FinishedGroupTicket(leaderId, null);

        var awards = PrizeAwarding.Compute(_distance.Id,
            [Prize(PrizeGender.Male, 1, 2_000_000), Prize(PrizeGender.Male, 2, 1_000_000)], [single, unclaimed], Gun);

        var singleAward = Assert.Single(awards, a => a.RegistrationId == single.Id);
        Assert.Equal(single.UserId, singleAward.RunnerUserId);
        Assert.Equal("notified", PrizeApi.ForRegistration(single, _distance, singleAward)!.Status);
        Assert.Equal(leaderId, Assert.Single(awards, a => a.RegistrationId == unclaimed.Id).RunnerUserId);
    }

    private SetDistanceResultsPublishedCommandHandler Handler()
        => new(_events, _registrations, _prizes, _awards, _uow, _user, _bus,
            new DistanceCloseOut(Substitute.For<IRaceStatusChangeRepository>(), Substitute.For<IStartScanExistsQuery>()));

    [Fact]
    public async Task Publish_creates_awards_once()
    {
        var winner = Finished("0001", "Male", 3000);
        _registrations.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(new[] { winner });
        _prizes.ListByEventAsync(_race.Id, Arg.Any<CancellationToken>()).Returns(new[] { Prize(PrizeGender.Male, 1, 1_000_000) });
        _awards.ListByDistanceAsync(_distance.Id, Arg.Any<CancellationToken>()).Returns(Array.Empty<EventPrizeAward>());

        await Handler().Handle(new SetDistanceResultsPublishedCommand(_race.Id, _distance.Id, true), default);

        Assert.True(_distance.ResultsPublished);
        await _awards.Received(1).AddRangeAsync(
            Arg.Is<IEnumerable<EventPrizeAward>>(a => a.Single().RegistrationId == winner.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Unpublish_is_blocked_after_a_payment_and_clears_unpaid_awards_otherwise()
    {
        _distance.PublishResults(Gun);
        var prize = Prize(PrizeGender.Male, 1, 1_000_000);
        var paid = EventPrizeAward.Create(prize, Guid.NewGuid(), Guid.NewGuid(), Gun);
        paid.SubmitBankAccount("ACB", "123", "A", Gun);
        paid.ConfirmPaid(_organizerId, Gun,
            [PrizeEvidence.Upload(paid, _organizerId, PrizeEvidence.Payment, "image/jpeg", "proof", Gun)]);
        _awards.ListByDistanceAsync(_distance.Id, Arg.Any<CancellationToken>()).Returns(new[] { paid });

        await Assert.ThrowsAsync<DomainException>(() =>
            Handler().Handle(new SetDistanceResultsPublishedCommand(_race.Id, _distance.Id, false), default));
        Assert.True(_distance.ResultsPublished);

        var unpaid = EventPrizeAward.Create(prize, Guid.NewGuid(), Guid.NewGuid(), Gun);
        _awards.ListByDistanceAsync(_distance.Id, Arg.Any<CancellationToken>()).Returns(new[] { unpaid });
        await Handler().Handle(new SetDistanceResultsPublishedCommand(_race.Id, _distance.Id, false), default);

        Assert.False(_distance.ResultsPublished);
        _awards.Received(1).RemoveRange(Arg.Is<IEnumerable<EventPrizeAward>>(a => a.Single() == unpaid));
    }

    [Fact]
    public async Task Result_edit_is_blocked_while_results_are_published()
    {
        var reg = Finished("0001", "Male", 3000);
        _registrations.GetByEventDistanceAndUserAsync(_race.Id, _distance.Id, reg.UserId, Arg.Any<CancellationToken>())
            .Returns(reg);
        _distance.PublishResults(Gun);

        await Assert.ThrowsAsync<DomainException>(() =>
            new DeleteLeaderboardResultCommandHandler(_events, _registrations, _user, _uow, _bus)
                .Handle(new DeleteLeaderboardResultCommand(_race.Id, _distance.Id, reg.UserId), default));
    }

    [Fact]
    public void Prizes_can_only_be_replaced_on_editable_events_without_duplicate_ranks()
    {
        Assert.Throws<DomainException>(() =>
            _race.AssertCanReplacePrizes([Prize(PrizeGender.Male, 1, 1000), Prize(PrizeGender.Male, 1, 2000)]));
        _race.AssertCanReplacePrizes([Prize(PrizeGender.Male, 1, 1000), Prize(PrizeGender.Female, 1, 1000)]);

        var otherEvent = EventPrize.Create(Guid.NewGuid(), _distance.Id, PrizeGender.Male, 1, "Top 1", 1000, null, Gun);
        Assert.Throws<DomainException>(() => _race.AssertCanReplacePrizes([otherEvent]));
    }

    [Fact]
    public void Prizes_need_money_on_every_rank_once_any_rank_has_money()
    {
        // Top 3 có tiền nhưng Top 1–2 chỉ có hiện vật → lỗi.
        var ex = Assert.Throws<DomainException>(() => _race.AssertCanReplacePrizes(BothGenders(0, 0, 1000)));
        Assert.Contains("Top 1, Top 2", ex.Message);

        // Không hạng nào có tiền (chỉ hiện vật) → hợp lệ.
        _race.AssertCanReplacePrizes(BothGenders(0, 0, 0));

        // Mọi hạng đều có tiền → hợp lệ.
        _race.AssertCanReplacePrizes(BothGenders(3000, 2000, 1000));
    }

    [Fact]
    public void Male_and_female_prizes_must_match_rank_by_rank()
    {
        Assert.Throws<DomainException>(() =>
            _race.AssertCanReplacePrizes([Prize(PrizeGender.Male, 1, 1000), Prize(PrizeGender.Female, 1, 2000)]));
        Assert.Throws<DomainException>(() =>
            _race.AssertCanReplacePrizes([Prize(PrizeGender.Male, 1, 1000)]));
        Assert.Throws<DomainException>(() =>
            _race.AssertCanReplacePrizes(
            [
                Prize(PrizeGender.Male, 1, 1000), Prize(PrizeGender.Male, 2, 500),
                Prize(PrizeGender.Female, 1, 1000),
            ]));
    }

    private EventPrize[] BothGenders(params decimal[] amounts)
        => [.. new[] { PrizeGender.Male, PrizeGender.Female }
            .SelectMany(g => amounts.Select((amount, i) => Prize(g, i + 1, amount)))];
}
