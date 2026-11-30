using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Reports;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class EventReportRepository(EventDbContext db) : IEventReportRepository
{
    public Task<EventReport?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Reports.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(EventReport report, CancellationToken cancellationToken = default)
        => await db.Reports.AddAsync(report, cancellationToken);

    public Task<int> CountOpenAsync(Guid eventId, Guid reporterUserId, CancellationToken cancellationToken = default)
        => db.Reports.CountAsync(
            x => x.EventId == eventId && x.ReporterUserId == reporterUserId && x.Status == EventReportStatus.Open,
            cancellationToken);

    public async Task<IReadOnlyList<EventReport>> ListMineAsync(Guid reporterUserId, Guid? eventId, CancellationToken cancellationToken = default)
        => await db.Reports.AsNoTracking()
            .Where(x => x.ReporterUserId == reporterUserId && (eventId == null || x.EventId == eventId))
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<EventReport> Items, int Total, int OpenCount)> SearchAsync(
        EventReportStatus? status, Guid? eventId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = db.Reports.AsNoTracking().AsQueryable();
        if (eventId.HasValue) query = query.Where(x => x.EventId == eventId.Value);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(x => EF.Functions.ILike(x.Title, pattern, "\\")
                                     || EF.Functions.ILike(x.Content, pattern, "\\")
                                     || EF.Functions.ILike(x.ReporterName, pattern, "\\")
                                     || EF.Functions.ILike(x.ReporterEmail, pattern, "\\"));
        }

        var openCount = await query.CountAsync(x => x.Status == EventReportStatus.Open, cancellationToken);
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAtUtc)
            .ThenBy(x => x.Id)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total, openCount);
    }
}
