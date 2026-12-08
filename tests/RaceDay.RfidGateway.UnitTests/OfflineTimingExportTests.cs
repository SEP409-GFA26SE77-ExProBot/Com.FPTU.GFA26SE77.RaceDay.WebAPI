using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.UnitTests;

public class OfflineTimingExportTests
{
    private const string Url = "https://tunnel-a.example";
    private const string ReaderId = "rd-aabbccddeeff00112233445566778899";
    private const string Epc = "E20000112233445566778899";
    private const string OtherEpc = "E2000011223344556677889A";
    private static readonly DateTime When = new(2026, 12, 7, 1, 15, 1, DateTimeKind.Utc);
    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid OtherOrganizer = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid OtherEvent = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid RunnerId = Guid.Parse("66666666-6666-6666-6666-666666666666");
    private static readonly Guid OtherRunner = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid StartId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid FinishId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    [Fact]
    public void Reopen_offline_exports_the_saved_laps_of_one_event()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        var bibs = new OfflineBibStore(dir.Path);
        var assignments = new OfflineAssignmentStore(dir.Path);
        bibs.Commit(
            new OfflineDownloadScope(Url, OrganizerId, EventId, "Giải Á", null, DistanceId, "5K"),
            [new RegistrationItem { Id = RunnerId, EventId = EventId, DistanceId = DistanceId, Status = "confirmed", BibNumber = "0021", FullName = "Nguyễn Văn Á" }],
            When);
        var start = timing.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        timing.RememberRegistration(Scope(StartId), start.Lap!.ReadId, RunnerId, null);
        timing.Record(Scope(StartId, OtherEvent, OtherOrganizer), OtherEpc, When.AddMinutes(5), TimestampSources.GatewayClock);

        var reopened = new OfflineTimingStore(dir.Path);
        var exported = OfflineTimingExport.Write(
            reopened, new OfflineBibStore(dir.Path), new OfflineAssignmentStore(dir.Path),
            Url, new OfflineExportAuthority(OrganizerId), OrganizerId, EventId, "Giải Á", When.AddHours(2));

        Assert.True(exported.Succeeded);
        Assert.Equal(1, exported.LapCount);
        Assert.Contains("Đã xuất 1 lượt của Giải Á", exported.Message);
        Assert.Contains("File chỉ gồm dữ liệu đã lưu trên máy này", exported.Message);
        var text = File.ReadAllText(exported.FilePath!);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, File.ReadAllBytes(exported.FilePath!)[..3]);
        Assert.Contains("0021", text);
        Assert.Contains("Nguyễn Văn Á", text);
        Assert.Contains("2026-12-07T01:15:01", text);
        Assert.DoesNotContain(OtherEvent.ToString("D"), text);
        Assert.Contains(start.Lap.ReadId.ToString("D"), text);
        Assert.Equal(1, text.Split(start.Lap.ReadId.ToString("D")).Length - 1);
    }

    [Fact]
    public void Start_and_finish_are_two_rows_and_a_repeat_at_the_same_checkpoint_is_one()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        var start = timing.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        var finish = timing.Record(Scope(FinishId), Epc, When.AddMinutes(40), TimestampSources.GatewayClock);
        var repeat = timing.Record(Scope(StartId), Epc, When.AddSeconds(20), TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Duplicate, repeat.Status);
        Assert.Equal(start.Lap!.ReadId, repeat.Lap!.ReadId);

        var later = timing.Record(Scope(StartId), OtherEpc, When.AddSeconds(30), TimestampSources.GatewayClock);
        timing.RememberRegistration(Scope(StartId), start.Lap.ReadId, RunnerId, "0021");
        timing.RememberRegistration(Scope(StartId), later.Lap!.ReadId, RunnerId, "0021");

        var exported = Export(dir.Path, When.AddHours(1));
        var rows = DataRows(exported.FilePath!);
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, row => row.Contains(StartId.ToString("D")) && row.Contains(start.Lap.ReadId.ToString("D")));
        Assert.Contains(rows, row => row.Contains(FinishId.ToString("D")) && row.Contains(finish.Lap!.ReadId.ToString("D")));
        Assert.DoesNotContain(rows, row => row.Contains(later.Lap.ReadId.ToString("D")));
        Assert.Equal(OfflineTimingStatus.Suppressed, new OfflineTimingStore(dir.Path).List(Url, OrganizerId, EventId).Single(item => item.ReadId == later.Lap.ReadId).Status);
    }

    [Fact]
    public void Statuses_are_exported_and_the_original_scan_time_stays_after_sync()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        var pending = timing.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        var waiting = timing.Record(Scope(StartId), OtherEpc, When.AddSeconds(1), TimestampSources.GatewayClock);
        var blocked = timing.Record(Scope(FinishId), "E2000011223344556677889B", When.AddSeconds(2), TimestampSources.GatewayClock);
        timing.MarkWaitingForMap(Scope(StartId), waiting.Lap!.ReadId, "Chờ ánh xạ.", When.AddMinutes(1));
        timing.MarkBlocked(Scope(FinishId), blocked.Lap!.ReadId, "Bị chặn.");
        var before = Export(dir.Path, When.AddHours(1));
        var beforeText = File.ReadAllText(before.FilePath!);
        Assert.Contains("pending", beforeText);
        Assert.Contains("waitingForMap", beforeText);
        Assert.Contains("blocked", beforeText);
        Assert.Contains("2026-12-07T01:15:01.0000000Z", beforeText);

        timing.MarkServerConfirmed(Scope(StartId), pending.Lap!.ReadId, "Accepted");
        var after = Export(dir.Path, When.AddHours(2));
        var afterText = File.ReadAllText(after.FilePath!);
        Assert.Contains("serverConfirmed", afterText);
        Assert.Contains("2026-12-07T01:15:01.0000000Z", afterText);
        Assert.NotEqual(before.FilePath, after.FilePath);
        Assert.Equal(beforeText, File.ReadAllText(before.FilePath!));
        Assert.Equal(3, after.LapCount);
    }

    [Fact]
    public void Bib_leading_zero_and_a_quoted_vietnamese_name_stay_in_the_csv()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        var bibs = new OfflineBibStore(dir.Path);
        bibs.Commit(
            new OfflineDownloadScope(Url, OrganizerId, EventId, "Giải Á", null, DistanceId, "5K"),
            [new RegistrationItem
            {
                Id = RunnerId,
                EventId = EventId,
                DistanceId = DistanceId,
                Status = "confirmed",
                BibNumber = "0021",
                FullName = "Nguyễn, \"An\""
            }],
            When);
        var lap = timing.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        timing.RememberRegistration(Scope(StartId), lap.Lap!.ReadId, RunnerId, "0021");

        var exported = OfflineTimingExport.Write(
            timing, bibs, new OfflineAssignmentStore(dir.Path),
            Url, new OfflineExportAuthority(OrganizerId), OrganizerId, EventId, "Giải Á", When);
        var text = File.ReadAllText(exported.FilePath!);
        Assert.Contains(",0021,pending,\"Nguyễn, \"\"An\"\"\"", text);
        Assert.DoesNotContain(",21,", text);
    }

    [Fact]
    public void A_second_export_keeps_the_first_file_and_a_write_error_is_not_success()
    {
        using var dir = new TempRoot();
        var timing = new OfflineTimingStore(dir.Path);
        timing.Record(Scope(StartId), Epc, When, TimestampSources.GatewayClock);
        var first = Export(dir.Path, When.AddHours(1));
        var second = Export(dir.Path, When.AddHours(1));
        Assert.True(first.Succeeded);
        Assert.True(second.Succeeded);
        Assert.NotEqual(first.FilePath, second.FilePath);
        Assert.True(File.Exists(first.FilePath));
        Assert.EndsWith("-2.csv", second.FilePath);

        var failed = OfflineTimingExport.Write(
            timing,
            new OfflineBibStore(dir.Path),
            new OfflineAssignmentStore(dir.Path),
            Url,
            new OfflineExportAuthority(OrganizerId),
            OrganizerId,
            EventId,
            "Giải Á",
            When.AddHours(3),
            (_, _) => throw new IOException("đĩa đầy"));
        Assert.False(failed.Succeeded);
        Assert.Null(failed.FilePath);
        Assert.Contains("Không xuất được CSV", failed.Message);
        Assert.DoesNotContain("Đã xuất", failed.Message);
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(first.FilePath!)!, "*.csv").Length);
    }

    [Fact]
    public void An_event_without_laps_is_reported_and_choices_stay_in_one_environment()
    {
        using var dir = new TempRoot();
        var bibs = new OfflineBibStore(dir.Path);
        bibs.Commit(
            new OfflineDownloadScope(Url, OrganizerId, EventId, "Giải Á", null, DistanceId, "5K"),
            [new RegistrationItem { Id = RunnerId, EventId = EventId, DistanceId = DistanceId, Status = "confirmed", BibNumber = "0021", FullName = "An" }],
            When);
        bibs.Commit(
            new OfflineDownloadScope(Url, OtherOrganizer, OtherEvent, "Giải khác", null, DistanceId, "5K"),
            [new RegistrationItem { Id = OtherRunner, EventId = OtherEvent, DistanceId = DistanceId, Status = "confirmed", BibNumber = "0099", FullName = "B" }],
            When);
        var timing = new OfflineTimingStore(dir.Path);
        var empty = OfflineTimingExport.Write(
            timing, bibs, new OfflineAssignmentStore(dir.Path),
            Url, new OfflineExportAuthority(OrganizerId), OrganizerId, EventId, "Giải Á", When);
        Assert.False(empty.Succeeded);
        Assert.Equal(OfflineTimingExport.EmptyMessage, empty.Message);
        Assert.DoesNotContain("Đã xuất", empty.Message);

        var mine = OfflineTimingExport.Choices(Url, new OfflineExportAuthority(OrganizerId), bibs, timing);
        Assert.Equal(EventId, Assert.Single(mine).EventId);
        var anonymous = OfflineTimingExport.Choices(Url, new OfflineExportAuthority(Guid.Empty), bibs, timing);
        Assert.Empty(anonymous);
    }

    private static OfflineTimingCsvExport Export(string root, DateTime when)
    {
        return OfflineTimingExport.Write(
            new OfflineTimingStore(root),
            new OfflineBibStore(root),
            new OfflineAssignmentStore(root),
            Url,
            new OfflineExportAuthority(OrganizerId),
            OrganizerId,
            EventId,
            "Giải Á",
            when);
    }

    private static OfflineTimingScope Scope(Guid checkpointId, Guid? eventId = null, Guid? organizerId = null) =>
        new(Url, organizerId ?? OrganizerId, eventId ?? EventId, DistanceId, checkpointId, ReaderId);

    private static List<string> DataRows(string path) =>
        File.ReadAllLines(path).Skip(1).Where(line => line.Length > 0).ToList();

    private sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-csv-" + Guid.NewGuid().ToString("N"));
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
