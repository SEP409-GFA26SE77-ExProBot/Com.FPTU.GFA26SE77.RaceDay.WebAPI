using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Registrations;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Modules.Iam.Application.Abstractions;
using RaceDay.Modules.Iam.Application.Auth.Register;
using RaceDay.Modules.Iam.Application.Users;
using RaceDay.Modules.Iam.Contracts.Profiles;
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Modules.Iam.Domain.Roles;
using RaceDay.Modules.Iam.Infrastructure.Persistence;
using RaceDay.Modules.Iam.Infrastructure.Repositories;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

public class TicketClaimPersistenceTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Claim_profile_repair_preserves_phone_cleared_during_invitation_signup(bool invitationSignup)
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new IamDbContext(new DbContextOptionsBuilder<IamDbContext>().UseSqlite(connection).Options);
        await db.Database.EnsureCreatedAsync();
        var role = Role.Create("User", "Runner");
        var user = User.Create("runner@test.vn", "runner", "hash", "Edited Runner", role.Id);
        if (invitationSignup) user.ProtectTicketClaimCredentials();
        user.ConfirmEmailVerification();
        db.AddRange(role, user);
        await db.SaveChangesAsync();
        var users = new UserRepository(db);

        await users.FillMissingProfileAsync(user.Id, new ClaimedRunnerProfile(
            user.Email, "Original Runner", "0900000000", new DateOnly(2000, 2, 3), "Female", "001234567890"));

        Assert.Equal("Edited Runner", user.FullName);
        Assert.Equal(invitationSignup ? null : "0900000000", user.Phone);
        Assert.Equal("001234567890", user.IdNumber);
    }

    [Fact]
    public async Task Resend_revokes_link_then_only_verified_recipient_can_claim_idempotently()
    {
        const string key = "local-only-test-key-for-invitation-claims";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Event:TicketClaim:SigningKey"] = key
        }).Build();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var db = new EventDbContext(new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options);
        await using var createTables = connection.CreateCommand();
        createTables.CommandText = db.Database.GenerateCreateScript().Replace("::jsonb", "", StringComparison.Ordinal);
        await createTables.ExecuteNonQueryAsync();
        var race = RaceEvent.CreateDraft(Guid.NewGuid(), "Claim race", "Da Nang",
            DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7)), new GeoPoint(16, 108),
            OrganizerInfo.Create("Organizer", "org@test.vn", "0900000000"), 50);
        var distance = EventDistance.Create(race.Id, "10K", 10, 50, 0);
        race.ReplaceDistances([distance]);
        var owner = Guid.NewGuid();
        var group = RegistrationGroup.Create(race.Id, owner, 2);
        var recipient = CreateAccount("runner", "runner@test.vn", verified: true);
        var wrong = CreateAccount("other", "other@test.vn", verified: true);
        var reg = EventRegistration.Create(race.Id, distance.Id, owner, "Runner", recipient.Email,
            "0900000000", new DateOnly(2000, 2, 3), "Female", "001234567890", null, null, null, null, null, null, null,
            null, "[]", null, null, true, group.Id, true);
        reg.RequireTicketClaim(recipient.Email);
        reg.MarkPaidPendingApproval();
        reg.QueueTicketClaim(DateTime.UtcNow.AddMinutes(-5), DateTime.UtcNow.AddHours(1));
        var original = Token(reg);
        db.AddRange(race, group, reg);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var current = Substitute.For<ICurrentUserAccessor>();
        current.UserId.Returns(owner);
        var users = Substitute.For<IUserRepository>();
        users.GetByIdAsync(wrong.Id, Arg.Any<CancellationToken>()).Returns(wrong);
        users.GetByIdAsync(recipient.Id, Arg.Any<CancellationToken>()).Returns(recipient);
        var mediator = Substitute.For<IMediator>();
        var claim = new TicketClaims(db, users, current, new EventRegistrationRepository(db), config, mediator);

        var context = JsonSerializer.SerializeToElement(await claim.ContextAsync(original, default));
        Assert.Equal(recipient.Email, context.GetProperty("email").GetString());
        Assert.Equal("Runner", context.GetProperty("FullName").GetString());
        Assert.Equal("0900000000", context.GetProperty("Phone").GetString());

        await claim.RegisterAsync(original, "newrunner", "Password1!", default);
        await mediator.Received(1).Send(Arg.Is<RegisterUserCommand>(command =>
            command.FullName == "Runner" && command.Phone == "0900000000"
            && command.DateOfBirth == new DateOnly(2000, 2, 3) && command.Gender == GenderDto.Female
            && command.InvitationOnly), Arg.Any<CancellationToken>());

        await claim.RegisterAsync(original, "editedrunner", "Password1!", default, "  Edited Runner  ", "0912345678");
        await mediator.Received(1).Send(Arg.Is<RegisterUserCommand>(command =>
            command.Email == recipient.Email && command.FullName == "Edited Runner" && command.Phone == "0912345678"
            && command.InvitationOnly), Arg.Any<CancellationToken>());
        await claim.RegisterAsync(original, "nophone", "Password1!", default, "Runner", "");
        await mediator.Received(1).Send(Arg.Is<RegisterUserCommand>(command =>
            command.Username == "nophone" && command.Phone == null), Arg.Any<CancellationToken>());
        var unchanged = await db.Registrations.SingleAsync();
        Assert.Equal("Runner", unchanged.FullName);
        Assert.Equal("0900000000", unchanged.Phone);
        Assert.Equal(recipient.Email, unchanged.RecipientEmailNormalized);

        await claim.ResendAsync(group.Id, reg.Id, default);
        await Assert.ThrowsAsync<DomainException>(() => claim.ContextAsync(original, default));
        var updated = await db.Registrations.SingleAsync();
        var renewed = Token(updated);
        Assert.NotEqual(original, renewed);
        current.UserId.Returns(wrong.Id);
        await Assert.ThrowsAsync<DomainException>(() => claim.AcceptAsync(renewed, default));
        current.UserId.Returns(recipient.Id);
        Assert.Equal(reg.Id, await claim.AcceptAsync(renewed, default));
        db.ChangeTracker.Clear();
        Assert.Equal(reg.Id, await claim.AcceptAsync(renewed, default));
        updated = await db.Registrations.SingleAsync();
        Assert.Equal(owner, updated.UserId);
        Assert.Equal(recipient.Id, updated.ParticipantUserId);
        Assert.Equal(RegistrationStatus.PendingApproval, updated.Status);
        Assert.Null(RegistrationDtoMapper.ToDto(updated, viewerIsParticipant: true).QrPayload);
        await users.Received(2).FillMissingProfileAsync(recipient.Id, Arg.Is<ClaimedRunnerProfile>(profile =>
            profile.Email == recipient.Email && profile.Phone == "0900000000"
            && profile.DateOfBirth == new DateOnly(2000, 2, 3) && profile.IdNumber == "001234567890"), default);
        var profiles = new ClaimedRunnerProfileQuery(db);
        Assert.Equal("001234567890", (await profiles.GetAsync(recipient.Id))!.IdNumber);
        Assert.Null(await profiles.GetAsync(owner));
        Assert.Null(await profiles.GetAsync(wrong.Id));
        updated.SuspendTicket(owner, "Đối chiếu", DateTime.UtcNow);
        await db.SaveChangesAsync();
        Assert.Null(await profiles.GetAsync(recipient.Id));

        static User CreateAccount(string username, string email, bool verified)
        {
            var user = User.Create(email, username, "hash", username, Guid.NewGuid());
            if (verified) user.ConfirmEmailVerification();
            return user;
        }

        static string Token(EventRegistration registration)
        {
            var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(key),
                Encoding.ASCII.GetBytes($"ticket-claim-v1:{registration.Id:N}:{registration.TicketRevision:N}"));
            return $"{registration.Id:N}.{Convert.ToHexStringLower(digest)}";
        }
    }
}
