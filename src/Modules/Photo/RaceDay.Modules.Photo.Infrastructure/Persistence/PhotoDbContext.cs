using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Photo.Domain;

namespace RaceDay.Modules.Photo.Infrastructure.Persistence;

public sealed class PhotoDbContext(DbContextOptions<PhotoDbContext> options) : DbContext(options)
{
    public DbSet<PhotoAsset> Photos => Set<PhotoAsset>();
    public DbSet<PhotoTag> PhotoTags => Set<PhotoTag>();
    public DbSet<PhotoDispute> PhotoDisputes => Set<PhotoDispute>();
    public DbSet<PhotoOcrConfig> OcrConfigs => Set<PhotoOcrConfig>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("photo");

        modelBuilder.Entity<PhotoAsset>(entity =>
        {
            entity.ToTable("photos");
            entity.HasKey(x => x.Id);
            // Client-generated Guid (Entity base) — never treat as store-generated
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Url).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.ContentSha256).HasMaxLength(64);
            entity.Property(x => x.OriginalFileName).HasMaxLength(260);
            entity.Property(x => x.ContentType).HasMaxLength(128);
            entity.Property(x => x.Zone).HasMaxLength(64);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.DiscardReason).HasMaxLength(500);
            entity.Property(x => x.OcrJobId).HasMaxLength(64);
            entity.Property(x => x.OcrStartedAtUtc);
            entity.Property(x => x.OcrCompletedAtUtc);
            entity.Property(x => x.OcrDurationMs);
            entity.Property(x => x.IsPublished).IsRequired().HasDefaultValue(false);
            entity.HasIndex(x => new { x.EventId, x.Status });
            entity.HasIndex(x => new { x.EventId, x.IsPublished, x.Status });
            entity.HasIndex(x => new { x.EventId, x.ContentSha256 });
            entity.HasMany(x => x.Tags)
                .WithOne()
                .HasForeignKey(x => x.PhotoId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(x => x.Tags)
                .HasField("_tags")
                .UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.Ignore(x => x.DomainEvents);
            entity.Ignore(x => x.IsSearchable);
            entity.Ignore(x => x.CanPublish);
        });

        modelBuilder.Entity<PhotoTag>(entity =>
        {
            entity.ToTable("photo_tags");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.BibNormalized).HasMaxLength(30).IsRequired();
            entity.Property(x => x.BboxJson).HasMaxLength(128);
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.HasIndex(x => new { x.BibNormalized, x.PhotoId });
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<PhotoDispute>(entity =>
        {
            entity.ToTable("photo_disputes");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.ReviewNote).HasMaxLength(1000);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(16).IsRequired();
            entity.Property(x => x.Kind).HasConversion<string>().HasMaxLength(16)
                .HasDefaultValue(PhotoDisputeKind.WrongTag).HasSentinel(PhotoDisputeKind.WrongTag);
            entity.HasIndex(x => new { x.EventId, x.Status });
            entity.HasIndex(x => x.ReporterUserId);
            entity.Ignore(x => x.DomainEvents);
        });

        modelBuilder.Entity<PhotoOcrConfig>(entity =>
        {
            entity.ToTable("ocr_configs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).ValueGeneratedNever();
            entity.Property(x => x.ThresholdAuto).IsRequired();
            entity.Property(x => x.ThresholdReviewMin).IsRequired();
            entity.Property(x => x.WeightModel).IsRequired();
            entity.Property(x => x.WeightMatch).IsRequired();
            entity.Property(x => x.MatchAutoMin).IsRequired();
            entity.Property(x => x.MatchReviewMin).IsRequired();
            entity.Property(x => x.MatchBoostMax).IsRequired();
            entity.Property(x => x.AmbiguousPenalty).IsRequired();
            entity.Property(x => x.AmbiguousDelta).IsRequired();
            entity.Property(x => x.ReportSoftCap).IsRequired();
            entity.Property(x => x.WorkerMaxParallel).IsRequired();
            entity.Property(x => x.UpdatedAtUtc).IsRequired();
            entity.Property(x => x.UpdatedByUserId);
            entity.Ignore(x => x.DomainEvents);
        });
    }
}
