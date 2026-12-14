using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Notifications;
using RaceDay.Modules.Iam.Domain.Notifications;
using RaceDay.Modules.Iam.Infrastructure.Notifications;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.UnitTests.Notifications;

public class UserPushNotificationTests
{
    [Fact]
    public void UserDeviceToken_Reassign_Updates_Owner_And_Platform()
    {
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();
        var created = DateTime.UtcNow.AddHours(-2);
        var updated = DateTime.UtcNow;

        var entity = UserDeviceToken.Create(userA, "fcm-tok-123", "WEB", "Chrome", created);
        Assert.Equal(userA, entity.UserId);
        Assert.Equal("web", entity.Platform);

        entity.Reassign(userB, "android", "Pixel", updated);
        Assert.Equal(userB, entity.UserId);
        Assert.Equal("android", entity.Platform);
        Assert.Equal("Pixel", entity.DeviceLabel);
        Assert.Equal(updated, entity.LastSeenAtUtc);
    }

    [Fact]
    public void UserDeviceToken_Invalid_Platform_Throws()
    {
        Assert.Throws<DomainException>(() =>
            UserDeviceToken.Create(Guid.NewGuid(), "tok", "blackberry", null, DateTime.UtcNow));
    }

    [Fact]
    public async Task RegisterPushToken_Reassigns_Existing_Token_Instead_Of_Creating_Duplicate()
    {
        var userId = Guid.NewGuid();
        var repo = Substitute.For<IUserDeviceTokenRepository>();
        var currentUser = Substitute.For<ICurrentUserAccessor>();
        var uow = Substitute.For<IUnitOfWork>();
        currentUser.UserId.Returns(userId);

        var existing = UserDeviceToken.Create(Guid.NewGuid(), "tok-shared", "web", "Old", DateTime.UtcNow.AddDays(-1));
        repo.GetByTokenAsync("tok-shared", Arg.Any<CancellationToken>()).Returns(existing);

        var dto = await new RegisterPushTokenCommandHandler(repo, currentUser, uow)
            .Handle(new RegisterPushTokenCommand("tok-shared", "web", "Chrome"), CancellationToken.None);

        Assert.Equal(userId, existing.UserId);
        Assert.Equal("Chrome", dto.DeviceLabel);
        await repo.DidNotReceive().AddAsync(Arg.Any<UserDeviceToken>(), Arg.Any<CancellationToken>());
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UserPushNotifier_Prunes_Invalid_Tokens_Returned_By_Sender()
    {
        var userId = Guid.NewGuid();
        var repo = Substitute.For<IUserDeviceTokenRepository>();
        var sender = Substitute.For<IPushNotificationSender>();

        repo.ListTokensByUserIdsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(["valid-tok", "dead-tok"]);
        sender.SendToTokensAsync(
                Arg.Any<IReadOnlyList<string>>(),
                Arg.Any<PushMessage>(),
                Arg.Any<CancellationToken>())
            .Returns(new PushDispatchResult(1, 1, ["dead-tok"]));

        var notifier = new UserPushNotifier(repo, sender, NullLogger<UserPushNotifier>.Instance);
        var result = await notifier.SendToUserAsync(userId, new PushMessage("Hi", "Test"));

        Assert.Equal(1, result.SentCount);
        await repo.Received(1).RemoveTokensAsync(
            Arg.Is<IReadOnlyCollection<string>>(c => c.SequenceEqual(new[] { "dead-tok" })),
            Arg.Any<CancellationToken>());
    }
}
