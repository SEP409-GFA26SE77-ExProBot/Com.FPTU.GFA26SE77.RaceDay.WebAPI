using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Packages;

/// <summary>
/// Hết TTL giữ chỗ PendingPayment → nhả RegisteredCount + Cancelled.
/// </summary>
public sealed class RegistrationSlotHoldExpiryHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<RegistrationSlotHoldExpiryHostedService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Registration slot-hold expiry sweep failed.");
            }

            try
            {
                await Task.Delay(Interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task SweepAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
        var now = DateTime.UtcNow;

        var expired = await db.Registrations
            .Where(r => r.Status == RegistrationStatus.PendingPayment
                        && r.SlotHeldUntilUtc != null
                        && r.SlotHeldUntilUtc <= now)
            .OrderBy(r => r.SlotHeldUntilUtc)
            .Take(100)
            .ToListAsync(ct);

        if (expired.Count == 0)
        {
            return;
        }

        // Nhóm: hết hạn 1 người = hết hạn cả nhóm (cùng hạn giữ chỗ). Gom đủ thành viên còn chờ TT
        // (kể cả khi lô 100 dòng cắt ngang nhóm) và chuyển nhóm sang Cancelled.
        var groupIds = expired.Where(r => r.GroupId != null).Select(r => r.GroupId!.Value).Distinct().ToList();
        if (groupIds.Count > 0)
        {
            var known = expired.Select(r => r.Id).ToHashSet();
            var groupMates = await db.Registrations
                .Where(r => r.GroupId != null && groupIds.Contains(r.GroupId.Value)
                            && r.Status == RegistrationStatus.PendingPayment)
                .ToListAsync(ct);
            expired.AddRange(groupMates.Where(r => !known.Contains(r.Id)));
        }

        var released = 0;
        foreach (var reg in expired)
        {
            // Nhả slot nguyên tử (UPDATE có điều kiện + trừ RegisteredCount bằng SQL): không trừ hai lần khi
            // chủ nhóm hủy nhóm cùng lúc, và không ghi đè RegisteredCount bằng giá trị cũ trong bộ nhớ.
            var claimed = await db.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE event.event_registrations
                SET "SlotHeldUntilUtc" = NULL
                WHERE "Id" = {reg.Id} AND "Status" = 'PendingPayment' AND "SlotHeldUntilUtc" IS NOT NULL
                """,
                ct);
            if (claimed > 0)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE event.event_distances
                    SET "RegisteredCount" = GREATEST("RegisteredCount" - 1, 0)
                    WHERE "Id" = {reg.DistanceId}
                    """,
                    ct);
            }
            else
            {
                // Không giành được: đơn đã được thanh toán / hủy ở luồng khác → không ghi đè trạng thái.
                var current = await db.Registrations.AsNoTracking()
                    .Where(r => r.Id == reg.Id)
                    .Select(r => r.Status)
                    .FirstOrDefaultAsync(ct);
                if (current != RegistrationStatus.PendingPayment)
                {
                    db.Entry(reg).State = EntityState.Detached;
                    continue;
                }
            }

            reg.CancelUnpaid();
            released++;
        }

        if (groupIds.Count > 0)
        {
            var groups = await db.RegistrationGroups
                .Where(g => groupIds.Contains(g.Id) && g.Status == RegistrationGroupStatus.PendingPayment)
                .ToListAsync(ct);
            foreach (var group in groups)
            {
                group.Cancel();
            }
        }

        await db.SaveChangesAsync(ct);
        logger.LogInformation("Registration slot-hold expiry: released {Count} holds.", released);
    }
}
