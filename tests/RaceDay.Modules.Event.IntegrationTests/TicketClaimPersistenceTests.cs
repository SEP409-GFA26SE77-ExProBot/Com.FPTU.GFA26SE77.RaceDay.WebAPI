using System.Security.Cryptography;
using System.Text;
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
using RaceDay.Modules.Iam.Domain.Users;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

public class TicketClaimPersistenceTests
{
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
            "0900000000", null, null, "001234567890", null, null, null, null, null, null, null,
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
        var claim = new TicketClaims(db, users, current, new EventRegistrationRepository(db), config, Substitute.For<IMediator>());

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
