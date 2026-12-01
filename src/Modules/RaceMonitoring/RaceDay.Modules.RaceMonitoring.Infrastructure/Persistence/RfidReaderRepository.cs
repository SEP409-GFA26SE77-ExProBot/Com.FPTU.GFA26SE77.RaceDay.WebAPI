using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;

public sealed class RfidReaderRepository(RaceMonitoringDbContext db) : IRfidReaderRepository
{
    public const string RedeemSql =
        """
        UPDATE race_monitoring.rfid_readers
        SET "Status" = 'Paired',
            "ServiceKeyHash" = @key,
            "PairingCodeHash" = NULL,
            "PairedAtUtc" = @now
        WHERE "PairingCodeHash" = @code
          AND "Status" = 'Pending'
          AND "ExpiresAtUtc" > @now
        RETURNING "Id", "ReaderId", "EventId", "DistanceId", "CheckpointId"
        """;

    public Task<RfidReader?> FindByReaderIdAsync(string readerId, CancellationToken cancellationToken = default)
    {
        var key = readerId.Trim();
        return db.RfidReaders.FirstOrDefaultAsync(row => row.ReaderId == key, cancellationToken);
    }

    public async Task<IReadOnlyList<RfidReader>> ListByEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
        => await db.RfidReaders.AsNoTracking()
            .Where(row => row.EventId == eventId)
            .OrderBy(row => row.ReaderId)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListReaderIdsAsync(CancellationToken cancellationToken = default)
        => await db.RfidReaders.AsNoTracking().Select(row => row.ReaderId).ToListAsync(cancellationToken);

    public void Add(RfidReader reader) => db.RfidReaders.Add(reader);

    public async Task<RfidReaderRedeemed?> RedeemAsync(
        byte[] pairingCodeHash,
        byte[] serviceKeyHash,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var now = utcNow.Kind == DateTimeKind.Utc ? utcNow : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = RedeemSql;
        if (db.Database.CurrentTransaction is { } transaction)
        {
            command.Transaction = transaction.GetDbTransaction();
        }

        AddParameter(command, "key", serviceKeyHash);
        AddParameter(command, "now", now);
        AddParameter(command, "code", pairingCodeHash);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new RfidReaderRedeemed(
            reader.GetGuid(0),
            reader.GetString(1),
            reader.GetGuid(2),
            reader.GetGuid(3),
            reader.GetGuid(4));
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
