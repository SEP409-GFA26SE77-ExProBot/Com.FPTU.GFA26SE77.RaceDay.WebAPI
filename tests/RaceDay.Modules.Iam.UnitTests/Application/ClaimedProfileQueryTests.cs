using NSubstitute;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Users.GetUser;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Iam.UnitTests.Application;

public class ClaimedProfileQueryTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Profile_reads_repair_previously_claimed_accounts_when_registration_data_exists(bool hasClaim)
    {
        var user = User.Create("runner@test.vn", "runner", "hash", "Runner", Guid.NewGuid());
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(user.Id);
        var users = Substitute.For<IUserRepository>();
        users.GetByIdWithProfileAsync(user.Id, default).Returns(user);
        var profiles = Substitute.For<IClaimedRunnerProfileQuery>();
        var details = new ClaimedRunnerProfile(user.Email, user.FullName, "0901234567", null, "Male", "000123456789");
        profiles.GetAsync(user.Id, default).Returns(hasClaim ? details : null);
        var handler = new GetMyProfileQueryHandler(current, users, Substitute.For<IRoleRepository>(), profiles);

        var result = await handler.Handle(new GetMyProfileQuery(), default);

        Assert.Equal(user.Id, result.Id);
        await users.Received(hasClaim ? 1 : 0).FillMissingProfileAsync(user.Id, details, default);
    }
}
