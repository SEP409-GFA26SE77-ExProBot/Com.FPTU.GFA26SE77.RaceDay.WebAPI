using MediatR;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Registrations;

namespace RaceDay.Modules.Event.IntegrationTests;

/// <summary>Vé đăng ký hộ phải vào thẳng tài khoản đã có email nhận vé, không chờ VĐV mở link trong email.</summary>
public sealed class GroupTicketAutoClaimTests
{
    private const string MemberEmail = "member@test.vn";

    [Fact]
    public async Task Paid_group_ticket_is_in_the_member_account_before_the_mail_is_opened()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var member = await h.AddAccountAsync(MemberEmail);
        var reg = await h.AddUnpaidMemberAsync(MemberEmail);
        h.CurrentUser.UserId.Returns(member.Id);

        await h.PayAsync(reg.Id);

        var ticket = Assert.Single(await h.ListMineAsync());
        Assert.Equal(reg.Id, ticket.Id);
        Assert.Equal("confirmed", ticket.Status);
        Assert.False(ticket.IsProxy);
        Assert.NotNull(ticket.ClaimedAtUtc);
        Assert.True((await h.LoadAsync(reg.Id)).CheckIn(Guid.NewGuid()));
    }

    [Fact]
    public async Task Member_still_gets_a_mail_that_opens_the_ticket_directly()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        await h.AddAccountAsync(MemberEmail);
        var known = await h.AddUnpaidMemberAsync(MemberEmail);
        var stranger = await h.AddUnpaidMemberAsync("new@test.vn", "079000000002");
        await h.PayAsync(known.Id);
        await h.PayAsync(stranger.Id);

        await h.SendMailsAsync();
        await h.SendMailsAsync();

        Assert.Equal(2, h.Sent.Count);
        var inAccount = h.Sent.Single(m => m.To == MemberEmail);
        Assert.Contains($"https://raceday.test/my-registrations/{known.Id}", inAccount.PlainTextBody);
        Assert.Contains("Giải thử vé nhóm", inAccount.PlainTextBody);
        Assert.DoesNotContain("claim-ticket", inAccount.HtmlBody);
        var invitation = h.Sent.Single(m => m.To == "new@test.vn");
        Assert.Contains("https://raceday.test/claim-ticket#", invitation.PlainTextBody);
        Assert.All(h.Sent, m => Assert.Contains("hoàn thiện hồ sơ", m.PlainTextBody));
    }

    [Theory]
    [InlineData("unverified")]
    [InlineData("locked")]
    [InlineData("other-email")]
    public async Task Ticket_waits_for_a_valid_account_with_the_same_email(string kind)
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var account = await h.AddAccountAsync(kind == "other-email" ? "someone@test.vn" : MemberEmail,
            verified: kind != "unverified", locked: kind == "locked");
        var reg = await h.AddUnpaidMemberAsync(MemberEmail);
        h.CurrentUser.UserId.Returns(account.Id);

        await h.PayAsync(reg.Id);

        Assert.Empty(await h.ListMineAsync());
        var saved = await h.LoadAsync(reg.Id);
        Assert.Null(saved.ParticipantUserId);
        Assert.Equal(RegistrationStatus.Confirmed, saved.Status);
        Assert.NotNull(saved.ClaimQueuedAtUtc);
    }

    [Fact]
    public async Task Account_that_already_holds_a_ticket_keeps_one_ticket_and_the_payment_is_saved()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var member = await h.AddAccountAsync(MemberEmail);
        var first = await h.AddUnpaidMemberAsync("old-address@test.vn");
        await h.PayAsync(first.Id);
        var held = await h.LoadAsync(first.Id);
        held.ClaimTicket(member.Id, DateTime.UtcNow);
        await h.Db.SaveChangesAsync();
        var second = await h.AddUnpaidMemberAsync(MemberEmail, "079000000002");
        h.CurrentUser.UserId.Returns(member.Id);

        await h.PayAsync(second.Id);

        Assert.Equal(first.Id, Assert.Single(await h.ListMineAsync()).Id);
        var saved = await h.LoadAsync(second.Id);
        Assert.Equal(RegistrationStatus.Confirmed, saved.Status);
        Assert.Null(saved.ParticipantUserId);
    }

    [Fact]
    public async Task Stuck_or_late_ticket_appears_when_the_member_opens_the_list()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var reg = await h.AddUnpaidMemberAsync(MemberEmail);
        await h.PayAsync(reg.Id);
        Assert.Null((await h.LoadAsync(reg.Id)).ParticipantUserId);
        var member = await h.AddAccountAsync(MemberEmail);
        h.CurrentUser.UserId.Returns(member.Id);

        Assert.Equal(reg.Id, Assert.Single(await h.ListMineAsync()).Id);
        Assert.Equal(reg.Id, Assert.Single(await h.ListMineAsync()).Id);
        Assert.Equal(member.Id, (await h.LoadAsync(reg.Id)).ParticipantUserId);
    }

    [Fact]
    public async Task Suspended_ticket_and_cancelled_event_are_not_attached()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var member = await h.AddAccountAsync(MemberEmail, verified: false);
        var reg = await h.AddUnpaidMemberAsync(MemberEmail);
        await h.PayAsync(reg.Id);
        member.ConfirmEmailVerification();
        await h.Iam.SaveChangesAsync();
        await h.Db.RaceEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, RaceEventStatus.Cancelled));
        h.CurrentUser.UserId.Returns(member.Id);

        Assert.Empty(await h.ListMineAsync());
        await h.Db.RaceEvents.ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, RaceEventStatus.RegistrationOpen));
        await h.Db.Registrations.ExecuteUpdateAsync(s => s.SetProperty(r => r.TicketSuspended, true));
        Assert.Empty(await h.ListMineAsync());
    }

    [Fact]
    public async Task Organizer_correction_puts_the_ticket_in_the_right_account()
    {
        await using var h = await RegistrationHarness.CreateAsync();
        var wrong = await h.AddAccountAsync("typo@test.vn");
        var member = await h.AddAccountAsync(MemberEmail);
        var reg = await h.AddUnpaidMemberAsync("typo@test.vn");
        await h.PayAsync(reg.Id);
        Assert.Equal(wrong.Id, (await h.LoadAsync(reg.Id)).ParticipantUserId);
        h.CurrentUser.UserId.Returns(h.Race.OrganizerUserId);
        var tickets = new TicketClaims(h.Db, h.Accounts, h.CurrentUser, h.Registrations, h.Config, Substitute.For<IMediator>());

        await tickets.SuspendAsync(reg.Id, "Sai email", default);
        await tickets.CorrectAsync(reg.Id, MemberEmail, "Đã đối chiếu", reissue: true, default);

        Assert.Equal(member.Id, (await h.LoadAsync(reg.Id)).ParticipantUserId);
        h.CurrentUser.UserId.Returns(wrong.Id);
        Assert.Empty(await h.ListMineAsync());
    }
}
