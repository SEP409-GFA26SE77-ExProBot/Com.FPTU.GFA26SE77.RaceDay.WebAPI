using Microsoft.EntityFrameworkCore;
using Npgsql;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Modules.RaceMonitoring.Infrastructure.Persistence;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Persistence;

public sealed class RfidReaderDatabaseFactAttribute : FactAttribute
{
    public const string Variable = "STAFF_JOURNAL_TEST_POSTGRES";

    public RfidReaderDatabaseFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = "Chưa có DB test. Đặt STAFF_JOURNAL_TEST_POSTGRES để xác minh UPDATE đổi mã trên PostgreSQL.";
        }
    }
}

public class RfidReaderRedeemConcurrencyTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    [RfidReaderDatabaseFact]
    public async Task Two_connections_redeem_one_code_and_only_one_row_changes()
    {
        var adminString = Environment.GetEnvironmentVariable(RfidReaderDatabaseFactAttribute.Variable)!;
        var database = "raceday_rfid_reader_" + Guid.NewGuid().ToString("N");
        await using var admin = new NpgsqlConnection(adminString);
        await admin.OpenAsync();
        await using (var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin))
        {
            await create.ExecuteNonQueryAsync();
        }

        var created = true;
        try
        {
            var testString = new NpgsqlConnectionStringBuilder(adminString)
            {
                Database = database,
                Pooling = false
            }.ConnectionString;
            var options = new DbContextOptionsBuilder<RaceMonitoringDbContext>().UseNpgsql(testString).Options;
            await using (var setup = new RaceMonitoringDbContext(options))
            {
                await setup.Database.MigrateAsync();
            }

            var code = "concurrent-" + Guid.NewGuid().ToString("N");
            var hash = RfidReaderSecrets.HashToken(code);
            Guid readerRowId;
            await using (var seed = new RaceMonitoringDbContext(options))
            {
                var pending = RfidReader.Issue(
                    RfidReaderSecrets.NewReaderId(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    hash,
                    Now,
                    Now.AddMinutes(10));
                var expired = RfidReader.Issue(
                    RfidReaderSecrets.NewReaderId(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    Guid.NewGuid(),
                    RfidReaderSecrets.HashToken("expired-" + Guid.NewGuid().ToString("N")),
                    Now.AddMinutes(-30),
                    Now.AddMinutes(-20));
                seed.RfidReaders.AddRange(pending, expired);
                await seed.SaveChangesAsync();
                readerRowId = pending.Id;

                var expiredRedeem = await new RfidReaderRepository(seed).RedeemAsync(
                    expired.PairingCodeHash!,
                    RfidReaderSecrets.HashToken("unused-key"),
                    Now);
                Assert.Null(expiredRedeem);
            }

            var leftKey = RfidReaderSecrets.HashToken("left-connection-key");
            var rightKey = RfidReaderSecrets.HashToken("right-connection-key");
            await using var leftDb = new RaceMonitoringDbContext(options);
            await using var rightDb = new RaceMonitoringDbContext(options);
            var results = await Task.WhenAll(
                new RfidReaderRepository(leftDb).RedeemAsync(hash, leftKey, Now),
                new RfidReaderRepository(rightDb).RedeemAsync(hash, rightKey, Now));

            Assert.Equal(1, results.Count(row => row is not null));
            await using var verify = new RaceMonitoringDbContext(options);
            var stored = await verify.RfidReaders.AsNoTracking().SingleAsync(row => row.Id == readerRowId);
            Assert.Equal(RfidReaderStatus.Paired, stored.Status);
            Assert.Null(stored.PairingCodeHash);
            Assert.NotNull(stored.ServiceKeyHash);
            var winnerIsLeft = stored.ServiceKeyHash.AsSpan().SequenceEqual(leftKey);
            var winnerIsRight = stored.ServiceKeyHash.AsSpan().SequenceEqual(rightKey);
            Assert.NotEqual(winnerIsLeft, winnerIsRight);
            var loser = winnerIsLeft ? rightKey : leftKey;
            Assert.False(loser.AsSpan().SequenceEqual(stored.ServiceKeyHash));

            var second = await new RfidReaderRepository(verify).RedeemAsync(hash, leftKey, Now);
            Assert.Null(second);
            var again = await verify.RfidReaders.AsNoTracking().SingleAsync(row => row.Id == readerRowId);
            Assert.True(again.ServiceKeyHash!.AsSpan().SequenceEqual(stored.ServiceKeyHash));

            var duplicate = RfidReader.Issue(
                RfidReaderSecrets.NewReaderId(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                RfidReaderSecrets.HashToken("same-hash"),
                Now.AddHours(-2),
                Now.AddHours(-1));
            verify.RfidReaders.Add(duplicate);
            await verify.SaveChangesAsync();
            verify.RfidReaders.Add(RfidReader.Issue(
                RfidReaderSecrets.NewReaderId(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                Guid.NewGuid(),
                duplicate.PairingCodeHash!,
                Now.AddHours(-2),
                Now.AddHours(-1)));
            await Assert.ThrowsAsync<DbUpdateException>(() => verify.SaveChangesAsync());
        }
        finally
        {
            if (created)
            {
                await using var drop = new NpgsqlCommand($"DROP DATABASE \"{database}\" WITH (FORCE)", admin);
                await drop.ExecuteNonQueryAsync();
            }
        }
    }
}
