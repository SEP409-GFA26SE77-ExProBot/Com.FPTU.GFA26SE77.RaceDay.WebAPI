using NSubstitute;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.UnitTests.Application;

public sealed class PrizeEvidenceTests
{
    private readonly Guid _actor = Guid.NewGuid();
    private readonly DateTime _now = DateTime.UtcNow;
    private readonly IPrizeEvidenceStore _store = Substitute.For<IPrizeEvidenceStore>();
    private readonly PrizeEvidenceService _service;
    private readonly EventPrizeAward _award;

    public PrizeEvidenceTests()
    {
        var user = Substitute.For<ICurrentUserAccessor>();
        user.UserId.Returns(_actor);
        _service = new(_store, Substitute.For<IEventPrizeAwardRepository>(), Substitute.For<IEventRegistrationRepository>(),
            Substitute.For<IRaceEventRepository>(), user, TimeProvider.System);
        var prize = EventPrize.Create(Guid.NewGuid(), Guid.NewGuid(), PrizeGender.Male, 1, "Top", 1000, null, _now);
        _award = EventPrizeAward.Create(prize, Guid.NewGuid(), Guid.NewGuid(), _now);
        _award.SubmitBankAccount("ACB", "123456789", "A", _now);
    }

    [Fact]
    public void Historical_dispute_uses_report_timestamp_even_after_repayment()
    {
        var first = Payment();
        _award.ConfirmPaid(_actor, _now, [first]);
        var dispute = PrizeEvidence.Upload(_award, _award.RunnerUserId, PrizeEvidence.Dispute,
            "image/jpeg", "dispute", _now);
        var reported = _now.AddMinutes(1);
        _award.ReportNotReceived(reported, [dispute]);
        _award.ConfirmPaid(_actor, _now.AddMinutes(2), [Payment("retry")]);
        _award.ReportNotReceived(_now.AddMinutes(3));
        Assert.Equal(1, PrizeDisputeLink.HistoricalAttempt(_award.Evidence, reported));
        Assert.Equal(2, PrizeDisputeLink.HistoricalAttempt(_award.Evidence, _now.AddMinutes(3)));
        Assert.Equal(0, PrizeDisputeLink.HistoricalAttempt(_award.Evidence, reported.AddSeconds(1)));
        Assert.Equal(0, PrizeDisputeLink.HistoricalAttempt(_award.Evidence, _now.AddDays(-1)));
    }

    [Fact]
    public void Contradictory_dispute_timestamps_and_untrusted_links_do_not_select_an_attempt()
    {
        for (var i = 0; i < 2; i++)
        {
            _award.ConfirmPaid(_actor, _now, [Payment($"payment-{i}")]);
            _award.ReportNotReceived(_now, [PrizeEvidence.Upload(_award, _award.RunnerUserId,
                PrizeEvidence.Dispute, "image/jpeg", $"dispute-{i}", _now)]);
        }
        Assert.Equal(0, PrizeDisputeLink.HistoricalAttempt(_award.Evidence, _now));
        Assert.Null(PrizeDisputeLink.Parse("[\"https://example.org/results\"]"));
        Assert.Null(PrizeDisputeLink.Parse("{}"));
    }

    private PrizeEvidence Payment(string hash = "original") =>
        PrizeEvidence.Upload(_award, _actor, PrizeEvidence.Payment, "image/png", hash, _now);

    [Fact]
    public async Task Rejects_missing_duplicate_external_unknown_and_unauthorized_references()
    {
        _store.FindByUrlsAsync(Arg.Any<string[]>(), default).Returns(new List<PrizeEvidence>());
        var link = "https://cdn.example/prize-evidence/unregistered.png";
        foreach (var purpose in new[] { PrizeEvidence.Payment, PrizeEvidence.Receipt })
        {
            foreach (var links in new string[]?[] { null, [], [""], [null!], [link, link],
                ["https://example.org/test.png"], Enumerable.Repeat(link, 6).ToArray() })
                await Assert.ThrowsAsync<DomainException>(() => _service.ResolveAsync(_award, purpose, links, default));
        }
        await Assert.ThrowsAsync<DomainException>(() => _service.ResolveAsync(_award, PrizeEvidence.Payment, [link], default));
        var other = PrizeEvidence.Upload(_award, Guid.NewGuid(), PrizeEvidence.Payment, "image/png", "other", _now);
        link = PrizeEvidenceService.Prefix + other.Id;
        other.RegisterUpload(link, "private");
        _store.FindByUrlsAsync(Arg.Any<string[]>(), default).Returns(new List<PrizeEvidence> { other });
        await Assert.ThrowsAsync<DomainException>(() => _service.ResolveAsync(_award, PrizeEvidence.Payment,
            [link], default));
        Assert.Equal(PrizeAwardStatus.Notified, _award.Status);
        Assert.Empty(_award.Evidence);
        var foreign = new PrizeEvidenceTests().Payment();
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, [foreign]));
        _award.ConfirmPaid(_actor, _now, [Payment()]);
        await Assert.ThrowsAsync<DomainException>(() => _service.ResolveAsync(_award, PrizeEvidence.Receipt, [], default));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_pre_migration_paid_awards_can_be_received_without_payment_proof(bool legacy)
    {
        typeof(EventPrizeAward).GetProperty(nameof(EventPrizeAward.Status))!.SetValue(_award, PrizeAwardStatus.Paid);
        typeof(EventPrizeAward).GetProperty(nameof(EventPrizeAward.LegacyPaid))!.SetValue(_award, legacy);
        Assert.Empty(PrizeApi.ToRunnerDto(_award).PaymentEvidenceLinks);
        var receipt = PrizeEvidence.Upload(_award, _award.RunnerUserId, PrizeEvidence.Receipt, "image/png", "receipt", _now);
        if (legacy)
        {
            _award.ConfirmReceived(_now, [receipt]);
            Assert.Equal(PrizeAwardStatus.Received, _award.Status);
        }
        else
        {
            Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, [receipt]));
            Assert.Null(receipt.AttachedAtUtc);
        }
    }

    [Fact]
    public void Retransfer_preserves_history_and_rejects_stale_receipts_and_reuploaded_bytes()
    {
        var first = Payment();
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, []));
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, [first, Payment()]));
        _award.ConfirmPaid(_actor, _now, [first]);
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, [first]));
        var runner = _award.RunnerUserId;
        var stale = PrizeEvidence.Upload(_award, runner, PrizeEvidence.Receipt, "image/png", "stale", _now);
        var dispute = PrizeEvidence.Upload(_award, runner, PrizeEvidence.Dispute, "image/png", "dispute", _now);
        Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, [dispute]));
        _award.ReportNotReceived(_now, [dispute]);
        Assert.Single(PrizeApi.ToRunnerDto(_award).DisputeEvidenceLinks);
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, [first]));
        Assert.Throws<DomainException>(() => _award.ConfirmPaid(_actor, _now, [Payment()]));
        var second = Payment("next");
        _award.ConfirmPaid(_actor, _now, [second]);
        Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, []));
        Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, [stale]));
        Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, [second]));
        var receipt = PrizeEvidence.Upload(_award, runner, PrizeEvidence.Receipt, "image/png", "receipt", _now);
        _award.ConfirmReceived(_now, [receipt]);
        Assert.Throws<DomainException>(() => _award.ConfirmReceived(_now, [receipt]));
        Assert.Equal(4, _award.Evidence.Count);
        var dto = PrizeApi.ToRunnerDto(_award);
        Assert.Equal(PrizeEvidenceService.Prefix + second.Id, Assert.Single(dto.PaymentEvidenceLinks));
        Assert.Single(dto.ReceiptEvidenceLinks);
        Assert.Empty(dto.DisputeEvidenceLinks);
    }

    [Theory]
    [InlineData("a.jpg", "image/jpeg", "/9j/4AAQSkZJRgABAQAAAQABAAD/2Q==")]
    [InlineData("a.png", "image/png", "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=")]
    [InlineData("a.webp", "image/webp", "UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA")]
    public async Task Checks_image_signatures_size_mime_and_filename(string name, string mime, string data)
    {
        var bytes = Convert.FromBase64String(data);
        Task<byte[]> Read(byte[] b, string n, string m, long? size = null) =>
            PrizeEvidenceService.ReadImageAsync(new MemoryStream(b), size ?? b.Length, n, m, default);
        Assert.Equal(bytes, await Read(bytes, name, mime));
        await Assert.ThrowsAsync<DomainException>(() => Read([], name, mime));
        await Assert.ThrowsAsync<DomainException>(() => Read("fake"u8.ToArray(), name, mime));
        await Assert.ThrowsAsync<DomainException>(() => Read(bytes, name, "text/plain"));
        await Assert.ThrowsAsync<DomainException>(() => Read(bytes, "fake.svg", mime));
        await Assert.ThrowsAsync<DomainException>(() => Read(bytes, name, mime, 5242881));
    }

    [Fact]
    public async Task Dispute_allows_no_proof_and_separates_results_pages()
    {
        _award.ConfirmPaid(_actor, _now, [Payment()]);
        Assert.Empty(await _service.ResolveAsync(_award, PrizeEvidence.Dispute, null, default));
        Assert.True(PrizeEvidenceService.IsResultsPage("https://example.org/events/1/results"));
        Assert.False(PrizeEvidenceService.IsResultsPage("https://example.org/results/photo.jpg"));
        Assert.False(PrizeEvidenceService.IsResultsPage(PrizeEvidenceService.Prefix + Guid.NewGuid()));
    }
}
