using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations;

public sealed class RfidReaderConfiguration : IEntityTypeConfiguration<RfidReader>
{
    public const string ReaderIdIndex = "IX_rfid_readers_ReaderId";
    public const string PairingCodeHashIndex = "IX_rfid_readers_PairingCodeHash";

    /// <summary>Chỉ cột lưu trong dòng. Hạn dùng được kiểm trong câu lệnh đổi mã, không đưa vào index.</summary>
    public const string PairingCodeHashFilter = "\"PairingCodeHash\" IS NOT NULL";

    public void Configure(EntityTypeBuilder<RfidReader> builder)
    {
        builder.AsMonitoringRecord("rfid_readers");
        builder.Property(x => x.ReaderId).HasMaxLength(64).IsRequired();
        builder.Property(x => x.EventId).IsRequired();
        builder.Property(x => x.DistanceId).IsRequired();
        builder.Property(x => x.CheckpointId).IsRequired();
        builder.Property(x => x.Status).AsStoredEnum();
        builder.Property(x => x.PairingCodeHash).HasColumnType("bytea");
        builder.Property(x => x.ServiceKeyHash).HasColumnType("bytea");
        builder.Property(x => x.ExpiresAtUtc).IsRequired();
        builder.Property(x => x.CreatedAtUtc).IsRequired();
        builder.HasIndex(x => x.ReaderId)
            .IsUnique()
            .HasDatabaseName(ReaderIdIndex);
        builder.HasIndex(x => x.PairingCodeHash)
            .IsUnique()
            .HasFilter(PairingCodeHashFilter)
            .HasDatabaseName(PairingCodeHashIndex);
        builder.HasIndex(x => x.EventId);
    }
}
