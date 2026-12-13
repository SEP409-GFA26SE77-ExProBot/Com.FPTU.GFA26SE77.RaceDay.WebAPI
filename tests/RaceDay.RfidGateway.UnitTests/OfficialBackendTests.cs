using System.Net;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.WinForms;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.UnitTests;

public sealed class OfficialBackendTests
{
    private const string TunnelUrl = "https://old-race.trycloudflare.com";
    private const string TunnelKey = "tunnel-service-key-do-not-send";
    private const string OfficialKey = "official-service-key-keep";
    private const string FreshKey = "fresh-service-key-after-pair";
    private const string ReaderId = "rd-00112233445566778899aabbccddeeff";
    private const string Epc = "E20000112233445566778899";
    private static readonly Guid OrganizerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid EventId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid DistanceId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid CheckpointId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTime OfficialWhen = new(2026, 12, 9, 1, 2, 3, 456, DateTimeKind.Utc);
    private static readonly DateTime TunnelWhen = new(2026, 12, 8, 4, 5, 6, DateTimeKind.Utc);
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task Expired_tunnel_is_ignored_on_open_probe_login_and_the_background_timer()
    {
        using var root = new TempFolder();
        var profileDir = Path.Combine(root.Path, "profiles");
        var offline = Path.Combine(root.Path, "offline");
        Directory.CreateDirectory(profileDir);
        var profile = Path.Combine(profileDir, "finish.json");
        var prefs = Path.Combine(root.Path, "organizer-ui.json");
        WriteProfile(profile, TunnelUrl, TunnelKey);
        new OrganizerUiPreferences
        {
            BaseUrl = TunnelUrl + "/",
            Username = "organizer",
            ConfigPath = profile
        }.Save(prefs);

        var store = new OfflineTimingStore(offline);
        var officialLap = store.Record(Scope("https://API.raceday.site/"), Epc, OfficialWhen, TimestampSources.GatewayClock);
        var tunnelLap = store.Record(Scope(TunnelUrl), Epc, TunnelWhen, TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Saved, officialLap.Status);
        Assert.Equal(OfflineCaptureStatus.Saved, tunnelLap.Status);

        var handler = new RecordingHandler();
        await RunSta(async () =>
        {
            using var api = new OrganizerApiClient(handler);
            using var form = Form(api, prefs, profileDir, offline, handler);
            Invoke(form, "LoadPreferences");
            await InvokeAsync(form, "ProbeRaceDayAsync");
            Set(form, "_password", (TextBox box) => box.Text = "race-day-pass");
            await InvokeAsync(form, "LoginAsync");
            var readers = (List<RfidReaderItem>)Get(form, "_readerRows")!;
            readers.Add(new RfidReaderItem
            {
                ReaderId = ReaderId,
                EventId = EventId,
                DistanceId = DistanceId,
                CheckpointId = CheckpointId,
                Status = "Active"
            });
            await InvokeAsync(form, "SyncTimingAsync");
            var started = Invoke(form, "StartGatewayCore", false);
            var outcome = Assert.IsType<ValueTuple<bool, string?>>(started);
            Assert.False(outcome.Item1);
            Assert.DoesNotContain(TunnelKey, outcome.Item2);

            var baseUrl = (string)Invoke(form, "BaseUrl")!;
            var token = (string)Get(form, "_token")!;
            Assert.Equal(OrganizerBackend.BaseUrl, baseUrl);
            await api.ListRegistrationsAsync(baseUrl, token, EventId, CancellationToken.None);
            await api.ConfirmAssignmentAsync(baseUrl, token, Guid.NewGuid(), Epc, CancellationToken.None);
            await api.StartCheckpointScanAsync(baseUrl, token, ReaderId, CancellationToken.None);
            await api.ListTimelineAsync(baseUrl, token, EventId, "1001", DistanceId, CancellationToken.None);
            await api.IssuePairingCodeAsync(baseUrl, token, EventId, DistanceId, CheckpointId, CancellationToken.None);
        });

        Assert.NotEmpty(handler.Captured);
        AssertOnlyOfficial(handler);
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.Health);
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.Login);
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.Registrations(EventId));
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.Assignments);
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.CheckpointScan(ReaderId));
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath.Contains("/race-logs", StringComparison.Ordinal));
        Assert.Contains(handler.Captured, item => item.Uri.AbsolutePath == RaceDayApiRoutes.PairingCodes);
        Assert.DoesNotContain(handler.Captured, item => item.Uri.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal));
        Assert.DoesNotContain(handler.Captured, item => item.Headers.ContainsKey("X-Service-Key"));

        var stillTunnel = File.ReadAllText(profile);
        Assert.Contains(TunnelUrl, stillTunnel);
        Assert.Contains(TunnelKey, stillTunnel);
        var savedPrefs = OrganizerUiPreferences.Load(prefs);
        Assert.Equal(OrganizerBackend.BaseUrl, savedPrefs.BaseUrl);
        Assert.Equal(OfflineTimingStatus.Pending, store.List(OrganizerBackend.BaseUrl, OrganizerId, EventId).Single().Status);
        Assert.Equal(tunnelLap.Lap!.ReadId, store.List(TunnelUrl, OrganizerId, EventId).Single().ReadId);
        Assert.Equal(OfflineTimingStatus.Pending, store.List(TunnelUrl, OrganizerId, EventId).Single().Status);

        var loaded = GatewayConfigLoader.Load(profile, root.Path, root.Path);
        Assert.Equal(TunnelUrl, loaded.Options.BaseUrl);
        Assert.Equal(TunnelKey, loaded.Options.ServiceKey);
        var blocked = Assert.Throws<InvalidOperationException>(() => OrganizerBackend.ForOrganizerSession(loaded.Options));
        Assert.DoesNotContain(TunnelKey, blocked.Message);
    }

    [Fact]
    public async Task Official_pending_timing_is_sent_and_the_tunnel_queue_stays_put()
    {
        using var root = new TempFolder();
        var profileDir = Path.Combine(root.Path, "profiles");
        var offline = Path.Combine(root.Path, "offline");
        Directory.CreateDirectory(profileDir);
        var profile = Path.Combine(profileDir, "finish.json");
        var prefs = Path.Combine(root.Path, "organizer-ui.json");
        WriteProfile(profile, "https://API.raceday.site/", OfficialKey);
        new OrganizerUiPreferences
        {
            BaseUrl = TunnelUrl,
            Username = "organizer",
            ConfigPath = profile
        }.Save(prefs);

        var store = new OfflineTimingStore(offline);
        var officialLap = store.Record(Scope("https://api.raceday.site/"), Epc, OfficialWhen, TimestampSources.GatewayClock);
        var tunnelLap = store.Record(Scope(TunnelUrl), Epc, TunnelWhen, TimestampSources.GatewayClock);
        Assert.Equal(OfflineCaptureStatus.Saved, officialLap.Status);
        Assert.Equal(OfflineCaptureStatus.Saved, tunnelLap.Status);
        Assert.True(OfflineEnvironmentKey.TryCreate(OrganizerBackend.BaseUrl, out var officialKey));
        Assert.True(OfflineEnvironmentKey.TryCreate("https://API.raceday.site/", out var variantKey));
        Assert.Equal(officialKey, variantKey);
        Assert.True(OfflineEnvironmentKey.TryCreate(TunnelUrl, out var tunnelKey));
        Assert.NotEqual(officialKey, tunnelKey);

        var handler = new RecordingHandler();
        await RunSta(async () =>
        {
            using var api = new OrganizerApiClient(handler);
            using var form = Form(api, prefs, profileDir, offline, handler);
            Invoke(form, "LoadPreferences");
            Set(form, "_password", (TextBox box) => box.Text = "race-day-pass");
            await InvokeAsync(form, "LoginAsync");
            var readers = (List<RfidReaderItem>)Get(form, "_readerRows")!;
            readers.Add(new RfidReaderItem
            {
                ReaderId = ReaderId,
                EventId = EventId,
                DistanceId = DistanceId,
                CheckpointId = CheckpointId,
                Status = "Active"
            });
            await InvokeAsync(form, "SyncTimingAsync");
        });

        var timing = Assert.Single(handler.Captured, item => item.Uri.AbsolutePath.Contains("timing-reads", StringComparison.Ordinal));
        Assert.Equal("api.raceday.site", timing.Uri.Host);
        Assert.Equal("https", timing.Uri.Scheme);
        Assert.Equal(OfficialKey, Assert.Single(timing.Headers["X-Service-Key"]));
        Assert.DoesNotContain(TunnelKey, timing.Body);
        using (var body = JsonDocument.Parse(timing.Body))
        {
            Assert.Equal(officialLap.Lap!.ReadId, body.RootElement.GetProperty("readId").GetGuid());
            var observed = body.RootElement.GetProperty("observedAtUtc").GetDateTime();
            Assert.Equal(OfficialWhen, DateTime.SpecifyKind(observed, DateTimeKind.Utc));
        }

        AssertOnlyOfficial(handler);
        var confirmed = Assert.Single(store.List(OrganizerBackend.BaseUrl, OrganizerId, EventId));
        Assert.Equal(officialLap.Lap.ReadId, confirmed.ReadId);
        Assert.Equal(OfficialWhen, DateTime.SpecifyKind(confirmed.ObservedAtUtc, DateTimeKind.Utc));
        Assert.Equal(OfflineTimingStatus.ServerConfirmed, confirmed.Status);
        var leftBehind = Assert.Single(store.List(TunnelUrl, OrganizerId, EventId));
        Assert.Equal(tunnelLap.Lap!.ReadId, leftBehind.ReadId);
        Assert.Equal(TunnelWhen, DateTime.SpecifyKind(leftBehind.ObservedAtUtc, DateTimeKind.Utc));
        Assert.Equal(OfflineTimingStatus.Pending, leftBehind.Status);
        Assert.True(Directory.Exists(Path.Combine(offline, tunnelKey)));
        Assert.True(Directory.Exists(Path.Combine(offline, officialKey)));
    }

    [Fact]
    public async Task Fresh_install_reopen_save_and_pair_keep_the_official_host()
    {
        using var root = new TempFolder();
        var profileDir = Path.Combine(root.Path, "profiles");
        var offline = Path.Combine(root.Path, "offline");
        Directory.CreateDirectory(profileDir);
        var prefs = Path.Combine(root.Path, "organizer-ui.json");
        var handler = new RecordingHandler();

        await RunSta(async () =>
        {
            using var api = new OrganizerApiClient(handler);
            using var form = Form(api, prefs, profileDir, offline, handler);
            Invoke(form, "LoadPreferences");
            await InvokeAsync(form, "ProbeRaceDayAsync");
        });

        Assert.False(File.Exists(prefs));
        AssertOnlyOfficial(handler);
        var created = OrganizerProfileFactory.TryCreate(profileDir, "checkpoint-1");
        Assert.True(created.Created);
        var createdDoc = GatewayConfigLoader.ReadObject(created.Path!);
        Assert.Equal(OrganizerBackend.BaseUrl, GatewayConfigLoader.ReadString(createdDoc, "Api", "BaseUrl"));
        Assert.Equal("", GatewayConfigLoader.ReadString(createdDoc, "Api", "ServiceKey"));

        var tunnelProfile = Path.Combine(profileDir, "finish.json");
        WriteProfile(tunnelProfile, TunnelUrl, TunnelKey, "10.8.8.8", 9000);
        new OrganizerUiPreferences { BaseUrl = TunnelUrl, Username = "organizer", ConfigPath = tunnelProfile }.Save(prefs);
        handler.Captured.Clear();

        await RunSta(async () =>
        {
            using var api = new OrganizerApiClient(handler);
            using var form = Form(api, prefs, profileDir, offline, handler);
            Invoke(form, "LoadPreferences");
            await InvokeAsync(form, "SaveHostAsync");
            await InvokeAsync(form, "ProbeRaceDayAsync");
        });

        var saved = GatewayConfigLoader.ReadObject(tunnelProfile);
        Assert.Equal(OrganizerBackend.BaseUrl, GatewayConfigLoader.ReadString(saved, "Api", "BaseUrl"));
        Assert.Equal("", GatewayConfigLoader.ReadString(saved, "Api", "ServiceKey"));
        Assert.Equal("10.8.8.8", GatewayConfigLoader.ReadString(saved, "Reader", "Host"));
        Assert.Equal(9000, GatewayConfigLoader.ReadInt(saved, "Reader", "Port"));
        Assert.Equal(ReaderId, GatewayConfigLoader.ReadString(saved, "Reader", "ReaderId"));
        Assert.DoesNotContain(TunnelKey, File.ReadAllText(tunnelProfile));
        Assert.Equal(OrganizerBackend.BaseUrl, OrganizerUiPreferences.Load(prefs).BaseUrl);
        AssertOnlyOfficial(handler);

        File.WriteAllText(prefs, File.ReadAllText(prefs).Replace(OrganizerBackend.BaseUrl, TunnelUrl, StringComparison.Ordinal));
        handler.Captured.Clear();
        await RunSta(async () =>
        {
            using var api = new OrganizerApiClient(handler);
            using var form = Form(api, prefs, profileDir, offline, handler);
            Invoke(form, "LoadPreferences");
            await InvokeAsync(form, "ProbeRaceDayAsync");
        });
        AssertOnlyOfficial(handler);
        Assert.Equal(OrganizerBackend.BaseUrl, GatewayConfigLoader.ReadString(GatewayConfigLoader.ReadObject(tunnelProfile), "Api", "BaseUrl"));

        var draft = GatewayPairingWorkflow.LoadOrCreate(tunnelProfile);
        Assert.True(string.IsNullOrEmpty(GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey")));
        OrganizerBackend.Retarget(draft);
        GatewayPairingWorkflow.PrepareDraft(draft, OrganizerBackend.BaseUrl, "10.8.8.8", 9000);
        var paired = await GatewayPairingWorkflow.CompleteAsync(
            draft,
            tunnelProfile,
            "pairing-code",
            (_, _) => Task.FromResult(new GatewayPairingRedeemResult(true, ReaderId, FreshKey, null)),
            GatewayConfigStore.TrySave,
            CancellationToken.None);
        Assert.True(paired.Saved);
        var afterPair = GatewayConfigLoader.Load(tunnelProfile, root.Path, root.Path);
        Assert.Equal(OrganizerBackend.BaseUrl, afterPair.Options.BaseUrl);
        Assert.Equal(FreshKey, afterPair.Options.ServiceKey);
        Assert.DoesNotContain(TunnelKey, File.ReadAllText(tunnelProfile));
        var session = OrganizerBackend.ForOrganizerSession(afterPair.Options);
        Assert.Equal(OrganizerBackend.BaseUrl, session.BaseUrl);
        Assert.Equal(FreshKey, session.ServiceKey);
    }

    [Fact]
    public void Old_pin_does_not_open_the_official_environment_and_an_official_pin_survives_normalization()
    {
        using var root = new TempFolder();
        var locks = new OfflineOperatorLock(root.Path);
        Assert.True(locks.SetPin(TunnelUrl, OrganizerId, "1234", "1234").Succeeded);
        Assert.False(locks.TryUnlock(OrganizerBackend.BaseUrl, "1234", out _, out _));
        Assert.True(locks.SetPin("https://API.raceday.site/", OrganizerId, "9876", "9876").Succeeded);
        Assert.True(locks.TryUnlock(OrganizerBackend.BaseUrl, "9876", out var unlocked, out var message));
        Assert.Equal(OrganizerId, unlocked);
        Assert.Equal("", message);
        Assert.False(locks.TryUnlock(TunnelUrl, "9876", out _, out _));
        Assert.True(locks.TryUnlock(TunnelUrl, "1234", out var tunnelOrganizer, out _));
        Assert.Equal(OrganizerId, tunnelOrganizer);
        Assert.True(OfflineEnvironmentKey.TryCreate(TunnelUrl, out var tunnelKey));
        Assert.True(Directory.Exists(Path.Combine(root.Path, tunnelKey)));
    }

    [Fact]
    public void Hardware_edit_of_a_tunnel_profile_drops_the_old_key_in_the_same_write()
    {
        using var root = new TempFolder();
        var path = Path.Combine(root.Path, "finish.json");
        WriteProfile(path, TunnelUrl, TunnelKey);
        var session = GatewayConfigEditor.Open(path);
        var result = GatewayConfigEditor.TryApplyOrganizerHardware(session, "10.1.1.1", "9001", cancelled: false);
        Assert.Equal(GatewayConfigEditStatus.Saved, result.Status);
        Assert.Equal(OrganizerBackend.BaseUrl, result.GatewayBaseUrl);
        Assert.DoesNotContain(TunnelKey, result.Message);
        var document = GatewayConfigLoader.ReadObject(path);
        Assert.Equal(OrganizerBackend.BaseUrl, GatewayConfigLoader.ReadString(document, "Api", "BaseUrl"));
        Assert.Equal("", GatewayConfigLoader.ReadString(document, "Api", "ServiceKey"));
        Assert.Equal("10.1.1.1", GatewayConfigLoader.ReadString(document, "Reader", "Host"));
        Assert.Equal(9001, GatewayConfigLoader.ReadInt(document, "Reader", "Port"));
        Assert.Equal(ReaderId, GatewayConfigLoader.ReadString(document, "Reader", "ReaderId"));

        WriteProfile(path, "https://api.raceday.site/", OfficialKey, "10.1.1.1", 9001);
        session = GatewayConfigEditor.Open(path);
        result = GatewayConfigEditor.TryApplyOrganizerHardware(session, "10.1.1.1", "9002", cancelled: false);
        Assert.Equal(GatewayConfigEditStatus.Saved, result.Status);
        document = GatewayConfigLoader.ReadObject(path);
        Assert.Equal(OrganizerBackend.BaseUrl, GatewayConfigLoader.ReadString(document, "Api", "BaseUrl"));
        Assert.Equal(OfficialKey, GatewayConfigLoader.ReadString(document, "Api", "ServiceKey"));
        Assert.Equal(9002, GatewayConfigLoader.ReadInt(document, "Reader", "Port"));
    }

    [Fact]
    public async Task Gateway_session_polls_the_official_host_only_with_a_key_from_that_environment()
    {
        using var root = new TempFolder();
        var tunnel = Path.Combine(root.Path, "tunnel.json");
        var official = Path.Combine(root.Path, "official.json");
        WriteProfile(tunnel, TunnelUrl, TunnelKey);
        WriteProfile(official, "https://api.raceday.site/", OfficialKey);
        var tunnelOptions = GatewayConfigLoader.Load(tunnel, root.Path, root.Path).Options;
        var officialOptions = GatewayConfigLoader.Load(official, root.Path, root.Path).Options;
        Assert.Equal(TunnelUrl, tunnelOptions.BaseUrl);
        Assert.Throws<InvalidOperationException>(() => OrganizerBackend.ForOrganizerSession(tunnelOptions));

        var handler = new RecordingHandler();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var result = await GatewaySession.RunAsync(
            OrganizerBackend.ForOrganizerSession(officialOptions),
            cts.Token,
            log: _ => { },
            maxPolls: 1,
            connect: _ => Task.FromResult<IYpd202Session>(new IdleReader()),
            allowCheckpointTiming: () => false,
            httpHandler: handler);

        Assert.Equal(0, result.ExitCode);
        var poll = Assert.Single(handler.Captured);
        Assert.Equal("api.raceday.site", poll.Uri.Host);
        Assert.StartsWith("https://api.raceday.site/api/v1/race-monitoring/rfid/read-requests/next", poll.Uri.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal(OfficialKey, Assert.Single(poll.Headers["X-Service-Key"]));
        Assert.DoesNotContain(TunnelKey, poll.Body + poll.Uri);
        AssertOnlyOfficial(handler);
    }

    [Fact]
    public void The_organizer_screen_no_longer_asks_for_a_login_url()
    {
        var form = File.ReadAllText(RepoFile(Path.Combine(
            "src", "Gateways", "RaceDay.RfidGateway.WinForms", "OrganizerMainForm.cs")));
        var layout = File.ReadAllText(RepoFile(Path.Combine(
            "src", "Gateways", "RaceDay.RfidGateway.WinForms", "OrganizerMainForm.Layout.cs")));
        var dialog = File.ReadAllText(RepoFile(Path.Combine(
            "src", "Gateways", "RaceDay.RfidGateway.WinForms", "ConfigEditDialog.cs")));
        Assert.Contains("Kiểm tra RaceDay", form);
        Assert.Contains("Thiết lập PIN offline", form);
        Assert.DoesNotContain("URL đăng nhập", form + layout + dialog);
        Assert.DoesNotContain("_baseUrl", form);
        Assert.DoesNotContain("URL WebAPI", dialog);
        Assert.Contains("OrganizerBackend.BaseUrl", dialog);
        var declaration = File.ReadAllText(RepoFile(Path.Combine(
            "src", "Gateways", "RaceDay.RfidGateway", "Organizer", "OrganizerBackend.cs")));
        Assert.Contains("https://api.raceday.site", declaration);
    }

    private static OfflineTimingScope Scope(string baseUrl) =>
        new(baseUrl, OrganizerId, EventId, DistanceId, CheckpointId, ReaderId);

    private static OrganizerMainForm Form(
        OrganizerApiClient api,
        string prefs,
        string profileDir,
        string offline,
        RecordingHandler handler) =>
        new(api, prefs, profileDir, offline, handler)
        {
            ShowInTaskbar = false
        };

    private static void WriteProfile(string path, string baseUrl, string serviceKey, string host = "192.168.4.1", int port = 8899)
    {
        File.WriteAllText(path, $$"""
            {
              "Api": {
                "BaseUrl": "{{baseUrl}}",
                "ServiceKey": "{{serviceKey}}",
                "TimingReadsPath": "/api/v1/race-monitoring/timing-reads",
                "ReadRequestsPath": "/api/v1/race-monitoring/rfid/read-requests"
              },
              "Reader": {
                "ReaderId": "{{ReaderId}}",
                "Host": "{{host}}",
                "Port": {{port}},
                "PollIntervalMs": 1200,
                "RepeatSuppressSeconds": 15
              }
            }
            """);
    }

    private static void AssertOnlyOfficial(RecordingHandler handler)
    {
        Assert.All(handler.Captured, item =>
        {
            Assert.Equal("https", item.Uri.Scheme);
            Assert.Equal("api.raceday.site", item.Uri.Host);
            Assert.DoesNotContain("trycloudflare", item.Uri.AbsoluteUri, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(TunnelKey, item.Body);
            if (item.Headers.TryGetValue("X-Service-Key", out var keys))
            {
                Assert.DoesNotContain(TunnelKey, keys);
            }
        });
    }

    private static object? Invoke(OrganizerMainForm form, string name, params object?[] args)
    {
        var method = typeof(OrganizerMainForm).GetMethod(name, Hidden);
        Assert.NotNull(method);
        return method.Invoke(form, args);
    }

    private static async Task InvokeAsync(OrganizerMainForm form, string name)
    {
        var task = Assert.IsAssignableFrom<Task>(Invoke(form, name));
        await task;
    }

    private static object? Get(OrganizerMainForm form, string name) =>
        typeof(OrganizerMainForm).GetField(name, Hidden)!.GetValue(form);

    private static void Set<T>(OrganizerMainForm form, string name, Action<T> edit) where T : class
    {
        var value = Assert.IsAssignableFrom<T>(Get(form, name));
        edit(value);
    }

    private static async Task RunSta(Func<Task> action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var task = action();
                var started = Environment.TickCount64;
                while (!task.IsCompleted)
                {
                    if (Environment.TickCount64 - started > 20000)
                    {
                        throw new TimeoutException("Thao tác WinForms không xong sau 20 giây.");
                    }

                    Application.DoEvents();
                    Thread.Sleep(15);
                }

                task.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        if (error is not null)
        {
            ExceptionDispatchInfo.Capture(error).Throw();
        }
    }

    private static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException(relative);
    }

    private sealed class IdleReader : IYpd202Session
    {
        public Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new Ypd202InventoryResult([], "Confirmed"));

        public void Dispose()
        {
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Captured> Captured { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? ""
                : await request.Content.ReadAsStringAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToArray(),
                StringComparer.OrdinalIgnoreCase);
            var captured = new Captured(request.RequestUri!, body, headers);
            lock (Captured)
            {
                Captured.Add(captured);
            }

            if (!string.Equals(request.RequestUri?.Host, "api.raceday.site", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.BadGateway);
            }

            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/login", StringComparison.Ordinal))
            {
                return Json($$"""
                    {
                      "userId": "{{OrganizerId}}",
                      "fullName": "Organizer",
                      "username": "organizer",
                      "role": "Organizer",
                      "accessToken": "session-token",
                      "mustChangePassword": false
                    }
                    """);
            }

            if (path.Contains("timing-reads", StringComparison.Ordinal))
            {
                using var document = JsonDocument.Parse(body);
                var readId = document.RootElement.GetProperty("readId").GetGuid();
                return Json($$"""
                    {
                      "outcome": "Accepted",
                      "readId": "{{readId}}",
                      "scanId": "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                      "eventId": "{{EventId}}",
                      "checkpointId": "{{CheckpointId}}",
                      "registrationId": "00000000-0000-0000-0000-000000000000"
                    }
                    """);
            }

            if (path.Contains("/next", StringComparison.Ordinal))
            {
                return Json("""{"command":"hold","releaseTagIds":[]}""");
            }

            return Json(path.EndsWith("/health", StringComparison.Ordinal) ? "{}" : "[]");
        }

        private static HttpResponseMessage Json(string json) =>
            new(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
    }

    private sealed record Captured(Uri Uri, string Body, Dictionary<string, string[]> Headers);

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-official-" + Guid.NewGuid().ToString("N"));

        public TempFolder() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
