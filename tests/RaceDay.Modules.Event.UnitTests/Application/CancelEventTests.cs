using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Cancellations;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>BTC huỷ giải (2026-12-14): hiệu lực ngay, chặn khi đã mở check-in; hoàn tiền giao cho Finance (Manager duyệt).</summary>
public class CancelEventTests
{
    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly DateTime Now = new(2027, 6, 1, 3, 0, 0, DateTimeKind.Utc);
    private const string Reason = "Không được cấp phép tổ chức do thời tiết xấu";

    private static RaceEvent OpenRace() => RegistrationGroupTests.OpenRace();

    private static EventRegistration Reg(RaceEvent race, RegistrationStatus target, string email = "r@example.com")
    {
        var d = race.Distances.First();
        var reg = EventRegistration.Create(
            race.Id, d.Id, Guid.NewGuid(), "Runner", email, "0901234567",
            null, null, null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        if (target is RegistrationStatus.PendingApproval or RegistrationStatus.Confirmed)
        {
            reg.MarkPaidPendingApproval();
        }

        if (target == RegistrationStatus.Confirmed)
        {
            reg.Confirm("10001");
        }

        return reg;
    }

    private sealed record Ctx(CancelRaceEventCommandHandler Handler, IEventBus Bus, IEmailSender Email);

    private static Ctx Setup(RaceEvent race, IReadOnlyList<EventRegistration> regs, Guid? caller = null)
    {
        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        var registrations = Substitute.For<IEventRegistrationRepository>();
        registrations.ListByEventAsync(race.Id, Arg.Any<CancellationToken>()).Returns(regs);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(caller ?? OrganizerId);
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(new DateTimeOffset(Now));
        var bus = Substitute.For<IEventBus>();

        var email = Substitute.For<IEmailSender>();
        var store = Substitute.For<INotificationDispatchStore>();
        store.ListSentKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(_ => new HashSet<string>());
        var notifier = new RaceNotificationService(
            email, Substitute.For<IUserPushNotifier>(), Substitute.For<IUserContactQuery>(), store,
            NullLogger<RaceNotificationService>.Instance);
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Frontend:UserAppUrl"] = "https://raceday.vn/login" })
            .Build();

        var handler = new CancelRaceEventCommandHandler(
            events, registrations, current, Substitute.For<IEventUnitOfWork>(), clock, bus, notifier, config);
        return new Ctx(handler, bus, email);
    }

    [Fact]
    public async Task Cancel_Hands_Paid_Tickets_To_Finance_Cancels_Unpaid_And_Emails_Ticket_Link()
    {
        var race = OpenRace();
        var confirmed = Reg(race, RegistrationStatus.Confirmed, "a@example.com");
        var pendingApproval = Reg(race, RegistrationStatus.PendingApproval, "b@example.com");
        var unpaid = Reg(race, RegistrationStatus.PendingPayment, "c@example.com");
        var ctx = Setup(race, [confirmed, pendingApproval, unpaid]);

        var result = await ctx.Handler.Handle(new CancelRaceEventCommand(race.Id, Reason), default);

        Assert.Equal(RaceEventStatus.Cancelled, race.Status);
        Assert.Equal(Reason, race.CancellationReason);
        Assert.Equal(Now, race.CancelledAtUtc);
        Assert.All(new[] { confirmed, pendingApproval, unpaid }, r => Assert.Equal(RegistrationStatus.Cancelled, r.Status));
        Assert.Equal(2, result.RefundCount);
        Assert.Equal(1_000_000m, result.RefundTotal);
        Assert.Equal(1, result.CancelledUnpaidCount);

        await ctx.Bus.Received(1).PublishAsync(
            Arg.Is<RaceEventCancelledIntegrationEvent>(e =>
                e.RaceEventId == race.Id
                && e.Reason == Reason
                && e.PaidRegistrationIds.Count == 2
                && e.PaidRegistrationIds.Contains(confirmed.Id)
                && e.PaidRegistrationIds.Contains(pendingApproval.Id)),
            Arg.Any<CancellationToken>());

        await ctx.Email.Received(1).SendAsync(
            Arg.Is<EmailMessage>(m => m.To == "a@example.com"
                && m.HtmlBody.Contains($"https://raceday.vn/my-registrations/{confirmed.Id}")),
            Arg.Any<CancellationToken>());
        await ctx.Email.Received(1).SendAsync(Arg.Is<EmailMessage>(m => m.To == "b@example.com"), Arg.Any<CancellationToken>());
        await ctx.Email.DidNotReceive().SendAsync(Arg.Is<EmailMessage>(m => m.To == "c@example.com"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_Blocked_When_A_Runner_Already_Checked_In()
    {
        var race = OpenRace();
        var reg = Reg(race, RegistrationStatus.Confirmed);
        reg.CheckIn(Guid.NewGuid());
        var ctx = Setup(race, [reg]);

        await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(new CancelRaceEventCommand(race.Id, Reason), default));
        Assert.Equal(RaceEventStatus.RegistrationOpen, race.Status);
        await ctx.Bus.DidNotReceive().PublishAsync(Arg.Any<RaceEventCancelledIntegrationEvent>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Cancel_Rejected_For_Non_Owner()
    {
        var race = OpenRace();
        var ctx = Setup(race, [], caller: Guid.NewGuid());

        await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(new CancelRaceEventCommand(race.Id, Reason), default));
    }

    [Fact]
    public void Domain_Cancel_Blocked_Once_CheckIn_Window_Opened()
    {
        var race = OpenRace();
        Assert.Throws<DomainException>(() => race.CancelByOrganizer(Reason, Now, checkInOpensAtUtc: Now.AddMinutes(-1)));
        race.CancelByOrganizer(Reason, Now, checkInOpensAtUtc: Now.AddMinutes(1));
        Assert.Equal(RaceEventStatus.Cancelled, race.Status);
        Assert.Throws<DomainException>(() => race.CancelByOrganizer(Reason, Now, null));
    }

    [Fact]
    public void Domain_Cancel_Requires_Reason()
    {
        var race = OpenRace();
        Assert.Throws<DomainException>(() => race.CancelByOrganizer("ngắn", Now, null));
    }
}
