using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Infrastructure.Registrations;

internal sealed class ExpiredKitPhotoWorker(
    IServiceScopeFactory scopes,
    IKitPhotoStorage storage,
    ILogger<ExpiredKitPhotoWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<EventDbContext>();
                var now = DateTime.UtcNow;
                var expired = await db.Registrations.AsNoTracking()
                    .Where(row => row.KitPhotoKey != null && row.KitPhotoExpiresAtUtc <= now)
                    .OrderBy(row => row.KitPhotoExpiresAtUtc)
                    .Select(row => new { row.Id, Key = row.KitPhotoKey!.Value })
                    .Take(500)
                    .ToListAsync(stoppingToken);

                foreach (var photo in expired)
                {
                    await storage.DeleteAsync(photo.Key, stoppingToken);
                    await db.Registrations.Where(row => row.Id == photo.Id && row.KitPhotoKey == photo.Key)
                        .ExecuteUpdateAsync(update => update
                            .SetProperty(row => row.KitPhotoKey, (Guid?)null)
                            .SetProperty(row => row.KitPhotoExpiresAtUtc, (DateTime?)null), stoppingToken);
                }
                var supportPhotos = await db.Registrations.AsNoTracking()
                    .Where(row => row.KitSupportPhotoKey != null && row.KitSupportPhotoExpiresAtUtc <= now)
                    .OrderBy(row => row.KitSupportPhotoExpiresAtUtc)
                    .Select(row => new { row.Id, Key = row.KitSupportPhotoKey!.Value })
                    .Take(500).ToListAsync(stoppingToken);
                foreach (var photo in supportPhotos)
                {
                    await storage.DeleteAsync(photo.Key, stoppingToken);
                    await db.Registrations.Where(row => row.Id == photo.Id && row.KitSupportPhotoKey == photo.Key)
                        .ExecuteUpdateAsync(update => update
                            .SetProperty(row => row.KitSupportPhotoKey, (Guid?)null)
                            .SetProperty(row => row.KitSupportPhotoExpiresAtUtc, (DateTime?)null), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not remove expired kit photos.");
            }
        }
    }
}
