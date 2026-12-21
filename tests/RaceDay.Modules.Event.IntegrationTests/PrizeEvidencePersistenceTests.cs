using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Infrastructure.Repositories;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.IntegrationTests;

public class PrizeEvidencePersistenceTests
{
    [Fact]
    public async Task Concurrent_confirmations_commit_one_set_of_files_and_enforce_access()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<EventDbContext>().UseSqlite(connection).Options;
        await using var db = new EventDbContext(options);
        // SQLite has no PostgreSQL jsonb casts. Execute the generated DDL without format substitution.
        await using var schema = connection.CreateCommand();
        schema.CommandText = db.Database.GenerateCreateScript().Replace("::jsonb", "");
        await schema.ExecuteNonQueryAsync();
        var now = DateTime.UtcNow;
        var owner = Guid.NewGuid();
        var race = RaceEvent.CreateDraft(owner, "Run", "Ha Noi", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        var distance = EventDistance.Create(race.Id, "10K", 10, 100, 0);
        race.ReplaceDistances([distance]);
        var reg = EventRegistration.Create(race.Id, distance.Id, Guid.NewGuid(), "Runner", "test@example.org",
            "0901111222", null, "male", null, null, null, null, null, null, null, null, null, "[]", null, null, true);
        reg.MarkPaidPendingApproval();
        reg.Confirm("1001");
        var prize = EventPrize.Create(race.Id, distance.Id, PrizeGender.Male, 1, "Top", 50000, null, now);
        var award = EventPrizeAward.Create(prize, reg.Id, reg.UserId, now);
        award.SubmitBankAccount("ACB", "123456789", "A", now);
        db.AddRange(race, reg, prize, award);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var events = Substitute.For<IRaceEventRepository>();
        events.GetByIdWithDetailsAsync(race.Id, default).Returns(race);
        var registrations = Substitute.For<IEventRegistrationRepository>();
        registrations.GetByIdAsync(reg.Id, default).Returns(reg);
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(owner);
        var storage = Substitute.For<IFileStorage>();
        var failUpload = true;
        storage.UploadAsync(Arg.Any<Stream>(), Arg.Any<string>(), Arg.Any<string>(), "prize-evidence", Arg.Any<CancellationToken>())
            .Returns(call => failUpload
                ? Task.FromException<StoredFile>(new IOException())
                : Task.FromResult(new StoredFile(call.ArgAt<string>(1),
                    $"https://cdn.example/prize-evidence/{Guid.NewGuid():N}{Path.GetExtension(call.ArgAt<string>(1))}",
                    call.ArgAt<string>(2), call.Arg<Stream>().Length)));
        PrizeEvidenceService Service(EventDbContext context) => new(new PrizeEvidenceStore(context, storage,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PrizeEvidenceStore>.Instance),
            new EventPrizeAwardRepository(context), registrations, events, user, TimeProvider.System);
        var service = Service(db);
        var bytes = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");
        Task<StoredFile> Upload(Guid target, string purpose) => service.UploadAsync(target, purpose,
            new MemoryStream(bytes), bytes.Length, "photo.png", "image/png", default);
        var bus = Substitute.For<IEventBus>();
        var repo = new EventPrizeAwardRepository(db);
        var uow = new EventUnitOfWork(db);
        var pay = new ConfirmPrizePaidCommandHandler(events, registrations, repo, user, uow, bus, service, TimeProvider.System);
        var otherRace = RaceEvent.CreateDraft(owner, "Other", "Ha Noi", new DateOnly(2026, 12, 6),
            new GeoPoint(21, 105), OrganizerInfo.Create("BTC", "btc@test.vn", "0901234567"), 100);
        events.GetByIdWithDetailsAsync(otherRace.Id, default).Returns(otherRace);
        var wrongEvent = await Assert.ThrowsAsync<DomainException>(() =>
            pay.Handle(new(otherRace.Id, award.Id, []), default));
        Assert.Equal("PRIZE_AWARD_NOT_FOUND", wrongEvent.Code);
        Assert.Equal("EVIDENCE_STORAGE_UNAVAILABLE", (await Assert.ThrowsAsync<DomainException>(
            () => Upload(award.Id, PrizeEvidence.Payment))).Code);
        Assert.Empty(await db.Set<PrizeEvidence>().ToListAsync());
        failUpload = false;
        var proof = await Upload(award.Id, PrizeEvidence.Payment);
        var other = await Upload(award.Id, PrizeEvidence.Payment);
        registrations.ListByEventAsync(race.Id, default).Returns(new[] { reg });
        db.ChangeTracker.Clear();
        await using var concurrent = new EventDbContext(options);
        var first = (await new EventPrizeAwardRepository(db).GetByIdAsync(award.Id))!;
        var second = (await new EventPrizeAwardRepository(concurrent).GetByIdAsync(award.Id))!;
        Assert.Empty(PrizeApi.ToRunnerDto(first).PaymentEvidenceLinks);
        Assert.StartsWith("https://cdn.example/prize-evidence/", proof.FileUrl);
        Assert.Equal("photo.png", proof.FileName);
        foreach (var invalid in new[] { new[] { proof.FileUrl + "?modified" }, new[] { proof.FileUrl, proof.FileUrl },
                     new[] { "https://cdn.example/prize-evidence/unknown.png" }, new[] { proof.FileUrl, other.FileUrl } })
            await Assert.ThrowsAsync<DomainException>(() => pay.Handle(new(race.Id, award.Id, invalid), default));
        Assert.Equal(PrizeAwardStatus.Notified, first.Status);
        var unauthorized = Guid.NewGuid();
        user.UserId.Returns(unauthorized);
        Assert.Equal("EVIDENCE_ACCESS_DENIED", (await Assert.ThrowsAsync<DomainException>(
            () => service.ResolveAsync(first, PrizeEvidence.Payment, [proof.FileUrl], default))).Code);
        user.UserId.Returns(owner);
        var paid = await pay.Handle(new(race.Id, award.Id, [proof.FileUrl]), default);
        Assert.Equal(proof.FileUrl, Assert.Single(paid.PaymentEvidenceLinks));
        second.ConfirmPaid(owner, now, await Service(concurrent).ResolveAsync(second, PrizeEvidence.Payment, [other.FileUrl], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => concurrent.SaveChangesAsync());
        db.ChangeTracker.Clear();
        Assert.Single(await db.Set<PrizeEvidence>().Where(f => f.AttachedAtUtc != null).ToListAsync());
        var loaded = Assert.Single(await new EventPrizeAwardRepository(db).ListByEventAsync(race.Id));
        Assert.Equal(PrizeAwardStatus.Paid, loaded.Status);
        Assert.Equal(proof.FileUrl, Assert.Single(PrizeApi.ToRunnerDto(loaded).PaymentEvidenceLinks));
        var list = new ListOrganizerPrizeAwardsQueryHandler(events, registrations, Substitute.For<IEventPrizeRepository>(), repo, user);
        var dtoPaid = await list.Handle(new(race.Id), default);
        var id = (await db.Set<PrizeEvidence>().SingleAsync(f => f.FileUrl == proof.FileUrl)).Id;
        await Assert.ThrowsAsync<DomainException>(() => service.ReadAsync(id, default));
        user.UserId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => Upload(award.Id, PrizeEvidence.Payment));
        await Assert.ThrowsAsync<DomainException>(() => Upload(reg.Id, PrizeEvidence.Receipt));
        user.UserId.Returns(reg.UserId);
        await Assert.ThrowsAsync<DomainException>(() => service.ResolveAsync(loaded, PrizeEvidence.Receipt, [proof.FileUrl], default));

        // Exercise the alternative dispute branch without committing it over the receipt fixture.
        var dispute = new ReportPrizeNotReceivedCommandHandler(events, registrations, repo,
            Substitute.For<IEventReportRepository>(), Substitute.For<IEventComplaintRepository>(), user,
            Substitute.For<IEventUnitOfWork>(), bus, service, TimeProvider.System);
        var disputed = await dispute.Handle(new(reg.Id, "Chưa nhận tiền", ["https://example.org/results"]), default);
        Assert.Single(disputed.PaymentEvidenceLinks);
        Assert.Empty(disputed.DisputeEvidenceLinks);
        Assert.Equal("not_received", disputed.Status);
        db.ChangeTracker.Clear();

        var disputeProof = await service.UploadAsync(reg.Id, PrizeEvidence.Dispute,
            new MemoryStream([255, 216, 255, 255, 217]), 5, "dispute.jpg", "image/jpeg", default);
        Assert.Single(await service.ResolveAsync(loaded, PrizeEvidence.Dispute, [disputeProof.FileUrl], default));
        await Assert.ThrowsAsync<DomainException>(() =>
            service.ResolveAsync(loaded, PrizeEvidence.Receipt, [disputeProof.FileUrl], default));
        var withPhoto = await dispute.Handle(new(reg.Id, null, [disputeProof.FileUrl]), default);
        Assert.Equal(disputeProof.FileUrl, Assert.Single(withPhoto.DisputeEvidenceLinks));
        db.ChangeTracker.Clear();
        var receiptBytes = Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA");
        var receipt = await service.UploadAsync(reg.Id, PrizeEvidence.Receipt, new MemoryStream(receiptBytes),
            receiptBytes.Length, "receipt.webp", "image/webp", default);
        db.ChangeTracker.Clear();
        var receive = new ConfirmPrizeReceivedCommandHandler(registrations, repo, user, uow, bus, service, TimeProvider.System);
        var command = new ConfirmPrizeReceivedCommand(reg.Id, [receipt.FileUrl]);
        var response = await receive.Handle(command, default);
        Assert.Equal("received", response.Status);
        Assert.Equal(proof.FileUrl, Assert.Single(response.PaymentEvidenceLinks));
        Assert.Equal(receipt.FileUrl, Assert.Single(response.ReceiptEvidenceLinks));
        await Assert.ThrowsAsync<DomainException>(() => receive.Handle(command, default));
        db.ChangeTracker.Clear();
        var saved = Assert.Single(await repo.ListByRegistrationIdsAsync([reg.Id]));
        Assert.Equal(PrizeAwardStatus.Received, saved.Status);
        Assert.Equal(2, saved.Evidence.Count); // Only attached files are included.
        Assert.Equal(4, await db.Set<PrizeEvidence>().CountAsync(f => f.FileUrl != null));
        Assert.Empty(await db.Set<PrizeEvidenceContent>().ToListAsync());

        user.UserId.Returns(owner);
        var organizer = new ListOrganizerPrizeAwardsQueryHandler(events, registrations, Substitute.For<IEventPrizeRepository>(), repo, user);
        var item = Assert.Single((await organizer.Handle(new(race.Id), default)).Items);
        Assert.Single(item.PaymentEvidenceLinks);
        Assert.Single(item.ReceiptEvidenceLinks);

        // Recreate a legacy row to exercise the old ticket endpoint's authorized read path.
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE prize_evidence SET FileUrl = NULL WHERE Id = {id}");
        db.Add(new PrizeEvidenceContent { Id = id, Bytes = bytes });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(bytes, (await service.ReadAsync(id, default)).Bytes);
        user.UserId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => service.ReadAsync(id, default));
        var ticketDto = RaceDay.Modules.Event.Application.Registrations.RegistrationDtoMapper.ToDto(reg, race, distance, [], response);
        Assert.Equal(response, ticketDto.Prize);
        Assert.Equal(proof.FileUrl, Assert.Single(Assert.Single(dtoPaid.Items).PaymentEvidenceLinks));
        user.UserId.Returns(Guid.NewGuid());
        await Assert.ThrowsAsync<DomainException>(() => organizer.Handle(new(race.Id), default));
    }
}
