using RaceDay.RfidGateway;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.UnitTests;

public sealed class OrganizerProfileTests
{
    [Fact]
    public void Create_cp2_then_rejects_same_name_with_different_case()
    {
        using var dir = new TempFolder();
        File.WriteAllText(Path.Combine(dir.Path, "current.json"), "keep-current");

        var created = OrganizerProfileFactory.TryCreate(dir.Path, "cp2");

        Assert.True(created.Created);
        Assert.Equal(Path.Combine(dir.Path, "cp2.json"), created.Path);
        var text = File.ReadAllText(created.Path!);
        Assert.Contains("\"ReaderId\": \"\"", text);
        Assert.Contains("\"ServiceKey\": \"\"", text);
        Assert.Equal("", GatewayConfigLoader.ReadString(GatewayConfigLoader.ReadObject(created.Path!), "Reader", "ReaderId"));
        Assert.Equal("", GatewayConfigLoader.ReadString(GatewayConfigLoader.ReadObject(created.Path!), "Api", "ServiceKey"));
        Assert.Equal("keep-current", File.ReadAllText(Path.Combine(dir.Path, "current.json")));

        var duplicate = OrganizerProfileFactory.TryCreate(dir.Path, "CP2.json");

        Assert.False(duplicate.Created);
        Assert.Null(duplicate.Path);
        Assert.Contains("Không ghi đè", duplicate.Message);
        Assert.Equal(text, File.ReadAllText(created.Path!));
        Assert.Equal("keep-current", File.ReadAllText(Path.Combine(dir.Path, "current.json")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("C:cp2")]
    [InlineData("cp2 ")]
    [InlineData("cp2.")]
    [InlineData("cp2.json ")]
    [InlineData("cp2.json.")]
    [InlineData("CON")]
    [InlineData("con.json")]
    [InlineData("NUL")]
    [InlineData("COM1")]
    [InlineData("lpt1.json")]
    [InlineData("PRN")]
    [InlineData("AUX")]
    [InlineData("organizer-ui")]
    [InlineData("Organizer-UI.json")]
    [InlineData("start")]
    [InlineData("START.json")]
    [InlineData("finish")]
    [InlineData("checkpoint1.json")]
    [InlineData("name?.json")]
    public void Invalid_or_reserved_names_do_not_create_a_file(string rawName)
    {
        using var dir = new TempFolder();
        File.WriteAllText(Path.Combine(dir.Path, "current.json"), "keep-current");

        var result = OrganizerProfileFactory.TryCreate(dir.Path, rawName);

        Assert.False(result.Created);
        Assert.Null(result.Path);
        Assert.Equal("keep-current", File.ReadAllText(Path.Combine(dir.Path, "current.json")));
        Assert.Single(Directory.EnumerateFiles(dir.Path));
    }

    [Fact]
    public void Cancel_keeps_the_current_file()
    {
        using var dir = new TempFolder();
        File.WriteAllText(Path.Combine(dir.Path, "current.json"), "keep-current");

        var result = OrganizerProfileFactory.TryCreateFromEntry(dir.Path, enteredName: null, cancelled: true);

        Assert.False(result.Created);
        Assert.Contains("Đã hủy", result.Message);
        Assert.Equal("keep-current", File.ReadAllText(Path.Combine(dir.Path, "current.json")));
        Assert.Single(Directory.EnumerateFiles(dir.Path));
    }

    [Fact]
    public void Final_write_refuses_overwrite_when_the_name_appears_after_validation()
    {
        using var dir = new TempFolder();
        File.WriteAllText(Path.Combine(dir.Path, "current.json"), "keep-current");

        var result = OrganizerProfileFactory.TryCreate(dir.Path, "cp2", path => File.WriteAllText(path, "raced-file"));

        Assert.False(result.Created);
        Assert.Contains("File đang chọn được giữ nguyên", result.Message);
        Assert.Equal("raced-file", File.ReadAllText(Path.Combine(dir.Path, "cp2.json")));
        Assert.Equal("keep-current", File.ReadAllText(Path.Combine(dir.Path, "current.json")));
    }

    [Fact]
    public void CreateExclusive_does_not_replace_an_existing_file()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "cp2.json");
        var first = GatewayPairingWorkflow.CreateUnpairedDraft();
        GatewayConfigStore.CreateExclusive(path, first);
        var original = File.ReadAllText(path);
        var other = GatewayPairingWorkflow.CreateUnpairedDraft();
        GatewayConfigLoader.SetString(other, "Reader", "ReaderId", "should-not-land");

        Assert.Throws<IOException>(() => GatewayConfigStore.CreateExclusive(path, other));
        Assert.Equal(original, File.ReadAllText(path));
        Assert.DoesNotContain("should-not-land", File.ReadAllText(path));
    }

    [Fact]
    public void New_file_does_not_inherit_demo_identity_when_merged()
    {
        using var profiles = new TempFolder();
        using var exe = new TempFolder();
        WriteDemoAppSettings(exe.Path);
        var created = OrganizerProfileFactory.TryCreate(profiles.Path, "checkpoint-nuoc-3km");
        Assert.True(created.Created);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            GatewayConfigLoader.Load(created.Path!, exe.Path, exe.Path));

        Assert.Contains("ServiceKey", ex.Message);
        Assert.Contains("ReaderId", ex.Message);
        Assert.DoesNotContain("dev-rfid-gateway-key", ex.Message);
        Assert.DoesNotContain("ypd-202-192.168.1.1", ex.Message);
        Assert.DoesNotContain("dev-rfid-gateway-key", File.ReadAllText(created.Path!));
        Assert.DoesNotContain("ypd-202-192.168.1.1", File.ReadAllText(created.Path!));
    }

    [Fact]
    public void Omitted_identity_still_inherits_appsettings_so_new_files_must_write_empty_strings()
    {
        using var dir = new TempFolder();
        WriteDemoAppSettings(dir.Path);
        var path = Path.Combine(dir.Path, "partial.json");
        File.WriteAllText(path, """
            {
              "Reader": { "Host": "10.1.1.1" }
            }
            """);

        var loaded = GatewayConfigLoader.Load(path, dir.Path, dir.Path);

        Assert.Equal("ypd-202-192.168.1.1", loaded.Options.ReaderId);
        Assert.Equal("dev-rfid-gateway-key", loaded.Options.ServiceKey);
    }

    [Fact]
    public async Task Paired_file_loads_through_absolute_config_from_another_directory()
    {
        using var profiles = new TempFolder();
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        WriteDemoAppSettings(exe.Path);
        File.WriteAllText(Path.Combine(cwd.Path, "cp2.json"), """
            {
              "Reader": { "ReaderId": "from-cwd", "Host": "203.0.113.8" },
              "Api": { "ServiceKey": "cwd-key" }
            }
            """);
        var created = OrganizerProfileFactory.TryCreate(profiles.Path, "cp2");
        var draft = GatewayConfigLoader.ReadObject(created.Path!);
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", "rd-cp2");
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", "paired-key-do-not-print");
        GatewayConfigLoader.SetString(draft, "Reader", "Host", "192.168.4.1");
        GatewayConfigStore.Save(created.Path!, draft);

        GatewayRuntimeOptions? seen = null;
        var output = new StringWriter();
        var code = await GatewayApplication.RunAsync(
            ["--config", created.Path!],
            new GatewayApplicationContext
            {
                Output = output,
                Error = new StringWriter(),
                BaseDirectory = exe.Path,
                WorkingDirectory = cwd.Path,
                RunOverride = (options, _, _) =>
                {
                    seen = options;
                    return Task.FromResult(0);
                }
            });

        Assert.Equal(0, code);
        Assert.NotNull(seen);
        Assert.Equal("rd-cp2", seen!.ReaderId);
        Assert.Equal("192.168.4.1", seen.Host);
        Assert.Equal("paired-key-do-not-print", seen.ServiceKey);
        Assert.Equal(8899, seen.Port);
        var text = output.ToString();
        Assert.Contains(created.Path!, text);
        Assert.Contains("rd-cp2", text);
        Assert.DoesNotContain("from-cwd", text);
        Assert.DoesNotContain("paired-key-do-not-print", text);
        Assert.DoesNotContain("dev-rfid-gateway-key", text);
        Assert.DoesNotContain("ypd-202-192.168.1.1", text);
    }

    [Fact]
    public void WinForms_appsettings_is_the_merge_baseline_not_the_working_directory()
    {
        var source = RepoFile(Path.Combine("src", "Gateways", "RaceDay.RfidGateway.WinForms", "appsettings.json"));
        var packaged = File.ReadAllText(source);
        Assert.Contains("\"ServiceKey\": \"\"", packaged);
        Assert.Contains("\"ReaderId\": \"\"", packaged);
        Assert.Contains("\"Port\": 8899", packaged);
        Assert.DoesNotContain("dev-rfid-gateway-key", packaged);
        Assert.DoesNotContain("ypd-202-192.168.1.1", packaged);

        var project = File.ReadAllText(RepoFile(Path.Combine(
            "src", "Gateways", "RaceDay.RfidGateway.WinForms", "RaceDay.RfidGateway.WinForms.csproj")));
        Assert.DoesNotContain("RaceDay.RfidGateway\\appsettings.json", project);
        Assert.Contains("ExcludeFromSingleFile", project);

        var profile = File.ReadAllText(RepoFile(Path.Combine(
            "src",
            "Gateways",
            "RaceDay.RfidGateway.WinForms",
            "Properties",
            "PublishProfiles",
            "WinForms-SingleFile.pubxml")));
        Assert.Contains("<RuntimeIdentifier>win-x64</RuntimeIdentifier>", profile);
        Assert.Contains("<SelfContained>true</SelfContained>", profile);
        Assert.Contains("<PublishSingleFile>true</PublishSingleFile>", profile);
        Assert.Contains("<IncludeNativeLibrariesForSelfExtract>true</IncludeNativeLibrariesForSelfExtract>", profile);
        Assert.Contains("<IncludeAllContentForSelfExtract>false</IncludeAllContentForSelfExtract>", profile);
        Assert.Contains("rfid-organizer-win-x64-singlefile", profile);

        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        File.Copy(source, Path.Combine(exe.Path, "appsettings.json"));
        File.WriteAllText(Path.Combine(cwd.Path, "appsettings.json"), """
            {
              "Api": {
                "BaseUrl": "http://decoy.invalid",
                "ServiceKey": "decoy-key",
                "TimingReadsPath": "/decoy",
                "ReadRequestsPath": "/decoy-read"
              },
              "Reader": {
                "ReaderId": "decoy-reader",
                "Host": "203.0.113.9",
                "Port": 1,
                "PollIntervalMs": 50,
                "RepeatSuppressSeconds": 99
              }
            }
            """);
        var userPath = Path.Combine(cwd.Path, "paired.json");
        File.WriteAllText(userPath, """
            {
              "Api": { "ServiceKey": "user-key" },
              "Reader": { "ReaderId": "rd-user", "Host": "10.8.8.8" }
            }
            """);

        var loaded = GatewayConfigLoader.Load(userPath, exe.Path, cwd.Path);

        Assert.Equal(Path.GetFullPath(userPath), loaded.Path);
        Assert.Equal("http://localhost:5080", loaded.Options.BaseUrl);
        Assert.Equal("user-key", loaded.Options.ServiceKey);
        Assert.Equal("rd-user", loaded.Options.ReaderId);
        Assert.Equal("10.8.8.8", loaded.Options.Host);
        Assert.Equal(8899, loaded.Options.Port);
        Assert.Equal(TimeSpan.FromMilliseconds(1200), loaded.Options.PollInterval);
        Assert.Equal(15, loaded.Options.RepeatSuppressSeconds);
        Assert.Equal("/api/v1/race-monitoring/timing-reads", loaded.Options.TimingReadsPath);
        Assert.DoesNotContain("decoy-key", string.Join('\n', loaded.DescribeStartup()));
    }

    [Fact]
    public void Example_name_gets_a_json_suffix_and_keeps_transport_defaults()
    {
        using var dir = new TempFolder();

        var created = OrganizerProfileFactory.TryCreate(dir.Path, "checkpoint-nuoc-3km");
        var document = GatewayConfigLoader.ReadObject(created.Path!);

        Assert.EndsWith("checkpoint-nuoc-3km.json", created.Path);
        Assert.Equal(8899, GatewayConfigLoader.ReadInt(document, "Reader", "Port"));
        Assert.Equal(1200, GatewayConfigLoader.ReadInt(document, "Reader", "PollIntervalMs"));
        Assert.Equal(15, GatewayConfigLoader.ReadInt(document, "Reader", "RepeatSuppressSeconds"));
        Assert.Equal("/api/v1/race-monitoring/timing-reads", GatewayConfigLoader.ReadString(document, "Api", "TimingReadsPath"));
        Assert.Equal("/api/v1/race-monitoring/rfid/read-requests", GatewayConfigLoader.ReadString(document, "Api", "ReadRequestsPath"));
    }

    private static void WriteDemoAppSettings(string directory)
    {
        File.WriteAllText(Path.Combine(directory, "appsettings.json"), """
            {
              "Api": {
                "BaseUrl": "http://localhost:5080",
                "ServiceKey": "dev-rfid-gateway-key",
                "TimingReadsPath": "/api/v1/race-monitoring/timing-reads",
                "ReadRequestsPath": "/api/v1/race-monitoring/rfid/read-requests"
              },
              "Reader": {
                "ReaderId": "ypd-202-192.168.1.1",
                "Host": "192.168.1.1",
                "Port": 8899,
                "PollIntervalMs": 1200,
                "RepeatSuppressSeconds": 15
              }
            }
            """);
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

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-profile-" + Guid.NewGuid().ToString("N"));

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
