using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.RaceMonitoring.Application.BroomWagon;
using RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations.StaffMonitoring;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.StaffIncidents;

public sealed class StaffIncidentStore(RaceMonitoringDbContext db) : IStaffIncidentSink, IStaffIncidentQuery, IBroomArrivalRepository
{
    public const int MaxPageSize = 100;

    public async Task RecordLeftZoneAsync(
        StaffIncidentStaff staff,
        StaffIncidentPoint location,
        DateTimeOffset leftAtUtc,
        CancellationToken cancellationToken = default)
    {
        var incident = StaffIncident.LeftZone(
            Author(staff),
            new StaffIncidentLocation(location.Latitude, location.Longitude, location.AccuracyMeters),
            leftAtUtc.UtcDateTime);
        db.StaffIncidents.Add(incident);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsOpenExitConflict(ex))
        {
            // Already outside: the tracker forgot the state (no GPS for a while) and saw the exit again.
            db.Entry(incident).State = EntityState.Detached;
        }
    }

    public Task RecordReturnedAsync(
        Guid eventId,
        Guid userId,
        DateTimeOffset returnedAtUtc,
        CancellationToken cancellationToken = default)
    {
        var returnedAt = returnedAtUtc.UtcDateTime;
        return db.StaffIncidents
            .Where(x => x.EventId == eventId
                && x.UserId == userId
                && x.Kind == StaffIncidentKind.OutOfZone
                && x.ReturnedAtUtc == null
                && x.OccurredAtUtc <= returnedAt)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.ReturnedAtUtc, returnedAt), cancellationToken);
    }

    public async Task<StaffIncidentItem> RecordReportAsync(
        StaffReportInput report,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<ContingencyIncidentType>(report.IncidentType, ignoreCase: false, out var type)
            || !StaffIncidentTypes.All.Contains(report.IncidentType))
        {
            throw new DomainException("Loại sự cố không hợp lệ.");
        }

        var location = report.Location is { } point
            ? new StaffIncidentLocation(point.Latitude, point.Longitude, point.AccuracyMeters)
            : null;
        var incident = StaffIncident.Report(
            Author(report.Staff),
            type,
            report.Description,
            report.PhotoUrl,
            location,
            report.ReportedAtUtc.UtcDateTime);
        db.StaffIncidents.Add(incident);
        await db.SaveChangesAsync(cancellationToken);
        return ToItem(incident);
    }

    public async Task<StaffActivityPage> ListActivityAsync(
        StaffActivityFilter filter,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, MaxPageSize);
        var all = db.StaffIncidents.AsNoTracking().Where(x => x.EventId == filter.EventId);

        var counts = await all
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Exits = g.Count(x => x.Kind == StaffIncidentKind.OutOfZone),
                Returns = g.Count(x => x.Kind == StaffIncidentKind.OutOfZone && x.ReturnedAtUtc != null),
                Reports = g.Count(x => x.Kind == StaffIncidentKind.Report),
                Outside = g.Count(x => x.Kind == StaffIncidentKind.OutOfZone && x.ReturnedAtUtc == null),
                Brooms = g.Count(x => x.Kind == StaffIncidentKind.BroomCheckpoint)
            })
            .FirstOrDefaultAsync(cancellationToken);

        var rows = all;
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = "%" + EscapeLike(filter.Search.Trim()) + "%";
            rows = rows.Where(x =>
                EF.Functions.ILike(x.StaffName, pattern, "\\")
                || EF.Functions.ILike(x.Role, pattern, "\\")
                || x.ZoneName != null && EF.Functions.ILike(x.ZoneName, pattern, "\\")
                || x.Description != null && EF.Functions.ILike(x.Description, pattern, "\\"));
        }

        var (zone, reports, brooms) = ParseGroup(filter.Group);
        // One notification per event that happened: exit, return (if any) and report. UNION ALL in SQL.
        var exits = rows.Where(x => zone && x.Kind == StaffIncidentKind.OutOfZone)
            .Select(x => new FeedKey { IncidentId = x.Id, Type = FeedType.LeftZone, At = x.OccurredAtUtc });
        var returns = rows.Where(x => zone && x.Kind == StaffIncidentKind.OutOfZone && x.ReturnedAtUtc != null)
            .Select(x => new FeedKey { IncidentId = x.Id, Type = FeedType.ReturnedToZone, At = x.ReturnedAtUtc!.Value });
        var reported = rows.Where(x => reports && x.Kind == StaffIncidentKind.Report)
            .Select(x => new FeedKey { IncidentId = x.Id, Type = FeedType.Report, At = x.OccurredAtUtc });
        var broomed = rows.Where(x => brooms && x.Kind == StaffIncidentKind.BroomCheckpoint)
            .Select(x => new FeedKey { IncidentId = x.Id, Type = FeedType.BroomArrived, At = x.OccurredAtUtc });
        var feed = exits.Concat(returns).Concat(reported).Concat(broomed);

        var total = await feed.CountAsync(cancellationToken);
        var keys = await feed
            .OrderByDescending(x => x.At)
            .ThenByDescending(x => x.Type)
            .ThenBy(x => x.IncidentId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = keys.Select(k => k.IncidentId).Distinct().ToList();
        var incidents = await all.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        var items = keys
            .Where(k => incidents.ContainsKey(k.IncidentId))
            .Select(k => ToActivity(incidents[k.IncidentId], k.Type))
            .ToArray();

        return new StaffActivityPage(
            items,
            total,
            page,
            pageSize,
            (counts?.Exits ?? 0) + (counts?.Returns ?? 0),
            counts?.Reports ?? 0,
            counts?.Outside ?? 0,
            DateTimeOffset.UtcNow,
            counts?.Brooms ?? 0);
    }

    private static (bool Zone, bool Reports, bool Brooms) ParseGroup(string? group)
    {
        if (string.IsNullOrWhiteSpace(group)) return (true, true, true);
        var value = group.Trim();
        if (value.Equals(StaffActivityGroups.Zone, StringComparison.OrdinalIgnoreCase)) return (true, false, false);
        if (value.Equals(StaffActivityGroups.Report, StringComparison.OrdinalIgnoreCase)) return (false, true, false);
        if (value.Equals(StaffActivityGroups.Broom, StringComparison.OrdinalIgnoreCase)) return (false, false, true);
        throw new DomainException("Nhóm thông báo không hợp lệ (Zone, Report hoặc Broom).");
    }

    private static StaffActivityItem ToActivity(StaffIncident x, FeedType type)
    {
        var returned = type == FeedType.ReturnedToZone;
        var zone = type is FeedType.LeftZone or FeedType.ReturnedToZone;
        var name = type switch
        {
            FeedType.LeftZone => StaffActivityTypes.LeftZone,
            FeedType.ReturnedToZone => StaffActivityTypes.ReturnedToZone,
            FeedType.BroomArrived => StaffActivityTypes.BroomArrived,
            _ => StaffActivityTypes.Report
        };
        return new StaffActivityItem(
            $"{x.Id:N}:{name}",
            x.Id,
            name,
            x.UserId,
            x.StaffName,
            x.Role,
            x.ZoneName,
            x.IncidentType?.ToString(),
            x.Description,
            x.PhotoUrl,
            returned ? null : x.Latitude,
            returned ? null : x.Longitude,
            returned ? null : x.AccuracyMeters,
            Utc(returned ? x.ReturnedAtUtc!.Value : x.OccurredAtUtc),
            zone ? Utc(x.OccurredAtUtc) : null,
            zone && x.ReturnedAtUtc is { } back ? Utc(back) : null,
            x.DnfCount,
            x.DnfAppliedAtUtc is { } swept ? Utc(swept) : null);
    }

    /// <summary>Order inside one timestamp: broom, report, then return, then exit (higher first).</summary>
    private enum FeedType
    {
        LeftZone = 0,
        ReturnedToZone = 1,
        Report = 2,
        BroomArrived = 3
    }

    private sealed class FeedKey
    {
        public Guid IncidentId { get; init; }
        public FeedType Type { get; init; }
        public DateTime At { get; init; }
    }

    public Task<bool> ExistsAsync(Guid eventId, Guid checkpointId, CancellationToken cancellationToken = default)
        => db.StaffIncidents.AnyAsync(
            x => x.EventId == eventId && x.Kind == StaffIncidentKind.BroomCheckpoint && x.CheckpointId == checkpointId,
            cancellationToken);

    public async Task<bool> TryAddAsync(StaffIncident arrival, CancellationToken cancellationToken = default)
    {
        db.StaffIncidents.Add(arrival);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueConflict(ex, StaffIncidentConfiguration.BroomCheckpointIndex))
        {
            db.Entry(arrival).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<StaffIncident>> ListPendingDnfAsync(
        DateTime arrivedAtOrBeforeUtc, CancellationToken cancellationToken = default)
        => await db.StaffIncidents
            .Where(x => x.Kind == StaffIncidentKind.BroomCheckpoint
                        && x.DnfAppliedAtUtc == null
                        && x.OccurredAtUtc <= arrivedAtOrBeforeUtc)
            .OrderBy(x => x.OccurredAtUtc)
            .Take(200)
            .ToListAsync(cancellationToken);

    Task IBroomArrivalRepository.SaveChangesAsync(CancellationToken cancellationToken)
        => db.SaveChangesAsync(cancellationToken);

    private static StaffIncidentAuthor Author(StaffIncidentStaff staff)
        => new(staff.EventId, staff.UserId, staff.Name, staff.Role, staff.ZoneName);

    private static StaffIncidentItem ToItem(StaffIncident x)
        => new(
            x.Id,
            x.Kind.ToString(),
            x.UserId,
            x.StaffName,
            x.Role,
            x.ZoneName,
            x.IncidentType?.ToString(),
            x.Description,
            x.PhotoUrl,
            x.Latitude,
            x.Longitude,
            x.AccuracyMeters,
            Utc(x.OccurredAtUtc),
            x.ReturnedAtUtc is { } returned ? Utc(returned) : null);

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static bool IsOpenExitConflict(DbUpdateException ex) => IsUniqueConflict(ex, StaffIncidentConfiguration.OpenExitIndex);

    private static bool IsUniqueConflict(DbUpdateException ex, string index)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres
                && postgres.ConstraintName == index)
            {
                return true;
            }
        }

        return false;
    }

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
