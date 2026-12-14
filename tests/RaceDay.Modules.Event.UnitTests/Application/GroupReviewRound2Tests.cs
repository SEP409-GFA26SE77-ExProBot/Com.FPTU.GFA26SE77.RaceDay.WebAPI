using Microsoft.Extensions.Configuration;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Notifications;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Application.Validation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Review lần 2 của đăng ký nhóm: thông báo, chuyển đơn, trạng thái nhóm, CCCD chỉ toàn dấu.</summary>
public class GroupReviewRound2Tests
{
    private static readonly Guid OwnerId = RegistrationGroupTests.OwnerId;

    private static EventRegistration Reg(Guid eventId, Guid distanceId, string idNumber, Guid? groupId = null, bool isProxy = false)
        => EventRegistration.Create(
            eventId, distanceId, OwnerId, "Người thử", "a@example.com", "0901234567", new DateOnly(1995, 1, 1), "Nam",
            idNumber, null, null, "O", "Liên hệ", "0907654321", null, "M", null, "[\"none\"]", null, null, true,
            groupId, isProxy);

    [Fact]
    public void Notification_key_is_per_registration_for_proxies_and_per_user_for_self()
    {
        var eventId = Guid.NewGuid();
        var distanceId = Guid.NewGuid();
        var groupId = Guid.NewGuid();
        var self = Reg(eventId, distanceId, "079200000001", groupId);
        var proxyA = Reg(eventId, distanceId, "079200000002", groupId, isProxy: true);
        var proxyB = Reg(eventId, distanceId, "079200000003", groupId, isProxy: true);

        var keys = new[] { self, proxyA, proxyB }.Select(RaceNotificationService.Recipient).ToList();

        Assert.Equal(OwnerId.ToString(), keys[0]); // đơn chính chủ giữ khóa cũ → không gửi lại lần nữa sau khi deploy
        Assert.Equal(3, keys.Distinct().Count());
    }

    [Fact]
    public async Task Single_registration_is_refused_while_owner_has_pending_group()
    {
        var race = RegistrationGroupTests.OpenRace();
        var distanceId = race.Distances.First().Id;
        var groupMember = Reg(race.Id, distanceId, "079200000001", Guid.NewGuid());
        var events = Substitute.For<IRaceEventRepository>();
        var regs = Substitute.For<IEventRegistrationRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        regs.ListByUserAsync(OwnerId, Arg.Any<CancellationToken>()).Returns([groupMember]);
        regs.ListActiveByUserEventAsync(race.Id, OwnerId, Arg.Any<CancellationToken>()).Returns([groupMember]);
        current.UserId.Returns(OwnerId);
        var handler = new CreateRegistrationCommandHandler(
            events, regs, current, Substitute.For<IEventUnitOfWork>(), Substitute.For<IEventBus>(),
            new ConfigurationBuilder().Build());

        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateRegistrationCommand(
                race.Id, distanceId, "Người thử", "a@example.com", "0901234567", new DateOnly(1995, 1, 1), "Nam",
                "079200000001", null, null, "O", "Liên hệ", "0907654321", null, "M", null, ["none"], null, null, true),
            CancellationToken.None));

        Assert.Equal(PendingGroupGuard.Message, ex.Message);
        await events.DidNotReceive().TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        Assert.Equal(RegistrationStatus.PendingPayment, groupMember.Status);
    }

    [Fact]
    public void Group_with_a_refunded_member_is_not_overwritten_to_paid()
    {
        var group = RegistrationGroup.Create(Guid.NewGuid(), OwnerId, 2);

        group.MarkPaid();               // người 1 khôi phục được
        group.MarkPartiallyRefunded();  // người 2 hết chỗ → hoàn tiền
        group.MarkPaid();               // xử lý lại người 1 không ghi đè

        Assert.Equal(RegistrationGroupStatus.PartiallyRefunded, group.Status);
        Assert.Throws<DomainException>(group.Cancel);
    }

    [Theory]
    [InlineData("------", false)]
    [InlineData(" . - ", false)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("079200000123", true)]
    public void Punctuation_only_id_number_is_invalid(string? idNumber, bool valid)
        => Assert.Equal(valid, InputRules.IsValidOptionalIdNumber(idNumber));

    [Fact]
    public async Task Check_member_rejects_punctuation_only_id_number()
    {
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OwnerId);
        var handler = new CheckGroupMemberQueryHandler(Substitute.For<IEventRegistrationRepository>(), current);

        var dto = await handler.Handle(new CheckGroupMemberQuery(Guid.NewGuid(), "------", false), CancellationToken.None);

        Assert.False(dto.Ok);
    }
}
