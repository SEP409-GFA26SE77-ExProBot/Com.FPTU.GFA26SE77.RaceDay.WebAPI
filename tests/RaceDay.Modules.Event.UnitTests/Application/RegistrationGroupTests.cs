using Microsoft.Extensions.Configuration;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

/// <summary>Đăng ký nhóm: nhận vé qua email cho mọi giải, 1 CCCD 1 cự ly / giải, giữ chỗ all-or-nothing.</summary>
public class RegistrationGroupTests
{
    [Fact]
    public void RefundingAllMembersCancelsPaidGroup()
    {
        var group = RegistrationGroup.Create(Guid.NewGuid(), Guid.NewGuid(), 2);
        group.MarkPaid();
        group.MarkCancelledAfterRefund();
        group.MarkCancelledAfterRefund();
        Assert.Equal(RegistrationGroupStatus.Cancelled, group.Status);
        Assert.False(group.IsPaidAny);
    }

    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    internal static readonly Guid OwnerId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    internal static RaceEvent OpenRace(int capacity = 500)
    {
        var race = RaceEvent.CreateDraft(
            OrganizerId, "Fansipan Sky Race", "Sa Pa", new DateOnly(2027, 12, 14),
            new GeoPoint(22.3, 103.8), OrganizerInfo.Create("VietTrail", "admin@viettrail.vn", "02143871999"),
            800, tagline: "Roof of Indochina");
        var d10 = EventDistance.Create(race.Id, "10KM", 10, capacity, 500_000, "#F59E0B", type: "10K", routeGeometryJson: "{}");
        d10.SetBibConfig("10", 1, capacity);
        var d21 = EventDistance.Create(race.Id, "21KM", 21, capacity, 800_000, "#EF4444", type: "21K", routeGeometryJson: "{}");
        d21.SetBibConfig("21", 1, capacity);
        race.ReplaceDistances([d10, d21]);
        race.ReplaceDocuments([
            EventDocument.Create(race.Id, "official-letter", "Official letter", "official-letter.pdf", "/official-letter.pdf", true),
            EventDocument.Create(race.Id, "security", "Security plan", "security.pdf", "/security.pdf", true)]);
        race.SubmitForApproval();
        race.Approve();
        race.OpenRegistration();
        race.ClearDomainEvents();
        return race;
    }

    internal static GroupMemberInput Member(Guid distanceId, string idNumber, bool isSelf = false, string name = "Khách") => new(
        distanceId, isSelf, name, $"member-{Guid.NewGuid():N}@example.com", "0901111222", new DateOnly(1995, 1, 1), "Nam", idNumber,
        170, 60, "O+", "Ba", "0912345678", null, "M", null, ["none"], null, null);

    internal static IConfiguration ClaimConfig()
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:TicketClaim:WebOrigin"] = "https://raceday.test",
            ["Event:TicketClaim:SigningKey"] = "unit-test-claim-key-at-least-32-characters"
        }).Build();

    internal static IUserRepository VerifiedAccounts(Guid ownerId)
    {
        var user = User.Create("owner@example.com", "owner", "hash", "Owner", Guid.NewGuid());
        user.ConfirmEmailVerification();
        var users = Substitute.For<IUserRepository>();
        users.GetByIdAsync(ownerId, Arg.Any<CancellationToken>()).Returns(user);
        return users;
    }

    private sealed record Ctx(
        RaceEvent Race,
        IRaceEventRepository Events,
        IEventRegistrationRepository Regs,
        IRegistrationGroupRepository Groups,
        IEventUnitOfWork Uow,
        CreateRegistrationGroupCommandHandler Handler);

    private static Ctx Setup(RaceEvent? race = null)
    {
        race ??= OpenRace();
        var events = Substitute.For<IRaceEventRepository>();
        var regs = Substitute.For<IEventRegistrationRepository>();
        var groups = Substitute.For<IRegistrationGroupRepository>();
        var current = Substitute.For<ICurrentUserAccessor>();
        var uow = Substitute.For<IEventUnitOfWork>();
        events.GetByIdWithDetailsAsync(race.Id, Arg.Any<CancellationToken>()).Returns(race);
        events.TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(true);
        regs.ListByUserAsync(OwnerId, Arg.Any<CancellationToken>()).Returns([]);
        regs.ListActiveByUserEventAsync(race.Id, OwnerId, Arg.Any<CancellationToken>()).Returns([]);
        regs.ListActiveByEventAndIdNumbersAsync(race.Id, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        current.UserId.Returns(OwnerId);
        var handler = new CreateRegistrationGroupCommandHandler(
            events, regs, groups, current, uow, Substitute.For<IEventBus>(),
            ClaimConfig(), accounts: VerifiedAccounts(OwnerId));
        return new Ctx(race, events, regs, groups, uow, handler);
    }

    [Fact]
    public async Task Creates_Group_Claim_For_Event_Without_Allowlist()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First(d => d.Name == "10KM").Id;
        var d21 = ctx.Race.Distances.First(d => d.Name == "21KM").Id;
        var added = new List<EventRegistration>();
        await ctx.Regs.AddAsync(Arg.Do<EventRegistration>(added.Add), Arg.Any<CancellationToken>());

        var dto = await ctx.Handler.Handle(new CreateRegistrationGroupCommand(ctx.Race.Id, [
            Member(d21, "079000000001", isSelf: true, name: "Chủ nhóm"),
            Member(d10, "079000000002"),
            Member(d10, "079.000.000-003")], true), CancellationToken.None);

        Assert.Equal("pending_payment", dto.Status);
        Assert.Equal(3, dto.MemberCount);
        Assert.Equal(1_800_000m, dto.TotalAmount);
        Assert.Equal(3, added.Count);
        Assert.All(added, r => Assert.Equal(OwnerId, r.UserId));
        Assert.All(added, r => Assert.Equal(dto.Id, r.GroupId));
        Assert.Equal([false, true, true], added.Select(r => r.IsProxy));
        Assert.Equal("079000000003", added[2].IdNumberNormalized);
        Assert.All(added, r => Assert.True(r.HasSlotHold));
        Assert.All(added, r => Assert.True(r.RequiresTicketClaim));
        Assert.Equal("owner@example.com", added[0].RecipientEmailNormalized);
        Assert.Empty(ClaimConfig().GetSection("Event:TicketClaim:EventIds").GetChildren());
        await ctx.Groups.Received(1).AddAsync(Arg.Any<RegistrationGroup>(), Arg.Any<CancellationToken>());
        await ctx.Uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Saves_BibName_For_Each_Member()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First(d => d.Name == "10KM").Id;
        var added = new List<EventRegistration>();
        await ctx.Regs.AddAsync(Arg.Do<EventRegistration>(added.Add), Arg.Any<CancellationToken>());

        var dto = await ctx.Handler.Handle(new CreateRegistrationGroupCommand(ctx.Race.Id, [
            Member(d10, "079000000001", isSelf: true) with { BibName = "  An   Nguyen " },
            Member(d10, "079000000002") with { BibName = "Bình" },
            Member(d10, "079000000003")], true), CancellationToken.None);

        Assert.Equal(["An Nguyen", "Bình", null], added.Select(r => r.BibName));
        Assert.Equal(["An Nguyen", "Bình", null], dto.Members.Select(m => m.BibName));
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public void BibName_Is_Limited_To_40_Chars(int length, bool valid)
    {
        var member = Member(Guid.NewGuid(), "079000000001") with { BibName = new string('A', length) };
        Assert.Equal(valid, new GroupMemberInputValidator().Validate(member).IsValid);
    }

    [Fact]
    public async Task Rejects_Duplicate_IdNumber_Inside_Group()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First().Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(
            new CreateRegistrationGroupCommand(ctx.Race.Id, [Member(d10, "079000000001"), Member(d10, "079 000 000 001")], true),
            CancellationToken.None));

        Assert.Contains("trùng số CCCD", ex.Message);
        await ctx.Events.DidNotReceive().TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rejects_IdNumber_Already_Registered_On_Event_By_Someone_Else()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First().Id;
        var other = EventRegistration.Create(ctx.Race.Id, d10, Guid.NewGuid(), "Người khác", "o@x.vn", "0901111333",
            null, null, "079000000002", null, null, null, null, null, null, null, null, "[]", null, null, true);
        other.MarkPaidPendingApproval();
        ctx.Regs.ListActiveByEventAndIdNumbersAsync(ctx.Race.Id, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([other]);

        var ex = await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(
            new CreateRegistrationGroupCommand(ctx.Race.Id, [Member(d10, "079000000001"), Member(d10, "079000000002")], true),
            CancellationToken.None));

        Assert.Contains("Người 2", ex.Message);
        await ctx.Events.DidNotReceive().TryReserveDistanceSlotAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Releases_Reserved_Slots_When_One_Reservation_Fails()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First(d => d.Name == "10KM").Id;
        var d21 = ctx.Race.Distances.First(d => d.Name == "21KM").Id;
        ctx.Events.TryReserveDistanceSlotAsync(d21, Arg.Any<CancellationToken>()).Returns(false);

        await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(
            new CreateRegistrationGroupCommand(ctx.Race.Id, [
                Member(d10, "079000000001"), Member(d10, "079000000002"), Member(d21, "079000000003")], true),
            CancellationToken.None));

        await ctx.Events.Received(2).ReleaseDistanceSlotAsync(d10, Arg.Any<CancellationToken>());
        await ctx.Regs.DidNotReceive().AddAsync(Arg.Any<EventRegistration>(), Arg.Any<CancellationToken>());
        await ctx.Uow.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Rejects_When_Distance_Has_Fewer_Slots_Than_Members()
    {
        var ctx = Setup(OpenRace(capacity: 1));
        var d10 = ctx.Race.Distances.First().Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(
            new CreateRegistrationGroupCommand(ctx.Race.Id, [Member(d10, "079000000001"), Member(d10, "079000000002")], true),
            CancellationToken.None));

        Assert.Contains("chỉ còn 1 chỗ", ex.Message);
    }

    [Fact]
    public async Task Self_Member_Blocked_When_Owner_Already_Registered()
    {
        var ctx = Setup();
        var d10 = ctx.Race.Distances.First().Id;
        var mine = EventRegistration.Create(ctx.Race.Id, d10, OwnerId, "Chủ nhóm", "c@x.vn", "0901111333",
            null, null, "079000000009", null, null, null, null, null, null, null, null, "[]", null, null, true);
        mine.MarkPaidPendingApproval();
        ctx.Regs.ListActiveByUserEventAsync(ctx.Race.Id, OwnerId, Arg.Any<CancellationToken>()).Returns([mine]);

        var ex = await Assert.ThrowsAsync<DomainException>(() => ctx.Handler.Handle(
            new CreateRegistrationGroupCommand(ctx.Race.Id, [
                Member(d10, "079000000001", isSelf: true), Member(d10, "079000000002")], true),
            CancellationToken.None));

        Assert.Contains("Tôi cũng tham gia", ex.Message);
    }

    [Fact]
    public async Task RunnerSiblings_Of_A_Proxy_Member_Exclude_Other_Group_Members()
    {
        var race = OpenRace();
        var d10 = race.Distances.First().Id;
        var groupId = Guid.NewGuid();
        var a = EventRegistration.Create(race.Id, d10, OwnerId, "A", "a@x.vn", "0901111333",
            null, null, "079000000001", null, null, null, null, null, null, null, null, "[]", null, null, true, groupId, isProxy: true);
        var regs = Substitute.For<IEventRegistrationRepository>();
        regs.ListActiveByEventAndIdNumbersAsync(race.Id, Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns([a]);

        var siblings = await RunnerSiblings.ListActiveAsync(regs, a, CancellationToken.None);

        Assert.Single(siblings);
        await regs.DidNotReceive().ListActiveByUserEventAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(" 079.000-000 001 ", "079000000001")]
    [InlineData("b1234567", "B1234567")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void RunnerIdNumber_Normalizes(string? raw, string? expected)
        => Assert.Equal(expected, RunnerIdNumber.Normalize(raw));

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public void RegistrationGroup_Requires_2_To_10_Members(int count)
        => Assert.Throws<DomainException>(() => RegistrationGroup.Create(Guid.NewGuid(), OwnerId, count));
}
