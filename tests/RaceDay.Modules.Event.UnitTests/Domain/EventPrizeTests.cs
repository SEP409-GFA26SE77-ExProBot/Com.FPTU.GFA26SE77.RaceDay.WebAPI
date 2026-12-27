using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Domain;

public sealed class EventPrizeTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.NewGuid();
    private static readonly Guid DistanceId = Guid.NewGuid();

    private static PrizeEvidence Proof(EventPrizeAward award, Guid actor, string purpose) =>
        PrizeEvidence.Upload(award, actor, purpose, "image/jpeg", Guid.NewGuid().ToString(), Now);

    private static EventPrize Prize(decimal amount = 3_000_000m, string? reward = "Cúp", string? title = "Top 1")
        => EventPrize.Create(EventId, DistanceId, PrizeGender.Male, 1, title, amount, reward, Now);

    [Fact]
    public void Create_trims_title_and_keeps_amount()
    {
        var prize = Prize(title: "  Vô địch ");

        Assert.Equal("Vô địch", prize.Title);
        Assert.Equal(3_000_000m, prize.Amount);
        Assert.Equal("Top 3", EventPrize.DefaultTitle(3));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(EventPrize.MaxRank + 1)]
    public void Create_rejects_rank_out_of_range(int rank)
        => Assert.Throws<DomainException>(() =>
            EventPrize.Create(EventId, DistanceId, PrizeGender.Female, rank, "Top", 1000, null, Now));

    [Fact]
    public void Create_rejects_blank_title_fractional_amount_and_empty_prize()
    {
        Assert.Throws<DomainException>(() => Prize(title: "  "));
        Assert.Throws<DomainException>(() => Prize(amount: 1000.5m));
        Assert.Throws<DomainException>(() => Prize(amount: -1));
        Assert.Throws<DomainException>(() => Prize(amount: 0, reward: " "));
    }

    [Fact]
    public void Money_award_goes_notified_paid_not_received_paid_received()
    {
        var award = EventPrizeAward.Create(Prize(), Guid.NewGuid(), Guid.NewGuid(), Now);
        Assert.Equal(PrizeAwardStatus.Notified, award.Status);
        Assert.False(award.CanConfirmPaid);
        Assert.Throws<DomainException>(() => award.ConfirmPaid(Guid.NewGuid(), Now, []));

        award.SubmitBankAccount("Vietcombank", " 0123 456 789 ", "NGUYEN VAN A", Now);
        Assert.Equal("0123456789", award.BankAccountNumber);
        Assert.True(award.CanConfirmPaid);

        var actor = Guid.NewGuid();
        award.ConfirmPaid(actor, Now, [Proof(award, actor, PrizeEvidence.Payment)]);
        Assert.Equal(PrizeAwardStatus.Paid, award.Status);
        Assert.True(award.HasBeenPaid);
        Assert.Throws<DomainException>(() => award.SubmitBankAccount("ACB", "1", "A", Now));

        award.ReportNotReceived(Now.AddDays(1));
        Assert.Equal(PrizeAwardStatus.NotReceived, award.Status);
        Assert.Equal(1, award.NotReceivedCount);
        award.SubmitBankAccount("ACB", "999", "NGUYEN VAN A", Now.AddDays(1));

        award.ConfirmPaid(actor, Now.AddDays(2), [Proof(award, actor, PrizeEvidence.Payment)]);
        award.ConfirmReceived(Now.AddDays(3), [Proof(award, award.RunnerUserId, PrizeEvidence.Receipt)]);
        Assert.Equal(PrizeAwardStatus.Received, award.Status);
        Assert.Throws<DomainException>(() => award.ReportNotReceived(Now.AddDays(4)));
    }

    [Fact]
    public void Award_without_money_is_received_at_creation()
    {
        var award = EventPrizeAward.Create(Prize(amount: 0, reward: "Huy chương"), Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Equal(PrizeAwardStatus.Received, award.Status);
        Assert.Equal(Now, award.ReceivedAtUtc);
        Assert.False(award.HasBeenPaid);
        Assert.Throws<DomainException>(() => award.SubmitBankAccount("ACB", "1", "A", Now));
    }

    [Fact]
    public void Runner_cannot_confirm_or_report_before_payment()
    {
        var award = EventPrizeAward.Create(Prize(), Guid.NewGuid(), Guid.NewGuid(), Now);

        Assert.Throws<DomainException>(() => award.ConfirmReceived(Now, []));
        Assert.Throws<DomainException>(() => award.ReportNotReceived(Now));
    }
}
