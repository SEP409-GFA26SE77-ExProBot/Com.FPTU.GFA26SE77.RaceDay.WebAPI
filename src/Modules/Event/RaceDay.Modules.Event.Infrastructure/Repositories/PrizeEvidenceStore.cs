using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Prizes;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class PrizeEvidenceStore(EventDbContext db) : IPrizeEvidenceStore
{
    public async Task StoreAsync(PrizeEvidence file, byte[] bytes, CancellationToken ct)
    {
        db.Add(file);
        db.Add(new PrizeEvidenceContent { Id = file.Id, Bytes = bytes });
        await db.SaveChangesAsync(ct);
    }

    public Task<List<PrizeEvidence>> FindAsync(Guid[] ids, CancellationToken ct) =>
        db.Set<PrizeEvidence>().Where(f => ids.Contains(f.Id)
            && db.Set<PrizeEvidenceContent>().Any(c => c.Id == f.Id && c.Bytes.Length >= 5)).ToListAsync(ct);

    public Task<byte[]> ReadAsync(Guid id, CancellationToken ct) =>
        db.Set<PrizeEvidenceContent>().Where(c => c.Id == id).Select(c => c.Bytes).SingleAsync(ct);
}
