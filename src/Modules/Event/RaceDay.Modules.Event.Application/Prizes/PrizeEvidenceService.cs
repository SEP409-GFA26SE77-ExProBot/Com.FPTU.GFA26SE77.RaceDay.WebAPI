using System.Security.Cryptography;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

public interface IPrizeEvidenceLinks
{
    string[] PaymentEvidenceLinks { get; }
    string[] ReceiptEvidenceLinks { get; }
    string[] DisputeEvidenceLinks { get; }
}

public interface IPrizeEvidenceStore
{
    Task<StoredFile> StoreAsync(PrizeEvidence file, byte[] bytes, string name, CancellationToken ct);
    Task<List<PrizeEvidence>> FindByUrlsAsync(string[] urls, CancellationToken ct);
    Task<string?> DigestAsync(string key, CancellationToken ct);
    string SignGet(string key);
    Task<PrizeEvidence?> FindLegacyAsync(Guid id, CancellationToken ct);
    Task<byte[]> ReadLegacyAsync(Guid id, CancellationToken ct);
}

public sealed record ConfirmPrizeEvidenceRequest(
    [property: System.ComponentModel.DataAnnotations.MinLength(1), System.ComponentModel.DataAnnotations.MaxLength(5)]
    IReadOnlyList<string> EvidenceLinks);

public sealed class PrizeEvidenceService(
    IPrizeEvidenceStore store, IEventPrizeAwardRepository awards, IEventRegistrationRepository registrations,
    IRaceEventRepository events, ICurrentUserAccessor user, TimeProvider clock)
{
    public const string Prefix = "/api/v1/event/prize-evidence/";
    private static DomainException Invalid() => new("Minh chứng không hợp lệ.", "INVALID_EVIDENCE");
    private static DomainException Denied() => new("Không có quyền sử dụng ảnh.", "EVIDENCE_ACCESS_DENIED");
    public static DomainException Missing() => new("Không tìm thấy giải thưởng.", "PRIZE_AWARD_NOT_FOUND");

    public static string[] Links(EventPrizeAward award, string purpose) =>
        award.Evidence.Where(f => f.Purpose == purpose && f.Attempt == award.CurrentAttempt && f.AttachedAtUtc != null)
            .OrderBy(f => f.UploadedAtUtc).Select(f => f.FileUrl ?? Prefix + f.Id).ToArray();

    public async Task<StoredFile> UploadAsync(Guid? target, string purpose, Stream stream, long length,
        string name, string mime, CancellationToken ct)
    {
        if (target is null || target == Guid.Empty) throw Invalid();
        EventPrizeAward award;
        if (purpose == PrizeEvidence.Payment)
        {
            award = await awards.GetByIdAsync(target.Value, ct) ?? throw Missing();
            await OrganizerPrizeAccess.LoadEventAsync(award.EventId, events, user, ct);
        }
        else
        {
            (_, award) = await RunnerPrizeAccess.LoadAsync(target.Value, registrations, awards, user, ct);
        }

        var bytes = await ReadImageAsync(stream, length, name, mime, ct);
        var file = PrizeEvidence.Upload(award, user.UserId!.Value, purpose, mime,
            Convert.ToHexString(SHA256.HashData(bytes)), clock.GetUtcNow().UtcDateTime);
        return await store.StoreAsync(file, bytes, Path.GetFileName(name), ct);
    }

    public static async Task<byte[]> ReadImageAsync(Stream stream, long length, string name, string mime, CancellationToken ct)
    {
        if (length > 5 * 1024 * 1024)
            throw new DomainException("Ảnh vượt quá 5 MB.", "FILE_SIZE_EXCEEDED");
        var bytes = new byte[Math.Max(0, length)];
        await stream.ReadExactlyAsync(bytes, ct);
        var valid = (Path.GetExtension(name).ToLowerInvariant(), mime) switch
        {
            (".jpg" or ".jpeg", "image/jpeg") => bytes is [255, 216, 255, .., 255, 217],
            (".png", "image/png") => bytes is [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82, ..,
                73, 69, 78, 68, 174, 66, 96, 130],
            (".webp", "image/webp") => bytes.Length >= 20 && bytes.AsSpan(0, 4).SequenceEqual("RIFF"u8)
                && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) == length - 8
                && bytes.AsSpan(8, 7).SequenceEqual("WEBPVP8"u8) && bytes[15] is 32 or 76 or 88,
            _ => false
        };
        if (!valid) throw new DomainException("Ảnh không đúng định dạng.", "INVALID_FILE_FORMAT");
        return bytes;
    }

    public async Task<List<PrizeEvidence>> ResolveAsync(EventPrizeAward award, string purpose,
        IReadOnlyList<string>? links, CancellationToken ct)
    {
        if (purpose == PrizeEvidence.Payment
            ? award.Status is not (PrizeAwardStatus.Notified or PrizeAwardStatus.NotReceived)
            : award.Status != PrizeAwardStatus.Paid)
            throw new DomainException("Trạng thái trao thưởng không phù hợp.", "INVALID_PRIZE_STATUS");

        if (links is not { Count: > 0 })
        {
            if (purpose == PrizeEvidence.Dispute) return [];
            throw new DomainException("Vui lòng đính kèm ảnh minh chứng.",
                purpose == PrizeEvidence.Payment ? "PAYMENT_EVIDENCE_REQUIRED" : "RECEIPT_EVIDENCE_REQUIRED");
        }
        if (links.Count > 5) throw new DomainException("Tối đa 5 ảnh.", "EVIDENCE_LIMIT_EXCEEDED");
        var urls = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in links)
        {
            if (link == null || !link.StartsWith(Prefix, StringComparison.Ordinal)
                || !Guid.TryParseExact(link.AsSpan(Prefix.Length), "D", out var id)
                || link != Prefix + id || !urls.Add(link))
                throw Invalid();
        }

        var files = await store.FindByUrlsAsync(urls.ToArray(), ct);
        if (files.Count != urls.Count || !urls.SetEquals(files.Select(f => f.FileUrl ?? throw Invalid())))
            throw Invalid();
        if (files.Any(f => f.UploaderId != user.UserId || f.AwardId != award.Id)) throw Denied();
        if (files.Any(f => f.Purpose != purpose || f.AttachedAtUtc != null)) throw Invalid();
        if (files.Any(f => f.Attempt != award.NotReceivedCount + 1))
            throw new DomainException("Lần chuyển thưởng đã thay đổi.", "CONCURRENT_PRIZE_UPDATE");
        foreach (var file in files)
        {
            if (file.ObjectKey == null || file.FileUrl != Prefix + file.Id
                || await store.DigestAsync(file.ObjectKey, ct) != file.Digest)
                throw Invalid();
        }
        return files;
    }

    public static bool IsResultsPage(string? link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http"
        && uri.AbsolutePath.Split('/').Any(part => part is "results" or "result" or "leaderboard" or "ket-qua")
        && !Path.HasExtension(uri.AbsolutePath);

    public async Task<(byte[] Bytes, string Mime)> ReadAsync(Guid id, CancellationToken ct)
    {
        var file = await store.FindLegacyAsync(id, ct) ?? throw Missing();
        var award = await awards.GetByIdAsync(file.AwardId, ct) ?? throw Missing();
        if (file.AttachedAtUtc == null && file.UploaderId != user.UserId) throw Denied();
        if (user.UserId == award.RunnerUserId && (file.AttachedAtUtc != null || file.Purpose != PrizeEvidence.Payment))
            await RunnerPrizeAccess.LoadAsync(award.RegistrationId, registrations, awards, user, ct);
        else
            await OrganizerPrizeAccess.LoadEventAsync(award.EventId, events, user, ct);
        return (await store.ReadLegacyAsync(id, ct), file.ContentType);
    }
}
