using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations.StaffMonitoring;

public sealed class OpsNotificationConfiguration : IEntityTypeConfiguration<OpsNotification>
{
    public void Configure(EntityTypeBuilder<OpsNotification> builder)
    {
        builder.AsMonitoringRecord("ops_notifications");
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.EventName).HasMaxLength(OpsNotification.NameMaxLength).IsRequired();
        builder.Property(x => x.Type).HasMaxLength(40).IsRequired();
        builder.Property(x => x.BibNumber).HasMaxLength(30);
        builder.Property(x => x.RunnerName).HasMaxLength(OpsNotification.NameMaxLength);
        builder.Property(x => x.DistanceName).HasMaxLength(OpsNotification.NameMaxLength);
        builder.Property(x => x.Detail).HasMaxLength(OpsNotification.DetailMaxLength);
        builder.HasIndex(x => new { x.EventId, x.OccurredAtUtc }).IsDescending(false, true);
    }
}
