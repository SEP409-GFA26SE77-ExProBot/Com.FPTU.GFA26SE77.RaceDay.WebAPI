using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Application.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Domain.Staff;
using RaceDay.Modules.Event.Domain.Supplies;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Infrastructure.Repositories;

public sealed class RaceEventRepository(EventDbContext db) : IRaceEventRepository
{
    public Task<RaceEvent?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.RaceEvents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public Task<RaceEvent?> GetByIdWithDetailsAsync(Guid id, CancellationToken cancellationToken = default)
        => db.RaceEvents
            .Include(x => x.Distances).ThenInclude(d => d.Checkpoints)
            .Include(x => x.Documents)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RaceEvent>> ListByStatusAsync(RaceEventStatus status, CancellationToken cancellationToken = default)
        => await db.RaceEvents
            .Include(x => x.Distances).ThenInclude(d => d.Checkpoints)
            .Include(x => x.Documents)
            .Where(x => x.Status == status)
            .OrderByDescending(x => x.SubmittedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RaceEvent>> ListPublicAsync(CancellationToken cancellationToken = default)
        => await db.RaceEvents
            .Include(x => x.Distances)
            .Where(x => x.Status == RaceEventStatus.Approved
                        || x.Status == RaceEventStatus.RegistrationOpen
                        || x.Status == RaceEventStatus.Closed
                        || x.Status == RaceEventStatus.InProgress
                        || x.Status == RaceEventStatus.Completed)
            .OrderBy(x => x.EventDate)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<RaceEvent>> ListDiscoverableAsync(
        Guid? excludeOrganizerUserId,
        CancellationToken cancellationToken = default)
        => await db.RaceEvents
            .Include(x => x.Distances)
            .Where(x => x.Status == RaceEventStatus.Approved
                        || x.Status == RaceEventStatus.RegistrationOpen
                        || x.Status == RaceEventStatus.Closed
                        || x.Status == RaceEventStatus.InProgress
                        || x.Status == RaceEventStatus.Completed)
            .Where(x => excludeOrganizerUserId == null || x.OrganizerUserId != excludeOrganizerUserId)
            .OrderBy(x => x.EventDate)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<RaceEvent> Items, int Total)> ListForManagerAsync(
        RaceEventStatus? status,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.RaceEvents.AsNoTracking()
            .Where(x => status == null ? x.Status != RaceEventStatus.Draft : x.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(x => x.Name.ToLower().Contains(term)
                                     || x.Location.ToLower().Contains(term)
                                     || x.Organizer.Name.ToLower().Contains(term)
                                     || x.Organizer.Email.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.EventDate)
            .ThenBy(x => x.Name)
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyList<RaceEvent>> ListByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
        => await db.RaceEvents
            .Include(x => x.Distances)
            .Where(x => x.OrganizerUserId == organizerUserId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(RaceEvent raceEvent, CancellationToken cancellationToken = default)
        => await db.RaceEvents.AddAsync(raceEvent, cancellationToken);

    public Task<bool> NameExistsAsync(string name, Guid? excludeEventId, CancellationToken cancellationToken = default)
    {
        var normalized = RaceEventNames.Normalize(name);
        if (normalized.Length == 0)
        {
            return Task.FromResult(false);
        }

        return db.RaceEvents.AsNoTracking()
            .Where(x => excludeEventId == null || x.Id != excludeEventId)
            .AnyAsync(x => x.Name.Trim().ToLower() == normalized, cancellationToken);
    }

    /// <summary>
    /// Chỉ attach khi entity detached. Entity đã tracked (Include) thì bỏ qua —
    /// gọi <see cref="DbSet{T}.Update"/> sẽ đánh dấu children mới (có Guid sẵn) thành
    /// Modified thay vì Added → DbUpdateConcurrencyException khi ReplaceDistances.
    /// </summary>
    public void Update(RaceEvent raceEvent)
    {
        var entry = db.Entry(raceEvent);
        if (entry.State == EntityState.Detached)
        {
            db.RaceEvents.Update(raceEvent);
        }
    }


public async Task PersistDistanceReplaceAsync(
    Guid eventId,
    IReadOnlyList<EventDistance> distances,
    string? ticketPricingJson,
    CancellationToken cancellationToken = default)
{
    // Clear tracker — tránh concurrency owned Start/Finish từ Include trước đó.
    db.ChangeTracker.Clear();

    var ownsTransaction = db.Database.CurrentTransaction is null;
    await using var transaction = ownsTransaction
        ? await db.Database.BeginTransactionAsync(cancellationToken)
        : null;

    var eventExists = await db.RaceEvents
        .AnyAsync(e => e.Id == eventId, cancellationToken);

    if (!eventExists)
        throw new DomainException("Không tìm thấy giải.");

    var existing = await db.Distances
        .Where(d => d.EventId == eventId)
        .ToListAsync(cancellationToken);

    var existingById = existing.ToDictionary(d => d.Id);
    var incomingIds = distances.Select(d => d.Id).ToHashSet();

    var removeIds = existing
        .Where(d => !incomingIds.Contains(d.Id))
        .Select(d => d.Id)
        .ToList();

    if (removeIds.Count > 0)
    {
        var blocked = await db.Registrations
            .Where(r => removeIds.Contains(r.DistanceId))
            .Select(r => r.DistanceId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (blocked.Count > 0)
        {
            throw new DomainException(
                "Không thể xóa cự ly đã có vận động viên đăng ký. Hãy giữ cự ly hoặc chuyển ĐK trước.");
        }

        await db.Checkpoints
            .Where(c => removeIds.Contains(c.DistanceId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Distances
            .Where(d => removeIds.Contains(d.Id))
            .ExecuteDeleteAsync(cancellationToken);

        // Map courses + staff station gắn distanceId cũ (cùng Postgres, không FK).
        foreach (var distId in removeIds)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"""DELETE FROM map.race_courses WHERE "DistanceId" = {distId}""",
                cancellationToken);
        }

        var staffRows = await db.StaffMembers
            .Where(x => x.EventId == eventId)
            .ToListAsync(cancellationToken);

        foreach (var member in staffRows)
        {
            var changed = false;

            foreach (var distId in removeIds)
            {
                changed |= member.RemoveStationsForDistance(distId);
            }

            if (changed)
            {
                db.StaffMembers.Update(member);
            }
        }
    }

    foreach (var incoming in distances)
    {
        if (existingById.TryGetValue(incoming.Id, out var current))
        {
            current.UpdateDetails(
                incoming.Name,
                incoming.DistanceKm,
                incoming.Capacity,
                incoming.Price,
                incoming.StartAt,
                incoming.EndAt,
                incoming.StartDate,
                incoming.EndDate,
                incoming.Type,
                incoming.Color);
            current.RestoreBibConfig(incoming.BibPrefix, incoming.BibRangeStart, incoming.BibRangeEnd);
        }
        else
        {
            db.Distances.Add(incoming);
        }
    }

    // Chỉ cập nhật thông tin giá vé và UpdatedAtUtc.
    // Tuyệt đối không thay đổi RaceEvent.StartTime tại đây.
    var updated = await db.RaceEvents
        .Where(e => e.Id == eventId)
        .ExecuteUpdateAsync(
            s =>
            {
                s.SetProperty(e => e.UpdatedAtUtc, DateTime.UtcNow);

                if (ticketPricingJson is not null)
                {
                    s.SetProperty(e => e.TicketPricingJson, ticketPricingJson);
                }
            },
            cancellationToken);

    if (updated == 0)
    {
        throw new DomainException("Không tìm thấy giải.");
    }

    await db.SaveChangesAsync(cancellationToken);

    if (transaction is not null)
    {
        await transaction.CommitAsync(cancellationToken);
    }
}


    public async Task PersistDocumentsReplaceAsync(
        Guid eventId,
        IReadOnlyList<EventDocument> documents,
        CancellationToken cancellationToken = default)
    {
        db.ChangeTracker.Clear();

        await db.Documents
            .Where(d => d.EventId == eventId)
            .ExecuteDeleteAsync(cancellationToken);

        if (documents.Count > 0)
        {
            db.Documents.AddRange(documents);
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task<bool> TryReserveDistanceSlotAsync(Guid distanceId, CancellationToken cancellationToken = default)
    {
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE event.event_distances
            SET "RegisteredCount" = "RegisteredCount" + 1
            WHERE "Id" = {distanceId}
              AND ("Capacity" <= 0 OR "RegisteredCount" < "Capacity")
            """,
            cancellationToken);
        return rows > 0;
    }

    public async Task ReleaseDistanceSlotAsync(Guid distanceId, CancellationToken cancellationToken = default)
    {
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE event.event_distances
            SET "RegisteredCount" = GREATEST("RegisteredCount" - 1, 0)
            WHERE "Id" = {distanceId}
            """,
            cancellationToken);
    }

    public void AddCheckpoints(IEnumerable<EventCheckpoint> checkpoints)
        => db.Checkpoints.AddRange(checkpoints);
}

public sealed class EventRegistrationRepository(EventDbContext db) : IEventRegistrationRepository
{
    public Task<EventRegistration?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Registrations.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListByEventAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await db.Registrations
            .Where(x => x.EventId == eventId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListByUserAsync(Guid userId, CancellationToken cancellationToken = default)
        => await db.Registrations
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListByRunnerAsync(Guid userId, CancellationToken cancellationToken = default)
        => await db.Registrations.Where(x => x.RequiresTicketClaim ? x.ParticipantUserId == userId : x.UserId == userId)
            .OrderByDescending(x => x.CreatedAtUtc).ToListAsync(cancellationToken);

    public Task<EventRegistration?> GetByEventDistanceAndUserAsync(
        Guid eventId,
        Guid distanceId,
        Guid userId,
        CancellationToken cancellationToken = default)
        // Chỉ đơn chính chủ (đơn đăng ký hộ dùng chung UserId của chủ nhóm); ưu tiên đơn còn hiệu lực.
        => db.Registrations
            .Where(x => x.EventId == eventId && x.DistanceId == distanceId
                && (x.RequiresTicketClaim ? x.ParticipantUserId == userId && !x.TicketSuspended : x.UserId == userId && !x.IsProxy))
            .OrderBy(x => x.Status == RegistrationStatus.Cancelled || x.Status == RegistrationStatus.Rejected)
            .ThenByDescending(x => x.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<bool> ExistsForUserDistanceAsync(Guid eventId, Guid distanceId, Guid userId, CancellationToken cancellationToken = default)
        => db.Registrations.AnyAsync(
            x => x.EventId == eventId && x.DistanceId == distanceId && x.UserId == userId && !x.IsProxy
                 && x.Status != RegistrationStatus.Cancelled && x.Status != RegistrationStatus.Rejected,
            cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListActiveByUserEventAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => await db.Registrations
            .Where(x => x.EventId == eventId
                        && x.UserId == userId
                        && !x.IsProxy
                        && x.Status != RegistrationStatus.Cancelled
                        && x.Status != RegistrationStatus.Rejected)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListActiveByEventAndIdNumbersAsync(
        Guid eventId,
        IReadOnlyCollection<string> normalizedIdNumbers,
        CancellationToken cancellationToken = default)
    {
        if (normalizedIdNumbers.Count == 0)
        {
            return [];
        }

        var ids = normalizedIdNumbers.Distinct().ToArray();
        return await db.Registrations
            // Dòng chèn bằng SQL (seed) có thể chưa có IdNumberNormalized → chuẩn hoá IdNumber ngay trong truy vấn.
            .Where(x => x.EventId == eventId
                        && (x.IdNumberNormalized != null || x.IdNumber != null)
                        && ids.Contains(x.IdNumberNormalized
                                        ?? x.IdNumber!.Replace(" ", "").Replace(".", "").Replace("-", "").ToUpper())
                        && x.Status != RegistrationStatus.Cancelled
                        && x.Status != RegistrationStatus.Rejected)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EventRegistration>> ListActiveByEventAndEmailAsync(
        Guid eventId,
        string normalizedEmail,
        CancellationToken cancellationToken = default)
        => await db.Registrations
            .Where(x => x.EventId == eventId
                        && (x.RecipientEmailNormalized ?? x.Email) == normalizedEmail
                        && x.Status != RegistrationStatus.Cancelled
                        && x.Status != RegistrationStatus.Rejected)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventRegistration>> ListByGroupAsync(Guid groupId, CancellationToken cancellationToken = default)
        => await db.Registrations
            .Where(x => x.GroupId == groupId)
            .OrderBy(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task<string> NextBibNumberAsync(
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken = default)
    {
        var distance = await db.Distances.AsNoTracking()
            .Where(x => x.EventId == eventId && x.Id == distanceId)
            .Select(x => new { x.Name, x.BibPrefix, x.BibRangeStart, x.BibRangeEnd })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new RaceDay.Shared.Domain.Exceptions.DomainException("Không tìm thấy cự ly.");

        if (distance.BibRangeStart is not >= 1 || distance.BibRangeEnd is not >= 1
            || distance.BibRangeEnd < distance.BibRangeStart)
        {
            throw new RaceDay.Shared.Domain.Exceptions.DomainException(
                $"Cự ly «{distance.Name}» chưa cấu hình dải BIB.");
        }

        var prefix = (distance.BibPrefix ?? string.Empty).Trim();
        var rangeStart = distance.BibRangeStart.Value;
        var rangeEnd = distance.BibRangeEnd.Value;

        var bibs = await db.Registrations
            .Where(x => x.EventId == eventId && x.BibNumber != null)
            .Select(x => x.BibNumber!)
            .ToListAsync(cancellationToken);

        var used = new HashSet<int>();
        foreach (var b in bibs)
        {
            if (TryParseBibSequence(b, prefix, out var n)
                && n >= rangeStart
                && n <= rangeEnd)
            {
                used.Add(n);
            }
        }

        for (var n = rangeStart; n <= rangeEnd; n++)
        {
            if (used.Contains(n))
            {
                continue;
            }

            var candidate = EventDistance.FormatBib(prefix, n);
            if (bibs.Any(b => string.Equals(b, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            return candidate;
        }

        throw new RaceDay.Shared.Domain.Exceptions.DomainException(
            string.IsNullOrEmpty(prefix)
                ? $"Đã hết số BIB trong dải {rangeStart:D4}–{rangeEnd:D4}."
                : $"Đã hết số BIB trong dải {prefix}{rangeStart:D4}–{prefix}{rangeEnd:D4}.");
    }

    private static bool TryParseBibSequence(string bib, string prefix, out int sequence)
    {
        sequence = 0;
        var raw = (bib ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return false;
        }

        if (string.IsNullOrEmpty(prefix))
        {
            return int.TryParse(raw, out sequence);
        }

        if (!raw.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return int.TryParse(raw[prefix.Length..], out sequence);
    }

    public async Task<IReadOnlyList<RunnerEmergencyContactDto>> LookupEmergencyContactsAsync(
        Guid eventId, string bibNumber, Guid? distanceId, CancellationToken cancellationToken)
    {
        var matches = from reg in db.Registrations.AsNoTracking()
                      join distance in db.Distances on reg.DistanceId equals distance.Id
                      where reg.EventId == eventId && distance.EventId == eventId
                          && reg.BibNumber == bibNumber
                          && (distanceId == null || reg.DistanceId == distanceId)
                          && (reg.Status == RegistrationStatus.Confirmed || reg.Status == RegistrationStatus.Finished)
                      select RunnerEmergencyContactDto.FromRegistration(reg, distance.Name, distance.DistanceKm);

        // Two rows suffice to detect an ambiguous BIB.
        return await matches.Take(2).ToListAsync(cancellationToken);
    }

    public async Task<EventRegistration?> GetByEventAndBibAsync(
        Guid eventId,
        string bibNumber,
        CancellationToken cancellationToken = default)
    {
        var bib = (bibNumber ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(bib))
        {
            return null;
        }

        return await db.Registrations.FirstOrDefaultAsync(
            x => x.EventId == eventId && x.BibNumber == bib,
            cancellationToken);
    }

    public async Task<IReadOnlyList<EventRegistration>> ListByEventAndIdNumberAsync(
        Guid eventId,
        string normalizedIdNumber,
        CancellationToken cancellationToken = default)
    {
        // Một giải có ít đăng ký (vài nghìn) → lọc chính xác trong bộ nhớ sau khi lấy các dòng có IdNumber.
        var rows = await db.Registrations
            .Where(x => x.EventId == eventId && x.IdNumber != null && x.IdNumber != "")
            .ToListAsync(cancellationToken);
        return rows
            .Where(x => string.Equals(Compact(x.IdNumber!), normalizedIdNumber, StringComparison.OrdinalIgnoreCase))
            .ToList();

        static string Compact(string value)
            => new(value.Where(c => !char.IsWhiteSpace(c) && c is not ('.' or '-')).ToArray());
    }

    public async Task<EventRegistration?> GetConfirmedByEventAndUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => await db.Registrations.FirstOrDefaultAsync(
            x => x.EventId == eventId
                 && (x.RequiresTicketClaim ? x.ParticipantUserId == userId && !x.TicketSuspended : x.UserId == userId && !x.IsProxy)
                 && (x.Status == RegistrationStatus.Confirmed || x.Status == RegistrationStatus.Finished),
            cancellationToken);

    public async Task AddAsync(EventRegistration registration, CancellationToken cancellationToken = default)
        => await db.Registrations.AddAsync(registration, cancellationToken);

    public Task<EventRegistration?> GetFinishedByEventAndUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => db.Registrations.AsNoTracking()
            .Where(x => x.EventId == eventId
                && (x.RequiresTicketClaim ? x.ParticipantUserId == userId && !x.TicketSuspended : x.UserId == userId && !x.IsProxy)
                && x.Status == RegistrationStatus.Finished && x.RaceStatus == RaceStatus.Finished && x.FinishedAtUtc != null)
            .OrderByDescending(x => x.FinishedAtUtc)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<bool> TryClaimSlotHoldAsync(Guid registrationId, CancellationToken cancellationToken = default)
    {
        var rows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE event.event_registrations
            SET "SlotHeldUntilUtc" = NULL
            WHERE "Id" = {registrationId}
              AND "Status" = 'PendingPayment'
              AND "SlotHeldUntilUtc" IS NOT NULL
            """,
            cancellationToken);
        return rows > 0;
    }

    public void Update(EventRegistration registration) => db.Registrations.Update(registration);
}

public sealed class RegistrationGroupRepository(EventDbContext db) : IRegistrationGroupRepository
{
    public Task<RegistrationGroup?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.RegistrationGroups.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task AddAsync(RegistrationGroup group, CancellationToken cancellationToken = default)
        => await db.RegistrationGroups.AddAsync(group, cancellationToken);

    public void Update(RegistrationGroup group) => db.RegistrationGroups.Update(group);
}

public sealed class RegistrationCheckpointPassageRepository(EventDbContext db) : IRegistrationCheckpointPassageRepository
{
    public Task<RegistrationCheckpointPassage?> GetByRegistrationCheckpointAsync(
        Guid registrationId,
        Guid checkpointId,
        CancellationToken cancellationToken = default)
        => db.RegistrationCheckpointPassages.FirstOrDefaultAsync(
            x => x.RegistrationId == registrationId && x.CheckpointId == checkpointId,
            cancellationToken);

    public async Task AddAsync(RegistrationCheckpointPassage passage, CancellationToken cancellationToken = default)
        => await db.RegistrationCheckpointPassages.AddAsync(passage, cancellationToken);

    public async Task<IReadOnlyCollection<Guid>> ListCheckpointIdsWithPassagesAsync(
        IReadOnlyCollection<Guid> checkpointIds,
        CancellationToken cancellationToken = default)
    {
        if (checkpointIds.Count == 0)
        {
            return [];
        }

        var ids = checkpointIds.ToList();
        return await db.RegistrationCheckpointPassages.AsNoTracking()
            .Where(passage => ids.Contains(passage.CheckpointId))
            .Select(passage => passage.CheckpointId)
            .Distinct()
            .ToListAsync(cancellationToken);
    }
}

public sealed class EventStaffMemberRepository(EventDbContext db) : IEventStaffMemberRepository
{
    public Task<EventStaffMember?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.StaffMembers.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventStaffMember>> ListByEventAsync(
        Guid eventId,
        EventStaffRole? role = null,
        CancellationToken cancellationToken = default)
    {
        var q = db.StaffMembers.AsNoTracking().Where(x => x.EventId == eventId);
        if (role is not null)
        {
            q = q.Where(x => x.Role == role);
        }

        return await q.OrderByDescending(x => x.CreatedAtUtc).ToListAsync(cancellationToken);
    }

    public Task<bool> ExistsActiveStaffUserAsync(
        Guid eventId,
        Guid userId,
        CancellationToken cancellationToken = default)
        => db.StaffMembers.AnyAsync(
            x => x.EventId == eventId
                 && x.UserId == userId
                 && x.Status == EventStaffStatus.Active,
            cancellationToken);

    public Task<EventStaffMember?> GetOpenAssignmentAsync(
        Guid eventId,
        Guid organizerStaffId,
        CancellationToken cancellationToken = default)
        => db.StaffMembers.FirstOrDefaultAsync(
            x => x.EventId == eventId
                 && x.OrganizerStaffId == organizerStaffId
                 && x.Status != EventStaffStatus.Revoked,
            cancellationToken);

    public async Task<IReadOnlyList<StaffAssignmentWithEvent>> ListByProfileWithEventsAsync(
        Guid organizerStaffId,
        CancellationToken cancellationToken = default)
    {
        // Không AsNoTracking ở nguồn nào: EF áp AsNoTracking cho cả truy vấn, phân công sẽ không được theo dõi để Revoke.
        var rows = await (
                from member in db.StaffMembers
                join race in db.RaceEvents on member.EventId equals race.Id
                where member.OrganizerStaffId == organizerStaffId
                orderby race.EventDate descending, member.CreatedAtUtc descending
                select new
                {
                    member,
                    race.Name,
                    race.Status,
                    race.EventDate,
                    race.EndDate,
                    // Giờ xuất phát sớm nhất trong ngày giải của các cự ly, không có thì StartTime của giải.
                    StartTime = db.Distances
                        .Where(d => d.EventId == race.Id && (d.StartDate ?? race.EventDate) == race.EventDate)
                        .Min(d => d.StartAt) ?? race.StartTime
                })
            .ToListAsync(cancellationToken);
        return rows
            .Select(x => new StaffAssignmentWithEvent(x.member, x.Name, x.Status, x.EventDate, x.EndDate, x.StartTime))
            .ToList();
    }

    public async Task<IReadOnlyList<StaffAssignmentWithEvent>> ListOpenByProfilesWithEventsAsync(
        IReadOnlyCollection<Guid> organizerStaffIds,
        CancellationToken cancellationToken = default)
    {
        if (organizerStaffIds.Count == 0)
        {
            return [];
        }

        var ids = organizerStaffIds.Distinct().ToList();
        var rows = await (
                from member in db.StaffMembers.AsNoTracking()
                join race in db.RaceEvents.AsNoTracking() on member.EventId equals race.Id
                where ids.Contains(member.OrganizerStaffId) && member.Status != EventStaffStatus.Revoked
                select new
                {
                    member,
                    race.Name,
                    race.Status,
                    race.EventDate,
                    race.EndDate,
                    // Giờ xuất phát sớm nhất trong ngày giải của các cự ly, không có thì StartTime của giải.
                    StartTime = db.Distances
                        .Where(d => d.EventId == race.Id && (d.StartDate ?? race.EventDate) == race.EventDate)
                        .Min(d => d.StartAt) ?? race.StartTime
                })
            .ToListAsync(cancellationToken);
        return rows
            .Select(x => new StaffAssignmentWithEvent(x.member, x.Name, x.Status, x.EventDate, x.EndDate, x.StartTime))
            .ToList();
    }

    public async Task<IReadOnlyList<StaffScheduleConflict>> ListScheduleConflictsAsync(
        Guid organizerStaffId,
        Guid excludeEventId,
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken = default)
    {
        var rows = await (
                from member in db.StaffMembers.AsNoTracking()
                join race in db.RaceEvents.AsNoTracking() on member.EventId equals race.Id
                where member.OrganizerStaffId == organizerStaffId
                      && member.EventId != excludeEventId
                      && member.Status != EventStaffStatus.Revoked
                      && race.Status != RaceEventStatus.Cancelled
                      && race.EventDate <= end
                      && (race.EndDate ?? race.EventDate) >= start
                orderby race.EventDate
                select new StaffScheduleConflict(member.OrganizerStaffId, race.Id, race.Name, race.EventDate, race.EndDate))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<IReadOnlyList<(EventStaffMember Member, StaffScheduleConflict Conflict)>> ListEventScheduleConflictsAsync(
        Guid eventId,
        DateOnly start,
        DateOnly end,
        CancellationToken cancellationToken = default)
    {
        // Phân công trả về phải được theo dõi (Revoke cùng lần lưu): không AsNoTracking ở nguồn nào.
        var rows = await (
                from member in db.StaffMembers
                where member.EventId == eventId && member.Status != EventStaffStatus.Revoked
                join other in db.StaffMembers on member.OrganizerStaffId equals other.OrganizerStaffId
                join race in db.RaceEvents on other.EventId equals race.Id
                where other.EventId != eventId
                      && other.Status != EventStaffStatus.Revoked
                      && race.Status != RaceEventStatus.Cancelled
                      && race.EventDate <= end
                      && (race.EndDate ?? race.EventDate) >= start
                orderby race.EventDate
                select new
                {
                    member,
                    Conflict = new StaffScheduleConflict(member.OrganizerStaffId, race.Id, race.Name, race.EventDate, race.EndDate)
                })
            .ToListAsync(cancellationToken);

        // Một phân công trùng nhiều giải: giữ giải sớm nhất để báo.
        return rows
            .GroupBy(x => x.member.Id)
            .Select(g => (g.First().member, g.First().Conflict))
            .ToList();
    }

    public Task<string?> GetDisplayNameAsync(Guid memberId, CancellationToken cancellationToken = default)
        => (from member in db.StaffMembers.AsNoTracking()
                join profile in db.OrganizerStaffProfiles.AsNoTracking() on member.OrganizerStaffId equals profile.Id
                where member.Id == memberId
                select profile.FullName)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task AddAsync(EventStaffMember member, CancellationToken cancellationToken = default)
        => await db.StaffMembers.AddAsync(member, cancellationToken);

    public void Update(EventStaffMember member) => db.StaffMembers.Update(member);

    public async Task<IReadOnlyList<EventStaffMember>> ListInvitedByUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => await db.StaffMembers
            .Where(x => x.Status == EventStaffStatus.Invited && x.UserId == userId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EventStaffMember>> ListActiveByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => await (
                from member in db.StaffMembers.AsNoTracking()
                join profile in db.OrganizerStaffProfiles.AsNoTracking() on member.OrganizerStaffId equals profile.Id
                where member.UserId == userId
                      && member.Status == EventStaffStatus.Active
                      && profile.Status != OrganizerStaffStatus.Removed
                orderby member.UpdatedAtUtc descending
                select member)
            .ToListAsync(cancellationToken);
}

public sealed class OrganizerStaffRepository(EventDbContext db) : IOrganizerStaffRepository
{
    public Task<OrganizerStaff?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.OrganizerStaffProfiles.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<OrganizerStaff>> ListByIdsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken = default)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var list = ids.Distinct().ToList();
        return await db.OrganizerStaffProfiles.AsNoTracking()
            .Where(x => list.Contains(x.Id))
            .ToListAsync(cancellationToken);
    }

    public Task<OrganizerStaff?> GetHolderByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = OrganizerStaff.NormalizeEmail(email);
        return db.OrganizerStaffProfiles.FirstOrDefaultAsync(
            x => x.Email == normalized && x.Status != OrganizerStaffStatus.Removed,
            cancellationToken);
    }

    public Task<OrganizerStaff?> GetHolderByUserIdAsync(Guid userId, CancellationToken cancellationToken = default)
        => db.OrganizerStaffProfiles.FirstOrDefaultAsync(
            x => x.UserId == userId && x.Status != OrganizerStaffStatus.Removed,
            cancellationToken);

    public async Task<IReadOnlyList<OrganizerStaff>> ListRemovedByEmailAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalized = OrganizerStaff.NormalizeEmail(email);
        return await db.OrganizerStaffProfiles
            .Where(x => x.Email == normalized && x.Status == OrganizerStaffStatus.Removed)
            .OrderByDescending(x => x.RemovedAtUtc)
            .ThenByDescending(x => x.UpdatedAtUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<OrganizerStaff>> ListByOrganizerAsync(
        Guid organizerUserId,
        EventStaffRole? role,
        OrganizerStaffStatus? status,
        string? search,
        CancellationToken cancellationToken = default)
    {
        var q = db.OrganizerStaffProfiles.AsNoTracking().Where(x => x.OrganizerUserId == organizerUserId);
        if (role is not null)
        {
            q = q.Where(x => x.Role == role);
        }

        q = status is null
            ? q.Where(x => x.Status != OrganizerStaffStatus.Removed)
            : q.Where(x => x.Status == status);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            q = q.Where(x => EF.Functions.ILike(x.FullName, pattern, "\\")
                             || EF.Functions.ILike(x.Email, pattern, "\\"));
        }

        return await q.OrderBy(x => x.FullName).ThenBy(x => x.Email).ToListAsync(cancellationToken);
    }

    public Task<int> CountActiveByOrganizerAsync(Guid organizerUserId, CancellationToken cancellationToken = default)
        => db.OrganizerStaffProfiles.CountAsync(
            x => x.OrganizerUserId == organizerUserId && x.Status != OrganizerStaffStatus.Removed,
            cancellationToken);

    public async Task<IReadOnlyList<OrganizerStaff>> ListInvitedByUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => await db.OrganizerStaffProfiles
            .Where(x => x.UserId == userId && x.Status == OrganizerStaffStatus.Invited)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(OrganizerStaff profile, CancellationToken cancellationToken = default)
        => await db.OrganizerStaffProfiles.AddAsync(profile, cancellationToken);

    public void Update(OrganizerStaff profile) => db.OrganizerStaffProfiles.Update(profile);

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}

public sealed class EventSupplyItemRepository(EventDbContext db) : IEventSupplyItemRepository
{
    public Task<EventSupplyItem?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        => db.SupplyItems.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<EventSupplyItem>> ListByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
        => await db.SupplyItems
            .AsNoTracking()
            .Where(x => x.EventId == eventId)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(EventSupplyItem item, CancellationToken cancellationToken = default)
        => await db.SupplyItems.AddAsync(item, cancellationToken);

    public void Update(EventSupplyItem item) => db.SupplyItems.Update(item);

    public void Remove(EventSupplyItem item) => db.SupplyItems.Remove(item);

    public async Task RemoveAllForEventAsync(Guid eventId, CancellationToken cancellationToken = default)
        => await db.SupplyItems.Where(x => x.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
}
