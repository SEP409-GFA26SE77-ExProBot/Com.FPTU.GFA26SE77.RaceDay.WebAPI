using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineBibRosterTests
{
    private const string Url = "https://tunnel-a.example";
    private const string OtherUrl = "https://tunnel-b.example";
    private static readonly DateTime When = new(2026, 12, 7, 1, 15, 1, DateTimeKind.Utc);
    private static readonly Guid Organizer = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventA = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid EventB = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid DistanceA = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid DistanceB = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid RunnerA = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid RunnerB = Guid.Parse("66666666-6666-6666-6666-666666666666");

    [Fact]
    public void Selectable_bibs_match_the_online_dropdown_and_keep_leading_zeros()
    {
        var rows = new[]
        {
            Row(EventA, DistanceA, "0021", "confirmed", "An", RunnerA),
            Row(EventA, DistanceA, "2001", "Confirmed", "Binh"),
            Row(EventA, DistanceA, "2002", "finished", "Cuong"),
            Row(EventA, DistanceA, "2003", "pending_payment", "Dung"),
            Row(EventA, DistanceA, "2004", "pending_approval", "Em"),
            Row(EventA, DistanceA, "2005", "rejected", "Phong"),
            Row(EventA, DistanceA, "2006", "cancelled", "Giang"),
            Row(EventA, DistanceA, "   ", "confirmed", "Trong"),
            Row(EventA, DistanceB, "2001", "confirmed", "Khac cự ly")
        };

        var selected = BibRosterRules.Select(rows, DistanceA);
        Assert.Equal(["0021", "2001"], selected.Select(item => item.BibNumber).ToArray());
        Assert.Equal("0021", selected[0].BibNumber);
        Assert.NotEqual("21", selected[0].BibNumber);
        Assert.All(selected, item => Assert.Equal("confirmed", item.Status, ignoreCase: true));
        Assert.Contains(rows, item => BibRosterRules.IsSelectable(item, Guid.Empty) && item.DistanceId == DistanceB);
    }

    [Fact]
    public async Task Download_keeps_only_the_selected_distance_and_the_bib_text()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        var result = await SaveAsync(store, EventA, DistanceA, "Giải demo", "2026-12-20", "200M",
            Row(EventA, DistanceA, "0021", "confirmed", "An", RunnerA),
            Row(EventA, DistanceA, "2002", "finished", "Bo"),
            Row(EventA, DistanceB, "2001", "confirmed", "Khác"));

        Assert.Equal(OfflineBibDownloadStatus.Saved, result.Status);
        Assert.Equal(1, result.BibCount);
        Assert.Contains("Đã tải 1 BIB", result.Message);
        var opened = store.Open(Url, Organizer, EventA, DistanceA);
        Assert.True(opened.Ok);
        var bib = Assert.Single(opened.Roster!.Registrations);
        Assert.Equal("0021", bib.BibNumber);
        Assert.Equal(RunnerA, bib.RegistrationId);
        Assert.Equal("An", bib.FullName);

        var rosterFile = Directory.EnumerateFiles(RosterDir(dir.Path, EventA), "*.json").Single();
        using var json = JsonDocument.Parse(File.ReadAllText(rosterFile));
        var registration = json.RootElement.GetProperty("registrations")[0];
        Assert.Equal(JsonValueKind.String, registration.GetProperty("bibNumber").ValueKind);
        Assert.Equal("0021", registration.GetProperty("bibNumber").GetString());
        Assert.Equal(
            ["registrationId", "bibNumber", "fullName", "status"],
            registration.EnumerateObject().Select(item => item.Name).ToArray());
        var text = File.ReadAllText(rosterFile) + File.ReadAllText(EventFile(dir.Path, EventA));
        Assert.DoesNotContain("accessToken", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ServiceKey", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".tmp", string.Join("|", Directory.EnumerateFiles(dir.Path, "*", SearchOption.AllDirectories).Select(Path.GetFileName)));
    }

    [Fact]
    public async Task Same_event_name_and_same_bib_number_open_the_matching_roster()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventA, DistanceA, "Giải trùng", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An A", RunnerA));
        await SaveAsync(store, EventB, DistanceA, "Giải trùng", "2026-12-21", "5K",
            Row(EventB, DistanceA, "2001", "confirmed", "An B", RunnerB));
        await SaveAsync(store, EventA, DistanceB, "Giải trùng", "2026-12-20", "10K",
            Row(EventA, DistanceB, "2001", "confirmed", "Binh", RunnerB));

        var catalog = store.LoadCatalog(Url);
        var labels = catalog.Events.Select(item => item.Label).ToArray();
        Assert.Equal(2, labels.Length);
        Assert.Contains(labels, label => label.Contains("2026-12-20", StringComparison.Ordinal));
        Assert.Contains(labels, label => label.Contains("2026-12-21", StringComparison.Ordinal));
        Assert.Equal("An A", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].FullName);
        Assert.Equal("An B", store.Open(Url, Organizer, EventB, DistanceA).Roster!.Registrations[0].FullName);
        Assert.Equal("Binh", store.Open(Url, Organizer, EventA, DistanceB).Roster!.Registrations[0].FullName);

        var noDateA = await SaveFresh(dir, EventA, null);
        var noDateB = await SaveFresh(dir, EventB, null);
        var ambiguous = noDateB.LoadCatalog(Url).Events.Select(item => item.Label).ToArray();
        Assert.Contains(ambiguous, label => label.Contains(EventA.ToString("D")[..8], StringComparison.OrdinalIgnoreCase));
        Assert.Contains(ambiguous, label => label.Contains(EventB.ToString("D")[..8], StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(noDateA);
    }

    [Fact]
    public async Task Renaming_an_event_updates_the_same_folder_and_leaves_the_other_distance()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventA, DistanceA, "Tên cũ", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA));
        await SaveAsync(store, EventA, DistanceB, "Tên cũ", "2026-12-20", "10K",
            Row(EventA, DistanceB, "3001", "confirmed", "Binh", RunnerB));
        var otherPath = Path.Combine(RosterDir(dir.Path, EventA), DistanceB.ToString("D") + ".json");
        var otherBefore = File.ReadAllText(otherPath);

        await SaveAsync(store, EventA, DistanceA, "Tên mới", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2008", "confirmed", "An moi", RunnerA));

        Assert.Single(Directory.EnumerateDirectories(OrganizerDir(dir.Path)));
        using var index = JsonDocument.Parse(File.ReadAllText(EventFile(dir.Path, EventA)));
        Assert.Equal("Tên mới", index.RootElement.GetProperty("name").GetString());
        Assert.Equal("2008", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);
        Assert.Equal(otherBefore, File.ReadAllText(otherPath));
        Assert.Equal("3001", store.Open(Url, Organizer, EventA, DistanceB).Roster!.Registrations[0].BibNumber);
    }

    [Fact]
    public async Task Refresh_failure_cancel_and_corrupt_files_keep_the_previous_roster()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventA, DistanceA, "Giải", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA));
        await SaveAsync(store, EventA, DistanceB, "Giải", "2026-12-20", "10K",
            Row(EventA, DistanceB, "3001", "confirmed", "Binh", RunnerB));
        var before = File.ReadAllText(PointedRoster(dir.Path, EventA, DistanceA));

        var empty = await OfflineBibDownload.RunAsync(
            store,
            Scope(EventA, DistanceA, "Giải", "5K"),
            (_, _) => Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(new List<RegistrationItem>())),
            () => true,
            CancellationToken.None,
            When);
        Assert.Equal(OfflineBibDownloadStatus.Saved, empty.Status);
        Assert.Equal(0, empty.BibCount);
        Assert.Contains("Đã tải thành công 0 BIB", empty.Message);
        Assert.Empty(store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations);

        await SaveAsync(store, EventA, DistanceA, "Giải", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA));
        before = File.ReadAllText(PointedRoster(dir.Path, EventA, DistanceA));

        var failed = await OfflineBibDownload.RunAsync(
            store,
            Scope(EventA, DistanceA, "Giải", "5K"),
            (_, _) => Task.FromResult(ApiCall<List<RegistrationItem>>.Fail(
                new OrganizerFailure(OrganizerFailureKind.Offline, "Mất kết nối tới RaceDay."))),
            () => true,
            CancellationToken.None,
            When);
        Assert.Equal(OfflineBibDownloadStatus.Failed, failed.Status);
        Assert.DoesNotContain("Đã tải thành công", failed.Message);
        Assert.Equal(before, File.ReadAllText(PointedRoster(dir.Path, EventA, DistanceA)));

        var cts = new CancellationTokenSource();
        var cancelled = await OfflineBibDownload.RunAsync(
            store,
            Scope(EventA, DistanceA, "Giải", "5K"),
            (_, _) =>
            {
                cts.Cancel();
                return Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(new List<RegistrationItem>
                {
                    Row(EventA, DistanceA, "9999", "confirmed", "Muon", RunnerB)
                }));
            },
            () => true,
            cts.Token,
            When);
        Assert.Equal(OfflineBibDownloadStatus.Cancelled, cancelled.Status);
        Assert.Contains("Bản trên máy không đổi", cancelled.Message);
        Assert.DoesNotContain("Đã tải thành công", cancelled.Message);
        Assert.Equal("2001", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);

        var denied = new OfflineBibStore(dir.Path, (_, _) => throw new UnauthorizedAccessException("access denied"));
        var blocked = await OfflineBibDownload.RunAsync(
            denied,
            Scope(EventA, DistanceA, "Giải", "5K"),
            (_, _) => Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(new List<RegistrationItem>
            {
                Row(EventA, DistanceA, "8888", "confirmed", "Loi", RunnerB)
            })),
            () => true,
            CancellationToken.None,
            When);
        Assert.Equal(OfflineBibDownloadStatus.NotWritable, blocked.Status);
        Assert.Contains(dir.Path, blocked.Message);
        Assert.Contains("Không ghi được", blocked.Message);
        Assert.DoesNotContain("Đã tải thành công", blocked.Message);
        Assert.Equal("2001", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);

        var orphanPath = PointedRoster(dir.Path, EventA, DistanceA) + ".incoming.json";
        File.WriteAllText(orphanPath, File.ReadAllText(PointedRoster(dir.Path, EventA, DistanceA)).Replace("2001", "9999", StringComparison.Ordinal));
        File.WriteAllText(Path.Combine(RosterDir(dir.Path, EventA), "." + DistanceA.ToString("D") + ".tmp"), "{\"bibNumber\":\"9999\"}");
        Assert.Equal("2001", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);
        Assert.DoesNotContain("9999", store.LoadCatalog(Url).Events.SelectMany(item => item.Distances).SelectMany(item => item.Registrations).Select(item => item.BibNumber));

        var broken = PointedRoster(dir.Path, EventA, DistanceA);
        File.WriteAllText(broken, "{");
        var brokenOpen = store.Open(Url, Organizer, EventA, DistanceA);
        Assert.False(brokenOpen.Ok);
        Assert.Null(brokenOpen.Roster);
        Assert.Equal("3001", store.Open(Url, Organizer, EventA, DistanceB).Roster!.Registrations[0].BibNumber);
        Assert.Contains(store.LoadCatalog(Url).UnreadablePaths, item => item.Contains(broken, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_late_response_writes_the_original_event_and_distance()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventB, DistanceB, "Giải đang chọn", null, "10K",
            Row(EventB, DistanceB, "3001", "confirmed", "Binh", RunnerB));

        var result = await OfflineBibDownload.RunAsync(
            store,
            Scope(EventA, DistanceA, "Giải đã bấm", "5K"),
            (id, _) =>
            {
                Assert.Equal(EventA, id);
                return Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(new List<RegistrationItem>
                {
                    Row(EventA, DistanceA, "0021", "confirmed", "An", RunnerA),
                    Row(EventB, DistanceB, "3001", "confirmed", "Không lấy", RunnerB)
                }));
            },
            () => false,
            CancellationToken.None,
            When);

        Assert.False(result.AppliesToCurrentSelection);
        Assert.Contains("Giải đã bấm", result.Message);
        Assert.Contains("không gắn vào lựa chọn hiện tại", result.Message);
        Assert.Equal("0021", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);
        Assert.Equal("3001", store.Open(Url, Organizer, EventB, DistanceB).Roster!.Registrations[0].BibNumber);
        Assert.Single(store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations);
    }

    [Fact]
    public async Task Files_stay_beside_the_exe_directory_when_the_working_directory_differs()
    {
        Assert.Equal(
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "offline")),
            OfflineBibPaths.Root());

        using var dir = new TempRoot();
        var exeDir = Path.Combine(dir.Path, "exe");
        var workDir = Path.Combine(dir.Path, "work");
        Directory.CreateDirectory(workDir);
        var store = new OfflineBibStore(OfflineBibPaths.Root(exeDir));
        await SaveAsync(store, EventA, DistanceA, "Giải", null, "5K",
            Row(EventA, DistanceA, "0021", "confirmed", "An", RunnerA));

        Assert.StartsWith(Path.GetFullPath(exeDir), store.Open(Url, Organizer, EventA, DistanceA).Roster is null
            ? ""
            : PointedRoster(store.Root, EventA, DistanceA));
        Assert.True(File.Exists(PointedRoster(Path.Combine(exeDir, "offline"), EventA, DistanceA)));
        Assert.False(Directory.Exists(Path.Combine(workDir, "offline")));
    }

    [Fact]
    public async Task Restart_reads_the_saved_roster_without_calling_the_api()
    {
        using var dir = new TempRoot();
        await SaveAsync(new OfflineBibStore(dir.Path), EventA, DistanceA, "Giải", "2026-12-20", "200M",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA),
            Row(EventA, DistanceA, "2002", "confirmed", "Binh"));

        var restarted = new OfflineBibStore(dir.Path);
        var catalog = restarted.LoadCatalog(Url);
        var entry = Assert.Single(catalog.Events);
        var distance = Assert.Single(entry.Distances);
        Assert.Equal("Giải", entry.Name);
        Assert.Equal(["2001", "2002"], distance.Registrations.Select(item => item.BibNumber).ToArray());
        Assert.Equal("2001", restarted.Open(Url, entry.OrganizerId, entry.EventId, distance.DistanceId).Roster!.Registrations[0].BibNumber);
        var offline = await OfflineBibDownload.RunAsync(
            restarted,
            Scope(EventA, DistanceA, "Giải", "200M"),
            (_, _) => Task.FromResult(ApiCall<List<RegistrationItem>>.Fail(
                new OrganizerFailure(OrganizerFailureKind.Offline, "Mất kết nối tới RaceDay."))),
            () => true,
            CancellationToken.None);
        Assert.Equal(OfflineBibDownloadStatus.Failed, offline.Status);
        Assert.Equal("2001", restarted.Open(Url, Organizer, entry.EventId, distance.DistanceId).Roster!.Registrations[0].BibNumber);
    }

    [Fact]
    public void Environment_key_follows_the_normalized_url_and_changes_with_the_tunnel()
    {
        Assert.True(OfflineEnvironmentKey.TryCreate("https://AbC.trycloudflare.com/", out var https));
        Assert.True(OfflineEnvironmentKey.TryCreate("https://abc.trycloudflare.com", out var same));
        Assert.Equal(https, same);
        Assert.True(OfflineEnvironmentKey.TryCreate("HTTP://LOCALHOST:5080/", out var local));
        Assert.True(OfflineEnvironmentKey.TryCreate("http://localhost:5080", out var localSame));
        Assert.Equal(local, localSame);
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var first));
        Assert.True(OfflineEnvironmentKey.TryCreate(OtherUrl, out var second));
        Assert.NotEqual(first, second);
        Assert.Matches("^[0-9a-f]{16}$", first);
        Assert.False(OfflineEnvironmentKey.TryCreate("not a url", out _));
    }

    [Fact]
    public async Task A_different_tunnel_does_not_see_the_saved_roster()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventA, DistanceA, "Giải", null, "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA));
        Assert.Empty(store.LoadCatalog(OtherUrl).Events);
        Assert.False(store.Open(OtherUrl, Organizer, EventA, DistanceA).Ok);
    }

    [Fact]
    public async Task A_failed_first_write_of_the_index_does_not_publish_a_roster()
    {
        using var dir = new TempRoot();
        var writes = 0;
        var store = new OfflineBibStore(dir.Path, (path, contents) =>
        {
            writes++;
            if (writes == 2)
            {
                throw new IOException("disk full " + path);
            }

            GatewayConfigStore.SaveAtomic(path, contents);
        });

        var error = await Assert.ThrowsAsync<OfflineBibWriteException>(() => Task.Run(() =>
            store.Commit(
                Scope(EventA, DistanceA, "Giải", "5K"),
                [Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA)],
                When)));
        Assert.Contains("Không ghi được", error.Message);
        Assert.Empty(store.LoadCatalog(Url).Events);
        Assert.DoesNotContain(
            Directory.EnumerateFiles(dir.Path, "*", SearchOption.AllDirectories),
            path => path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_failed_index_update_keeps_the_previous_roster_readable()
    {
        using var dir = new TempRoot();
        var store = new OfflineBibStore(dir.Path);
        await SaveAsync(store, EventA, DistanceA, "Giải", "2026-12-20", "5K",
            Row(EventA, DistanceA, "2001", "confirmed", "An", RunnerA));
        var eventPath = EventFile(dir.Path, EventA);
        File.SetAttributes(eventPath, File.GetAttributes(eventPath) | FileAttributes.ReadOnly);
        try
        {
            var blocked = await OfflineBibDownload.RunAsync(
                store,
                Scope(EventA, DistanceA, "Giải", "5K"),
                (_, _) => Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(new List<RegistrationItem>
                {
                    Row(EventA, DistanceA, "8888", "confirmed", "Moi", RunnerB)
                })),
                () => true,
                CancellationToken.None,
                When);
            Assert.Equal(OfflineBibDownloadStatus.NotWritable, blocked.Status);
            Assert.Contains(eventPath, blocked.Message);
            Assert.DoesNotContain("Đã tải thành công", blocked.Message);
            Assert.Equal("2001", store.Open(Url, Organizer, EventA, DistanceA).Roster!.Registrations[0].BibNumber);
            Assert.DoesNotContain(
                "8888",
                store.LoadCatalog(Url).Events.SelectMany(item => item.Distances).SelectMany(item => item.Registrations).Select(item => item.BibNumber));
        }
        finally
        {
            File.SetAttributes(eventPath, File.GetAttributes(eventPath) & ~FileAttributes.ReadOnly);
        }
    }

    private static async Task<OfflineBibDownloadResult> SaveAsync(
        OfflineBibStore store,
        Guid eventId,
        Guid distanceId,
        string eventName,
        string? date,
        string distanceName,
        params RegistrationItem[] rows)
    {
        var result = await OfflineBibDownload.RunAsync(
            store,
            new OfflineDownloadScope(Url, Organizer, eventId, eventName, date, distanceId, distanceName),
            (id, _) =>
            {
                Assert.Equal(eventId, id);
                return Task.FromResult(ApiCall<List<RegistrationItem>>.Ok(rows.ToList()));
            },
            () => true,
            CancellationToken.None,
            When);
        Assert.Equal(OfflineBibDownloadStatus.Saved, result.Status);
        return result;
    }

    private static async Task<OfflineBibStore> SaveFresh(TempRoot dir, Guid eventId, string? date)
    {
        var nested = Path.Combine(dir.Path, "names-" + eventId.ToString("N"));
        var store = new OfflineBibStore(nested);
        await SaveAsync(store, eventId, DistanceA, "Giải trùng", date, "5K",
            Row(eventId, DistanceA, "2001", "confirmed", eventId.ToString("N")));
        if (eventId == EventB)
        {
            await SaveAsync(store, EventA, DistanceA, "Giải trùng", date, "5K",
                Row(EventA, DistanceA, "2002", "confirmed", "A"));
        }

        return store;
    }

    private static OfflineDownloadScope Scope(Guid eventId, Guid distanceId, string eventName, string distanceName) =>
        new(Url, Organizer, eventId, eventName, "2026-12-20", distanceId, distanceName);

    private static RegistrationItem Row(Guid eventId, Guid distanceId, string bib, string status, string name, Guid? id = null) =>
        new()
        {
            Id = id ?? Guid.NewGuid(),
            EventId = eventId,
            DistanceId = distanceId,
            BibNumber = bib,
            Status = status,
            FullName = name
        };

    private static string OrganizerDir(string root)
    {
        Assert.True(OfflineEnvironmentKey.TryCreate(Url, out var key));
        return Path.Combine(root, key, Organizer.ToString("D"));
    }

    private static string EventFile(string root, Guid eventId) =>
        Path.Combine(OrganizerDir(root), eventId.ToString("D"), "event.json");

    private static string RosterDir(string root, Guid eventId) =>
        Path.Combine(OrganizerDir(root), eventId.ToString("D"), "rosters");

    private static string PointedRoster(string root, Guid eventId, Guid distanceId) =>
        Path.Combine(RosterDir(root, eventId), distanceId.ToString("D") + ".json");

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-offline-" + Guid.NewGuid().ToString("N"));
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
