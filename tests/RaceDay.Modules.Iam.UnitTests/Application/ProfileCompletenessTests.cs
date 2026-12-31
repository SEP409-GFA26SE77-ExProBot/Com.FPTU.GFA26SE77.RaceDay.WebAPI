using Microsoft.Extensions.Configuration;
using NSubstitute;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Application.Users.GetUser;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Iam.UnitTests.Application;

public sealed class ProfileCompletenessTests
{
    private static readonly DateOnly Today = new(2026, 12, 31);

    [Theory]
    [InlineData("cccd", "079098001234", true)]
    [InlineData("cccd", "B1234567", false)]
    [InlineData("cccd", "123456789", false)]
    [InlineData("passport", "B1234567", true)]
    [InlineData("passport", "123456789", true)]
    [InlineData("passport", "079098001234", false)]
    [InlineData("passport", "B12", false)]
    public void Number_must_match_the_document_type(string documentType, string idNumber, bool valid)
        => Assert.Equal(valid ? [] : [ProfileFields.IdNumber],
            ProfileCompleteness.Missing(Runner(idNumber: idNumber), Photo(documentType), Today));

    [Theory]
    [InlineData("2012-12-31", false)] // đủ 14 tuổi hôm nay
    [InlineData("2013-01-01", true)]
    [InlineData("1990-05-05", false)]
    public void Guardian_document_is_only_for_runners_under_fourteen(string dateOfBirth, bool valid)
        => Assert.Equal(valid ? [] : [ProfileFields.IdentityPhoto],
            ProfileCompleteness.Missing(Runner(DateOnly.Parse(dateOfBirth)), Photo("cccd", guardian: true), Today));

    [Fact]
    public void New_account_is_missing_everything_but_the_name()
        => Assert.Equal(
            [ProfileFields.Phone, ProfileFields.DateOfBirth, ProfileFields.Gender, ProfileFields.IdNumber, ProfileFields.IdentityPhoto],
            ProfileCompleteness.Missing(User.Create("a@test.vn", "runner", "hash", "Tên", Guid.NewGuid()), null, Today));

    [Theory]
    [InlineData(null, true)]
    [InlineData("true", true)]
    [InlineData("không rõ", true)]
    [InlineData("false", false)]
    public async Task Requirement_is_on_unless_it_is_switched_off(string? setting, bool required)
    {
        var user = User.Create("a@test.vn", "runner", "hash", "Tên", Guid.NewGuid());
        var users = Substitute.For<IUserRepository>();
        users.GetByIdAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        users.GetByIdWithProfileAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var photos = Substitute.For<IIdentityPhotoRepository>();
        photos.GetAsync(user.Id, Arg.Any<CancellationToken>()).Returns(Photo("passport"));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ProfileCompleteness.RequiredSetting] = setting
        }).Build();
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(user.Id);

        var missing = await new ProfileCompletenessQuery(users, photos, config).ListMissingAsync(user.Id);
        var me = await new GetMyProfileQueryHandler(current, users, Substitute.For<IRoleRepository>(),
            Substitute.For<IClaimedRunnerProfileQuery>(), photos, config).Handle(new GetMyProfileQuery(), default);

        Assert.Equal(required, missing.Count > 0);
        Assert.Equal(missing, me.MissingProfileFields);
        Assert.Equal((true, "passport", false), (me.HasIdentityPhoto, me.IdentityDocumentType, me.IsGuardianDocument));
    }

    private static User Runner(DateOnly? dateOfBirth = null, string idNumber = "079098001234")
    {
        var user = User.Create("a@test.vn", "runner", "hash", "Tên", Guid.NewGuid());
        user.UpdateProfile("Tên", "0901239456", dateOfBirth ?? new DateOnly(1998, 2, 5), Gender.Male, null, null, null, idNumber);
        return user;
    }

    private static IdentityPhoto Photo(string documentType, bool guardian = false)
        => IdentityPhoto.Create(Guid.NewGuid(), documentType, guardian, "identity-photos/a", null, DateTime.UtcNow);
}
