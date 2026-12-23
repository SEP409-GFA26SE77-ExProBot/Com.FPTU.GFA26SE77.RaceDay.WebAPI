using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class PrizeEvidenceStore(EventDbContext db, ILogger<PrizeEvidenceStore> logger,
    IPrivateFileStorage? storage = null) : IPrizeEvidenceStore
{
    public async Task<StoredFile> StoreAsync(PrizeEvidence file, byte[] bytes, string name, CancellationToken ct)
    {
        var key = $"prize-evidence/{file.Id:N}";
        var reference = PrizeEvidenceService.Prefix + file.Id;
        file.RegisterUpload(reference, key);
        try
        {
            await Private.PutAsync(key, bytes, file.ContentType, ct);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            throw Unavailable();
        }

        try
        {
            db.Add(file);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            db.Entry(file).State = EntityState.Detached;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await Private.DeleteAsync(key, timeout.Token);
            }
            catch
            {
                logger.LogError("Failed to remove private evidence {EvidenceId}", file.Id);
            }
            throw;
        }
        return new StoredFile(name, reference, file.ContentType, bytes.Length);
    }

    private IPrivateFileStorage Private => storage ?? throw Unavailable();
    private static DomainException Unavailable() =>
        new("Private evidence storage unavailable.", "EVIDENCE_STORAGE_UNAVAILABLE");

    public async Task<string?> DigestAsync(string key, CancellationToken ct)
    {
        try { return await Private.DigestAsync(key, ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { throw Unavailable(); }
    }

    public string SignGet(string key)
    {
        try { return Private.SignGet(key); }
        catch (Exception) { throw Unavailable(); }
    }

    public Task<List<PrizeEvidence>> FindByUrlsAsync(string[] urls, CancellationToken ct) =>
        db.Set<PrizeEvidence>().Where(f => f.FileUrl != null && urls.Contains(f.FileUrl)).ToListAsync(ct);

    // Only pre-R2 images are served by the authenticated ticket endpoint.
    public Task<PrizeEvidence?> FindLegacyAsync(Guid id, CancellationToken ct) =>
        db.Set<PrizeEvidence>().SingleOrDefaultAsync(f => f.ObjectKey == null && f.FileUrl == null && f.Id == id
            && db.Set<PrizeEvidenceContent>().Any(c => c.Id == f.Id && c.Bytes.Length >= 5), ct);

    public Task<byte[]> ReadLegacyAsync(Guid id, CancellationToken ct) =>
        db.Set<PrizeEvidenceContent>().Where(c => c.Id == id).Select(c => c.Bytes).SingleAsync(ct);
}
