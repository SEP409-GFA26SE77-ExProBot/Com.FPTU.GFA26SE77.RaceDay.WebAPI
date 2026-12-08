using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineOperatorPinTests
{
    private const string Url = "https://tunnel-a.example";
    private const string OtherUrl = "https://tunnel-b.example";
    private const string ReaderId = "rd-aabbccddeeff00112233445566778899";
    private const string Epc = "E20000112233445566778899";
    private const string Pin = "2468";
    private const string NextPin = "1357";
    private static readonly DateTime When = new(2026, 12, 8, 2, 0, 0, DateTimeKind.Utc);
    private static readonly Guid OrganizerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OrganizerB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid EventA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid EventB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid RunnerId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid StartId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Fact]
    public void Reopen_stays_locked_until_the_right_pin_then_exports_only_that_organizer()
    {
        using var dir = new TempRoot();
        var first = new OfflineOperatorLock(dir.Path);
        Assert.True(first.SetPin(Url, OrganizerA, Pin, Pin).Succeeded);
        var lap = SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        SeedLap(dir.Path, OrganizerB, EventB, "Giải của B");
        var text = File.ReadAllText(LockFile(dir.Path, OrganizerA));
        Assert.DoesNotContain(Pin, text, StringComparison.Ordinal);
        Assert.DoesNotContain("ServiceKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("eyJ", text, StringComparison.Ordinal);

        var reopened = new OfflineOperatorLock(dir.Path);
        var before = Export(dir.Path, new OfflineExportAuthority(Guid.Empty), OrganizerA, EventA);
        Assert.False(before.Succeeded);
        Assert.Null(before.FilePath);
        Assert.Empty(OfflineTimingExport.Choices(Url, new OfflineExportAuthority(Guid.Empty), Bibs(dir.Path), Timing(dir.Path)));
        Assert.False(reopened.TryUnlock(Url, "0000", out _, out var wrong));
        Assert.Equal(OfflineOperatorLock.WrongPinMessage, wrong);
        Assert.DoesNotContain("Giải", wrong, StringComparison.Ordinal);

        Assert.True(reopened.TryUnlock(Url, Pin, out var unlocked, out _));
        Assert.Equal(OrganizerA, unlocked);
        var choices = OfflineTimingExport.Choices(Url, new OfflineExportAuthority(unlocked), Bibs(dir.Path), Timing(dir.Path));
        Assert.Equal(EventA, Assert.Single(choices).EventId);
        Assert.DoesNotContain(choices, item => item.EventId == EventB);
        var exported = Export(dir.Path, new OfflineExportAuthority(unlocked), OrganizerA, EventA);
        Assert.True(exported.Succeeded);
        Assert.Contains(lap.ReadId.ToString("D"), File.ReadAllText(exported.FilePath!));
        Assert.DoesNotContain(EventB.ToString("D"), File.ReadAllText(exported.FilePath!));
    }

    [Fact]
    public void Logout_revokes_restore_and_keeps_the_timing_file()
    {
        using var dir = new TempRoot();
        var gate = new OfflineOperatorLock(dir.Path);
        Assert.True(gate.SetPin(Url, OrganizerA, Pin, Pin).Succeeded);
        var lap = SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        var timingPath = TimingFile(dir.Path, OrganizerA, EventA, lap.ReadId);
        var before = File.ReadAllText(timingPath);

        var revoked = gate.Revoke(Url);
        Assert.True(revoked.Succeeded);
        var restarted = new OfflineOperatorLock(dir.Path);
        Assert.False(restarted.TryUnlock(Url, Pin, out _, out var message));
        Assert.Contains("đăng nhập online", message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(OfflineOperatorGate.NeedsOnlineSetup, restarted.Inspect(Url).Gate);
        Assert.Equal(before, File.ReadAllText(timingPath));
        Assert.Null(Export(dir.Path, new OfflineExportAuthority(Guid.Empty), OrganizerA, EventA).FilePath);
    }

    [Fact]
    public void Switching_to_b_hides_a_and_rejects_a_stale_export_even_without_b_pin()
    {
        using var dir = new TempRoot();
        var gate = new OfflineOperatorLock(dir.Path);
        Assert.True(gate.SetPin(Url, OrganizerA, Pin, Pin).Succeeded);
        SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        SeedLap(dir.Path, OrganizerB, EventB, "Giải của B");
        Assert.True(gate.TryPreparedOrganizer(Url, out var prepared));
        Assert.Equal(OrganizerA, prepared);
        Assert.True(gate.Revoke(Url).Succeeded);

        var online = new OfflineExportAuthority(OrganizerB);
        var visible = OfflineTimingExport.Choices(Url, online, Bibs(dir.Path), Timing(dir.Path));
        Assert.Equal(EventB, Assert.Single(visible).EventId);
        var csvBefore = CountCsv(dir.Path);
        var stale = Export(dir.Path, online, OrganizerA, EventA);
        Assert.False(stale.Succeeded);
        Assert.Equal(OfflineTimingExport.OutsideSessionMessage, stale.Message);
        Assert.Null(stale.FilePath);
        Assert.Equal(csvBefore, CountCsv(dir.Path));

        var restarted = new OfflineOperatorLock(dir.Path);
        Assert.Equal(OfflineOperatorGate.NeedsOnlineSetup, restarted.Inspect(Url).Gate);
        Assert.False(restarted.TryUnlock(Url, Pin, out _, out _));
        Assert.Empty(OfflineTimingExport.Choices(Url, new OfflineExportAuthority(Guid.Empty), Bibs(dir.Path), Timing(dir.Path)));
    }

    [Fact]
    public void Missing_corrupt_other_environment_and_legacy_data_do_not_list_organizers()
    {
        using var dir = new TempRoot();
        SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        SeedLap(dir.Path, OrganizerB, EventB, "Giải của B");
        var gate = new OfflineOperatorLock(dir.Path);
        Assert.Equal(OfflineOperatorGate.NeedsOnlineSetup, gate.Inspect(Url).Gate);
        Assert.Empty(OfflineTimingExport.Choices(Url, new OfflineExportAuthority(Guid.Empty), Bibs(dir.Path), Timing(dir.Path)));
        Assert.Null(Export(dir.Path, new OfflineExportAuthority(Guid.Empty), OrganizerA, EventA).FilePath);

        Assert.True(gate.SetPin(Url, OrganizerA, Pin, Pin).Succeeded);
        File.WriteAllText(LockFile(dir.Path, OrganizerA), "{ \"version\": 1, \"hash\": \"???\"");
        Assert.Equal(OfflineOperatorGate.NeedsOnlineSetup, gate.Inspect(Url).Gate);
        Assert.False(gate.TryUnlock(Url, Pin, out _, out _));

        var elsewhere = new OfflineOperatorLock(dir.Path);
        Assert.True(elsewhere.SetPin(OtherUrl, OrganizerA, Pin, Pin).Succeeded);
        Assert.Equal(OfflineOperatorGate.NeedsOnlineSetup, new OfflineOperatorLock(dir.Path).Inspect(Url).Gate);
        Assert.DoesNotContain("Giải của A", gate.Inspect(Url).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reset_pin_replaces_the_old_one_and_keeps_the_original_scan()
    {
        using var dir = new TempRoot();
        var gate = new OfflineOperatorLock(dir.Path);
        Assert.True(gate.SetPin(Url, OrganizerA, Pin, Pin).Succeeded);
        var lap = SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        var observed = lap.ObservedAtUtc;
        Assert.True(gate.SetPin(Url, OrganizerA, NextPin, NextPin).Succeeded);

        var restarted = new OfflineOperatorLock(dir.Path);
        Assert.False(restarted.TryUnlock(Url, Pin, out _, out _));
        Assert.True(restarted.TryUnlock(Url, NextPin, out var unlocked, out _));
        var stored = Timing(dir.Path).List(Url, OrganizerA, EventA).Single();
        Assert.Equal(lap.ReadId, stored.ReadId);
        Assert.Equal(observed, stored.ObservedAtUtc);
        Assert.True(Export(dir.Path, new OfflineExportAuthority(unlocked), OrganizerA, EventA).Succeeded);
    }

    [Fact]
    public void A_signed_in_organizer_can_export_without_a_pin()
    {
        using var dir = new TempRoot();
        SeedLap(dir.Path, OrganizerA, EventA, "Giải của A");
        SeedLap(dir.Path, OrganizerB, EventB, "Giải của B");
        Assert.False(File.Exists(LockFile(dir.Path, OrganizerA)));
        var choices = OfflineTimingExport.Choices(Url, new OfflineExportAuthority(OrganizerA), Bibs(dir.Path), Timing(dir.Path));
        Assert.Equal(EventA, Assert.Single(choices).EventId);
        var exported = Export(dir.Path, new OfflineExportAuthority(OrganizerA), OrganizerA, EventA);
        Assert.True(exported.Succeeded);
        Assert.Contains(EventA.ToString("D"), File.ReadAllText(exported.FilePath!));
    }

    private static OfflineTimingLap SeedLap(string root, Guid organizerId, Guid eventId, string name)
    {
        var bibs = new OfflineBibStore(root);
        bibs.Commit(
            new OfflineDownloadScope(Url, organizerId, eventId, name, null, DistanceId, "5K"),
            [new RegistrationItem { Id = RunnerId, EventId = eventId, DistanceId = DistanceId, Status = "confirmed", BibNumber = "0021", FullName = name }],
            When);
        var recorded = new OfflineTimingStore(root).Record(
            new OfflineTimingScope(Url, organizerId, eventId, DistanceId, StartId, ReaderId),
            Epc,
            When,
            TimestampSources.GatewayClock);
        return recorded.Lap!;
    }

    private static OfflineTimingCsvExport Export(string root, OfflineExportAuthority authority, Guid requested, Guid eventId) =>
        OfflineTimingExport.Write(
            Timing(root),
            Bibs(root),
            new OfflineAssignmentStore(root),
            Url,
            authority,
            requested,
            eventId,
            "Giải",
            When);

    private static OfflineTimingStore Timing(string root) => new(root);

    private static OfflineBibStore Bibs(string root) => new(root);

    private static int CountCsv(string root) =>
        Directory.Exists(root) ? Directory.GetFiles(root, "*.csv", SearchOption.AllDirectories).Length : 0;

    private static string LockFile(string root, Guid organizerId)
    {
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var key));
        return Path.Combine(root, key, organizerId.ToString("D"), "operator-lock.json");
    }

    private static string TimingFile(string root, Guid organizerId, Guid eventId, Guid readId)
    {
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var key));
        return Path.Combine(root, key, organizerId.ToString("D"), eventId.ToString("D"), "timing", readId.ToString("D") + ".json");
    }

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-pin-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
