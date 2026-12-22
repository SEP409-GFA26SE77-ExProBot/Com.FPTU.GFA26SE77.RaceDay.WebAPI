using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Prizes;

public sealed class PrizeEvidence
{
    public const string Payment = "prize-payment";
    public const string Receipt = "prize-receipt";
    public const string Dispute = "prize-dispute";

    private PrizeEvidence() { }
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid AwardId { get; private set; }
    public Guid UploaderId { get; private set; }
    public int Attempt { get; private set; }
    public string Purpose { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public string? ObjectKey { get; private set; }
    public string? FileUrl { get; private set; }
    public string Digest { get; private set; } = null!;
    public DateTime UploadedAtUtc { get; private set; }
    public DateTime? AttachedAtUtc { get; private set; }

    public static PrizeEvidence Upload(EventPrizeAward award, Guid actor, string purpose,
        string contentType, string digest, DateTime now)
    {
        if (!award.HasMoney || !(purpose switch
        {
            Payment => award.Status is PrizeAwardStatus.Notified or PrizeAwardStatus.NotReceived,
            Receipt or Dispute => actor == award.RunnerUserId && award.Status == PrizeAwardStatus.Paid,
            _ => false
        }))
            throw InvalidStatus();

        return new PrizeEvidence
        {
            AwardId = award.Id, UploaderId = actor, Attempt = award.NotReceivedCount + 1,
            Purpose = purpose, ContentType = contentType, Digest = digest, UploadedAtUtc = now
        };
    }

    public void RegisterUpload(string url, string key)
    {
        if (FileUrl != null || AttachedAtUtc != null || string.IsNullOrWhiteSpace(url))
            throw new DomainException("Minh chứng không hợp lệ.", "INVALID_EVIDENCE");
        ObjectKey = key;
        FileUrl = url;
    }

    internal static DomainException InvalidStatus() =>
        new("Trạng thái trao thưởng không phù hợp.", "INVALID_PRIZE_STATUS");

    internal void Attach(DateTime now) => AttachedAtUtc = now;
}
