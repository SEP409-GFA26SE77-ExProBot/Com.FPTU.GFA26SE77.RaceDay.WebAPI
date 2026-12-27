using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Infrastructure.Ocr;
using RaceDay.Modules.Photo.Infrastructure.Persistence;
using RaceDay.Modules.Photo.Infrastructure.Repositories;
using RaceDay.Modules.Photo.Infrastructure.Storage;

namespace RaceDay.Modules.Photo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPhotoInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddDbContext<PhotoDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("Postgres"),
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "photo")));

        services.AddScoped<IPhotoAssetRepository, PhotoAssetRepository>();
        services.AddScoped<IPhotoDisputeRepository, PhotoDisputeRepository>();
        services.AddScoped<IPhotoOcrConfigRepository, PhotoOcrConfigRepository>();
        services.AddScoped<IPhotoUnitOfWork, PhotoUnitOfWork>();
        services.AddSingleton<PhotoOcrSettings>();
        services.AddSingleton<IPhotoOcrSettings>(sp => sp.GetRequiredService<PhotoOcrSettings>());
        services.AddSingleton<IPhotoOcrSettingsCache>(sp => sp.GetRequiredService<PhotoOcrSettings>());

        var ocrBase = configuration["Photo:Ocr:BaseUrl"];
        services.AddHttpClient<IOcrClient, OcrClient>(client =>
        {
            if (!string.IsNullOrWhiteSpace(ocrBase))
            {
                client.BaseAddress = new Uri(ocrBase.TrimEnd('/') + "/");
            }

            // PaddleOCR + YOLO có thể >30s / ảnh
            client.Timeout = TimeSpan.FromMinutes(3);
        });

        // Fetch R2/public URL server-side (trình duyệt bị CORS khi tải trực tiếp).
        services.AddHttpClient<IPhotoContentFetcher, PhotoContentFetcher>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(2);
        });

        services.AddHostedService<PhotoDataSeeder>();
        services.AddHostedService<PhotoOcrWorker>();
        return services;
    }
}

public sealed class PhotoDataSeeder(
    IServiceScopeFactory scopeFactory,
    ILogger<PhotoDataSeeder> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
            var cfgRepo = scope.ServiceProvider.GetRequiredService<IPhotoOcrConfigRepository>();
            var settings = scope.ServiceProvider.GetRequiredService<IPhotoOcrSettings>();
            var cache = scope.ServiceProvider.GetRequiredService<IPhotoOcrSettingsCache>();

            var cfg = await cfgRepo.GetSingletonAsync(cancellationToken);
            if (cfg is null)
            {
                cfg = Domain.PhotoOcrConfig.CreateDefault(
                    settings.ThresholdAuto,
                    settings.ThresholdReviewMin,
                    settings.WorkerMaxParallel);
                await cfgRepo.AddAsync(cfg, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
            }

            cache.ApplySnapshot(cfg);
            logger.LogInformation("Photo schema migrated and OCR config loaded.");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Photo database migrate failed.");
            throw;
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
