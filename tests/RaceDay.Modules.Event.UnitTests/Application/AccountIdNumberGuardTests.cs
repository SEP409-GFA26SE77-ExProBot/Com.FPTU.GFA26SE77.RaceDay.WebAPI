using Microsoft.Extensions.Configuration;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Iam.Contracts.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Đăng ký cho chính mình: CCCD phải trùng CCCD trong hồ sơ tài khoản.</summary>
public class AccountIdNumberGuardTests
{
    private static readonly Guid OwnerId = RegistrationGroupTests.OwnerId;

    private static IUserContactQuery Profile(string? idNumber)
    {
        var q = Substitute.For<IUserContactQuery>();
        q.GetIdNumberAsync(OwnerId, Arg.Any<CancellationToken>()).Returns(idNumber);
        return q;
    }

    [Theory]
    [InlineData("079200001234", "079200001234")]
    [InlineData("079 200 001 234", "079.200-001234")]
    [InlineData(null, "079200009999")]
    [InlineData("", "079200009999")]
    public async Task Allows_When_Profile_Matches_Or_Has_No_IdNumber(string? profile, string requested)
    {
        Assert.Null(await AccountIdNumberGuard.CheckAsync(Profile(profile), OwnerId, requested, CancellationToken.None));
    }

    [Theory]
    [InlineData("079200001234", "079200005678")]
    [InlineData("079200001234", null)]
    public async Task Rejects_When_IdNumber_Differs_From_Profile(string profile, string? requested)
    {
        var error = await AccountIdNumberGuard.CheckAsync(Profile(profile), OwnerId, requested, CancellationToken.None);
        Assert.Equal(AccountIdNumberGuard.MismatchMessage, error);
    }

    private static (CreateRegistrationGroupCommandHandler Handler, Guid EventId, Guid DistanceId) GroupSetup(string? profileId)
    {
        var race = RegistrationGroupTests.OpenRace();
        var events = Substitute.For<IRaceEventRepository>();
        var regs = Substitute.For<IEventRegistrationRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        events.TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        regs.ListByUserAsync(OwnerId, Arg.Any<CancellationToken>()).Returns([]);
        regs.ListActiveByUserEventAsync(race.Id, OwnerId, Arg.Any<CancellationToken>()).Returns([]);
        regs.ListActiveByEventAndIdNumbersAsync(race.Id, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        current.UserId.Returns(OwnerId);
        var handler = new CreateRegistrationGroupCommandHandler(
            events, regs, Substitute.For<IRegistrationGroupRepository>(), current, Substitute.For<IEventUnitOfWork>(),
            Substitute.For<IEventBus>(), RegistrationGroupTests.ClaimConfig(), Profile(profileId),
            RegistrationGroupTests.VerifiedAccounts(OwnerId));
        return (handler, race.Id, race.Distances.First().Id);
    }

    [Fact]
    public async Task Group_Self_Member_With_Other_IdNumber_Than_Profile_Is_Rejected()
    {
        var (handler, eventId, d10) = GroupSetup("079200001234");

        var ex = await Assert.ThrowsAsync<DomainException>(() => handler.Handle(
            new CreateRegistrationGroupCommand(eventId, [
                RegistrationGroupTests.Member(d10, "079200005678", isSelf: true),
                RegistrationGroupTests.Member(d10, "079200000002")], true),
            CancellationToken.None));

        Assert.Equal(AccountIdNumberGuard.MismatchMessage, ex.Message);
    }

    [Fact]
    public async Task Group_Proxy_Members_Are_Not_Tied_To_Owner_Profile()
    {
        var (handler, eventId, d10) = GroupSetup("079200001234");

        var dto = await handler.Handle(
            new CreateRegistrationGroupCommand(eventId, [
                RegistrationGroupTests.Member(d10, "079200001234", isSelf: true),
                RegistrationGroupTests.Member(d10, "079200000002")], true),
            CancellationToken.None);

        Assert.Equal(2, dto.Members.Count);
    }

    [Fact]
    public async Task Check_Member_Reports_Profile_Mismatch_For_Self_Only()
    {
        var regs = Substitute.For<IEventRegistrationRepository>();
        regs.ListActiveByEventAndIdNumbersAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(OwnerId);
        var handler = new CheckGroupMemberQueryHandler(regs, current, Profile("079200001234"));
        var eventId = Guid.NewGuid();

        var self = await handler.Handle(new CheckGroupMemberQuery(eventId, "079200005678", true), CancellationToken.None);
        var proxy = await handler.Handle(new CheckGroupMemberQuery(eventId, "079200005678", false), CancellationToken.None);

        Assert.False(self.Ok);
        Assert.Equal(AccountIdNumberGuard.MismatchMessage, self.Message);
        Assert.True(proxy.Ok);
    }
}
