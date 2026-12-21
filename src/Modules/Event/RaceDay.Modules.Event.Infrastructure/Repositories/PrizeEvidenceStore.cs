using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class PrizeEvidenceStore(EventDbContext db, IFileStorage storage,
    ILogger<PrizeEvidenceStore> logger) : IPrizeEvidenceStore
{
    public async Task<StoredFile> StoreAsync(PrizeEvidence file, byte[] bytes, string name, CancellationToken ct)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        StoredFile stored;
        try
        {
            stored = await storage.UploadAsync(stream, name, file.ContentType, "prize-evidence", ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Prize evidence upload failed for {EvidenceId}", file.Id);
            throw new DomainException("Không thể tải ảnh minh chứng.", "EVIDENCE_STORAGE_UNAVAILABLE");
        }

        file.RegisterUpload(stored.FileUrl);
        db.Add(file);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            db.Entry(file).State = EntityState.Detached;
            logger.LogError("Reconcile prize evidence {EvidenceId} with object {ObjectName}",
                file.Id, Path.GetFileName(stored.FileUrl));
            throw;
        }
        return stored;
    }

    public Task<List<PrizeEvidence>> FindByUrlsAsync(string[] urls, CancellationToken ct) =>
        db.Set<PrizeEvidence>().Where(f => f.FileUrl != null && urls.Contains(f.FileUrl)).ToListAsync(ct);

    // Only pre-R2 images are served by the authenticated ticket endpoint.
    public Task<PrizeEvidence?> FindLegacyAsync(Guid id, CancellationToken ct) =>
        db.Set<PrizeEvidence>().SingleOrDefaultAsync(f => f.FileUrl == null && f.Id == id
            && db.Set<PrizeEvidenceContent>().Any(c => c.Id == f.Id && c.Bytes.Length >= 5), ct);

    public Task<byte[]> ReadLegacyAsync(Guid id, CancellationToken ct) =>
        db.Set<PrizeEvidenceContent>().Where(c => c.Id == id).Select(c => c.Bytes).SingleAsync(ct);
}
