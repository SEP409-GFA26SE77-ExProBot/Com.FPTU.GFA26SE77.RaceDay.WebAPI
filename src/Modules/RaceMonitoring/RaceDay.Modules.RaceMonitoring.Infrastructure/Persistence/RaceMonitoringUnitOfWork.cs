using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Domain.EmergencyCoordination;
using RaceDay.Modules.RaceMonitoring.Domain.RunnerMonitoring;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations.RunnerMonitoring;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence.Configurations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;

public sealed class RaceMonitoringUnitOfWork(RaceMonitoringDbContext dbContext) : IRaceMonitoringUnitOfWork
{
    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicateAssignment(ex))
        {
            throw new DomainException("Nguồn lực này đã nằm trong danh sách phân công của hồ sơ.");
        }
        catch (DbUpdateException ex) when (IsDuplicateEventResourceCode(ex))
        {
            throw new DomainException("Mã nguồn lực đã tồn tại trong giải.");
        }
        catch (DbUpdateException ex) when (IsDuplicateSourceSos(ex))
        {
            DetachAddedEmergencyResponses();
            return 0;
        }
        catch (DbUpdateException ex) when (IsDuplicateCheckpointScan(ex) || IsDuplicateRaceEventLog(ex))
        {
            // Hai request cùng ScanId: không ghi thêm log và không phát SSE.
            DetachAdded<CheckpointScan>();
            DetachAdded<RaceEventLog>();
            return 0;
        }
        catch (DbUpdateException ex) when (Contains(ex, CutoffWarningConfiguration.UniqueRunnerCheckpointIndex))
        {
            // Another monitor instance raised the same warning first. Keep the rest of the batch (resolutions).
            DetachAdded<CutoffWarning>();
            return await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicateRfidAssignment(ex))
        {
            DetachAdded<RfidTagAssignment>();
            throw new RfidConflictException("EPC hoặc đăng ký đã được gán trong giải này.");
        }
        catch (DbUpdateException ex) when (IsDuplicateRfidReader(ex))
        {
            DetachAdded<RfidReader>();
            throw new DomainException("Không cấp được mã ghép. Hãy thử lại.");
        }
    }

    private void DetachAddedEmergencyResponses()
    {
        var added = dbContext.ChangeTracker.Entries<EmergencyResponse>()
            .Where(x => x.State == EntityState.Added)
            .ToList();
        foreach (var entry in added)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsDuplicateAssignment(DbUpdateException ex) =>
        Contains(ex, "IX_emergency_assignments_ResponseId_ResourceId");

    private bool IsDuplicateEventResourceCode(DbUpdateException ex)
    {
        var name = dbContext.Model
            .FindEntityType(typeof(EmergencyResource))
            ?.GetIndexes()
            .FirstOrDefault(index =>
                index.IsUnique
                && index.Properties.Count == 2
                && index.Properties[0].Name == nameof(EmergencyResource.EventId)
                && index.Properties[1].Name == nameof(EmergencyResource.ResourceCode))
            ?.GetDatabaseName();
        return name is not null && IsUniqueViolation(ex, name);
    }

    private static bool IsUniqueViolation(DbUpdateException ex, string constraintName)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres
                && postgres.SqlState == PostgresErrorCodes.UniqueViolation
                && string.Equals(postgres.ConstraintName, constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private void DetachAdded<TEntity>()
        where TEntity : class
    {
        var added = dbContext.ChangeTracker.Entries<TEntity>()
            .Where(x => x.State == EntityState.Added)
            .ToList();
        foreach (var entry in added)
        {
            entry.State = EntityState.Detached;
        }
    }

    private static bool IsDuplicateSourceSos(DbUpdateException ex) =>
        Contains(ex, "IX_emergency_responses_SourceSosAlertId");

    private static bool IsDuplicateRfidReader(DbUpdateException ex) =>
        IsUniqueViolation(ex, RfidReaderConfiguration.ReaderIdIndex)
        || IsUniqueViolation(ex, RfidReaderConfiguration.PairingCodeHashIndex)
        || Contains(ex, RfidReaderConfiguration.ReaderIdIndex)
        || Contains(ex, RfidReaderConfiguration.PairingCodeHashIndex);

    private static bool IsDuplicateRfidAssignment(DbUpdateException ex) =>
        IsUniqueViolation(ex, RfidTagAssignmentConfiguration.TagIndex)
        || IsUniqueViolation(ex, RfidTagAssignmentConfiguration.RegistrationIndex)
        || Contains(ex, RfidTagAssignmentConfiguration.TagIndex)
        || Contains(ex, RfidTagAssignmentConfiguration.RegistrationIndex);

    private static bool IsDuplicateCheckpointScan(DbUpdateException ex) =>
        Contains(ex, "PK_checkpoint_scans");

    private static bool IsDuplicateRaceEventLog(DbUpdateException ex) =>
        Contains(ex, "IX_race_event_logs_Source");

    private static bool Contains(Exception ex, string constraintName)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            if (current.Message.Contains(constraintName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
