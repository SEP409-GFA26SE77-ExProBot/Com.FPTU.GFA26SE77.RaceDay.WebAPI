using NSubstitute;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Application.Users.UpdateMe;
using RaceDay.Modules.Iam.Application.Users.UpdateUser;
using RaceDay.Modules.Iam.Domain.Roles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Iam.UnitTests.Application;

public class ProfileIdentityNumberTests
{
    private const string OriginalIdentity = "000123456789";

    private static User ExistingUser(Guid roleId)
    {
        var user = User.Create("runner@test.local", "runner", "hash", "Runner", roleId);
        user.UpdateProfile(user.FullName, null, null, Gender.Unknown, null, null, null, OriginalIdentity);
        return user;
    }

    [Theory]
    [InlineData("000987654321", "000987654321")]
    [InlineData("  b1234567  ", "B1234567")]
    [InlineData(null, OriginalIdentity)]
    [InlineData("", null)]
    public async Task UpdateMe_IdentityNumber_UpdatesNormalizesPreservesOrClears(string? input, string? expected)
    {
        var role = Role.Create("User");
        var user = ExistingUser(role.Id);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(user.Id);
        var users = Substitute.For<IUserRepository>();
        users.GetByIdWithProfileAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var roles = Substitute.For<IRoleRepository>();
        roles.GetByIdAsync(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        var uow = Substitute.For<IUnitOfWork>();
        var handler = new UpdateMyProfileCommandHandler(current, users, roles, uow, Substitute.For<IEventBus>());

        var result = await handler.Handle(new UpdateMyProfileCommand("Runner", null, null, null, GenderDto.Unknown, IdNumber: input), CancellationToken.None);

        Assert.Equal(expected, user.IdNumber);
        Assert.Equal(expected, result.IdNumber);
        users.Received(1).Update(user);
        await uow.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("000987654321", "000987654321")]
    [InlineData("  b1234567  ", "B1234567")]
    [InlineData(null, OriginalIdentity)]
    [InlineData("", null)]
    public async Task UpdateUser_IdentityNumber_UpdatesNormalizesPreservesOrClears(string? input, string? expected)
    {
        var role = Role.Create("User");
        var user = ExistingUser(role.Id);
        var users = Substitute.For<IUserRepository>();
        users.GetByIdWithProfileAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var roles = Substitute.For<IRoleRepository>();
        roles.GetByIdAsync(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        var handler = new UpdateUserCommandHandler(users, roles, Substitute.For<IUnitOfWork>(), Substitute.For<IEventBus>());

        await handler.Handle(new UpdateUserCommand(user.Id, user.Username, user.FullName, null, null,
            GenderDto.Unknown, role.Id, UserStatusDto.Active, null, null, null, input), CancellationToken.None);

        Assert.Equal(expected, user.IdNumber);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("000123456", true)] // hộ chiếu chỉ có số; CMND 9 số bị từ chối ở handler theo loại giấy tờ
    [InlineData("000123456789", true)]
    [InlineData("b1234567", true)]
    [InlineData("12345", false)]
    [InlineData("1234567890123", false)]
    [InlineData("AB-12345", false)]
    [InlineData("A123456789012345678901234567890", false)]
    public void ProfileValidators_IdentityNumber_ApplyTheSameRules(string? input, bool expected)
    {
        var self = new UpdateMyProfileCommand("Runner", null, null, null, GenderDto.Unknown, IdNumber: input);
        var admin = new UpdateUserCommand(Guid.NewGuid(), "runner", "Runner", null, null,
            GenderDto.Unknown, Guid.NewGuid(), UserStatusDto.Active, null, null, null, input);

        Assert.Equal(expected, new UpdateMyProfileCommandValidator().Validate(self).IsValid);
        Assert.Equal(expected, new UpdateUserCommandValidator().Validate(admin).IsValid);
    }

    [Theory]
    [InlineData(null, "000123456", false)] // CMND
    [InlineData(null, "000987654321", true)]
    [InlineData(null, "b1234567", true)]
    [InlineData("cccd", "b1234567", false)]
    [InlineData("cccd", "000123456", false)]
    [InlineData("cccd", "000987654321", true)]
    [InlineData("passport", "000123456", true)]
    [InlineData("passport", "b1234567", true)]
    [InlineData("passport", "000987654321", false)]
    public async Task New_number_must_match_the_document_type_of_the_photo(string? documentType, string number, bool allowed)
    {
        var role = Role.Create("User");
        var user = ExistingUser(role.Id);
        var users = Substitute.For<IUserRepository>();
        users.GetByIdWithProfileAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var roles = Substitute.For<IRoleRepository>();
        roles.GetByIdAsync(role.Id, Arg.Any<CancellationToken>()).Returns(role);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(user.Id);
        var photos = Substitute.For<IIdentityPhotoRepository>();
        photos.GetAsync(user.Id, Arg.Any<CancellationToken>()).Returns(documentType is null ? null
            : IdentityPhoto.Create(user.Id, documentType, false, "identity-photos/a", null, DateTime.UtcNow));

        Task Self() => new UpdateMyProfileCommandHandler(current, users, roles, Substitute.For<IUnitOfWork>(), Substitute.For<IEventBus>(), photos)
            .Handle(new UpdateMyProfileCommand("Runner", null, null, null, GenderDto.Unknown, IdNumber: number), CancellationToken.None);
        Task Admin() => new UpdateUserCommandHandler(users, roles, Substitute.For<IUnitOfWork>(), Substitute.For<IEventBus>(), photos)
            .Handle(new UpdateUserCommand(user.Id, user.Username, user.FullName, null, null,
                GenderDto.Unknown, role.Id, UserStatusDto.Active, null, null, null, number), CancellationToken.None);

        if (allowed)
        {
            await Self();
            await Admin();
            Assert.Equal(number.ToUpperInvariant(), user.IdNumber);
        }
        else
        {
            await Assert.ThrowsAsync<DomainException>(Self);
            await Assert.ThrowsAsync<DomainException>(Admin);
            Assert.Equal(OriginalIdentity, user.IdNumber);
        }
    }

    [Fact]
    public async Task Old_nine_digit_number_stays_when_another_field_changes()
    {
        var role = Role.Create("User");
        var user = User.Create("runner@test.local", "runner", "hash", "Runner", role.Id);
        user.UpdateProfile(user.FullName, null, null, Gender.Unknown, null, null, null, "123456789");
        var users = Substitute.For<IUserRepository>();
        users.GetByIdWithProfileAsync(user.Id, Arg.Any<CancellationToken>()).Returns(user);
        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(user.Id);

        var result = await new UpdateMyProfileCommandHandler(current, users, Substitute.For<IRoleRepository>(),
                Substitute.For<IUnitOfWork>(), Substitute.For<IEventBus>())
            .Handle(new UpdateMyProfileCommand("Tên Mới", null, null, null, GenderDto.Unknown, IdNumber: " 123456789 "), CancellationToken.None);

        Assert.Equal(("Tên Mới", "123456789"), (user.FullName, user.IdNumber));
        Assert.Contains("idNumber", result.MissingProfileFields!);
    }
}
