using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Roles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Infrastructure.Repositories;

namespace RaceDay.Modules.Event.IntegrationTests;

public class ClaimedProfileCompletionTests
{
    private static readonly ClaimedRunnerProfile Details = new("runner@test.vn", "Registered Runner",
        "0901234567", new DateOnly(2000, 2, 3), "Female", " b1234567 ");

    [Fact]
    public async Task Fills_missing_fields_and_reloads_the_tracked_profile_idempotently()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new IamDbContext(new DbContextOptionsBuilder<IamDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var role = Role.Create("User");
        var user = User.Create(Details.Email, "runner", "hash", "Runner", role.Id);
        user.ConfirmEmailVerification();
        db.AddRange(role, user);
        await db.SaveChangesAsync();
        var repository = new UserRepository(db);

        await repository.FillMissingProfileAsync(user.Id, Details);

        Assert.Equal("Runner", user.FullName);
        Assert.Equal(Details.Phone, user.Phone);
        Assert.Equal(Details.DateOfBirth, user.DateOfBirth);
        Assert.Equal(Gender.Female, user.Gender);
        Assert.Equal("B1234567", user.IdNumber);
        var updatedAt = user.UpdatedAt;
        await repository.FillMissingProfileAsync(user.Id, Details);
        Assert.Equal(updatedAt, user.UpdatedAt);
        db.ChangeTracker.Clear();
        Assert.Equal("B1234567", (await repository.GetByIdWithProfileAsync(user.Id))!.IdNumber);
    }

    [Fact]
    public async Task Preserves_existing_fields_including_changes_committed_after_the_account_was_loaded()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<IamDbContext>().UseSqlite(connection).Options;
        await using var db = new IamDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var role = Role.Create("User");
        var user = User.Create(Details.Email, "runner", "hash", "My Name", role.Id);
        user.ConfirmEmailVerification();
        user.SetAvatarUrl("https://example.com/avatar.png");
        db.AddRange(role, user);
        await db.SaveChangesAsync();

        await using (var otherRequest = new IamDbContext(options))
        {
            var latest = await otherRequest.Users.Include(x => x.Profile).SingleAsync();
            latest.UpdateProfile("My Name", "0911111111", new DateOnly(1998, 4, 5), Gender.Male,
                "My description", latest.Email, "0911111111", "000123456789");
            await otherRequest.SaveChangesAsync();
        }
        await new UserRepository(db).FillMissingProfileAsync(user.Id, Details);

        Assert.Equal("My Name", user.FullName);
        Assert.Equal("0911111111", user.Phone);
        Assert.Equal(new DateOnly(1998, 4, 5), user.DateOfBirth);
        Assert.Equal(Gender.Male, user.Gender);
        Assert.Equal("000123456789", user.IdNumber);
        Assert.Equal("https://example.com/avatar.png", user.Profile!.AvatarUrl);
        Assert.Equal("hash", user.PasswordHash);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Does_not_import_for_unverified_or_locked_accounts(bool verified, bool locked)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new IamDbContext(new DbContextOptionsBuilder<IamDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var role = Role.Create("User");
        var user = User.Create(Details.Email, "runner", "hash", "Runner", role.Id);
        if (verified) user.ConfirmEmailVerification();
        if (locked) user.Lock();
        db.AddRange(role, user);
        await db.SaveChangesAsync();
        await new UserRepository(db).FillMissingProfileAsync(user.Id, Details);
        Assert.Null(user.Phone);
        Assert.Null(user.IdNumber);
    }

    [Fact]
    public async Task A_different_recipient_email_cannot_populate_the_account()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new IamDbContext(new DbContextOptionsBuilder<IamDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var role = Role.Create("User");
        var user = User.Create("other@test.vn", "runner", "hash", "Runner", role.Id);
        user.ConfirmEmailVerification();
        db.AddRange(role, user);
        await db.SaveChangesAsync();
        await new UserRepository(db).FillMissingProfileAsync(user.Id, Details);
        Assert.Null(user.Phone);
        Assert.Null(user.IdNumber);
    }
}
