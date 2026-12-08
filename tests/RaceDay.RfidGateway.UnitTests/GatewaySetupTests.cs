using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.UnitTests;

public class GatewaySetupTests
{
    private const string Secret = "phase1-secret-do-not-print";
    private const string FinishSecret = "finish-secret-do-not-print";
    private const string ReplacementSecret = "replacement-secret-do-not-print";

    [Fact]
    public void Parse_config_captures_the_path()
    {
        var arguments = GatewayArguments.Parse(["--config", "start.json"]);

        Assert.Equal("start.json", arguments.ConfigPath);
        Assert.False(arguments.Setup);
        Assert.Equal(GatewayArguments.Ypd202, arguments.Source);
    }

    [Fact]
    public void Parse_setup_flag()
    {
        var arguments = GatewayArguments.Parse(["--setup"]);

        Assert.True(arguments.Setup);
        Assert.Null(arguments.ConfigPath);
    }

    [Fact]
    public void Parse_setup_and_config_together()
    {
        var arguments = GatewayArguments.Parse(["--setup", "--config", "finish.json"]);

        Assert.True(arguments.Setup);
        Assert.Equal("finish.json", arguments.ConfigPath);
    }

    [Fact]
    public void Parse_keeps_source_tag_read_id_repeat_and_polls()
    {
        var readId = Guid.Parse("11111111-1111-4111-8111-111111111111");
        var arguments = GatewayArguments.Parse(
        [
            "--config", "finish.json",
            "--source", "test",
            "--tag", "e200470833106026a8490109",
            "--read-id", readId.ToString(),
            "--repeat", "2",
            "--polls", "4"
        ]);

        Assert.Equal("finish.json", arguments.ConfigPath);
        Assert.False(arguments.Setup);
        Assert.Equal(GatewayArguments.Test, arguments.Source);
        Assert.Equal(["e200470833106026a8490109"], arguments.Tags);
        Assert.Equal(readId, arguments.ReadId);
        Assert.Equal(2, arguments.Repeat);
        Assert.Equal(4, arguments.Polls);
    }

    [Fact]
    public void Parse_setup_does_not_require_a_test_tag()
    {
        var arguments = GatewayArguments.Parse(["--setup", "--source", "test"]);

        Assert.True(arguments.Setup);
        Assert.Equal(GatewayArguments.Test, arguments.Source);
        Assert.Empty(arguments.Tags);
    }

    [Fact]
    public void Parse_config_without_a_value_throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => GatewayArguments.Parse(["--config"]));

        Assert.Contains("--config", ex.Message);
    }

    [Fact]
    public void Parse_unknown_argument_still_throws()
    {
        var ex = Assert.Throws<ArgumentException>(() => GatewayArguments.Parse(["--source", "test", "--tag", "AABB", "--nope"]));

        Assert.Contains("không hỗ trợ", ex.Message);
    }

    [Fact]
    public void Usage_lists_new_and_existing_options()
    {
        var usage = GatewayArguments.Usage;

        Assert.Contains("--config", usage);
        Assert.Contains("--setup", usage);
        Assert.Contains("--help", usage);
        Assert.Contains("--source", usage);
        Assert.Contains("--tag", usage);
        Assert.Contains("--read-id", usage);
        Assert.Contains("--repeat", usage);
        Assert.Contains("--polls", usage);
    }

    [Fact]
    public async Task Setup_without_config_targets_start_and_cancel_leaves_no_file()
    {
        using var console = new ConsoleCapture("1\n8\n");
        WriteAppSettings(console.Dir.Path);

        var code = await GatewayApplication.RunAsync(["--setup"], console.Context);

        Assert.Equal(0, code);
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "start.json")));
        Assert.Contains("START", console.Output.ToString());
        Assert.Contains("ypd-202-start", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Help_prints_usage_and_does_not_open_the_wizard()
    {
        using var console = new ConsoleCapture("");

        var code = await GatewayApplication.RunAsync(["--help", "--setup"], console.Context);

        Assert.Equal(0, code);
        Assert.Contains("--config", console.Output.ToString());
        Assert.DoesNotContain("Wizard lưu cấu hình", console.Output.ToString());
        Assert.Empty(console.Runs);
    }

    [Fact]
    public void Non_guid_reader_id_is_accepted()
    {
        Assert.True(GatewayConfigRules.IsValidReaderId("ypd-202-start"));
        Assert.True(GatewayConfigRules.IsValidReaderId("ypd-202-192.168.1.1"));
        Assert.False(GatewayConfigRules.IsValidReaderId(""));
        Assert.False(GatewayConfigRules.IsValidReaderId("start gate"));
    }

    [Fact]
    public void Load_relative_path_beside_the_executable()
    {
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        WriteInstance(Path.Combine(exe.Path, "start.json"), "ypd-202-start", "10.0.0.10", 8899, Secret);

        var loaded = GatewayConfigLoader.Load("start.json", exe.Path, cwd.Path);

        Assert.Equal(Path.Combine(exe.Path, "start.json"), loaded.Path);
        Assert.Equal("ypd-202-start", loaded.Options.ReaderId);
        Assert.Equal("10.0.0.10", loaded.Options.Host);
    }

    [Fact]
    public void Load_relative_path_falls_back_to_the_working_directory()
    {
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        WriteInstance(Path.Combine(cwd.Path, "start.json"), "ypd-202-start", "10.0.0.11", 8899, Secret);

        var loaded = GatewayConfigLoader.Load("start.json", exe.Path, cwd.Path);

        Assert.Equal(Path.GetFullPath(Path.Combine(cwd.Path, "start.json")), loaded.Path);
        Assert.Equal("10.0.0.11", loaded.Options.Host);
    }

    [Fact]
    public void Load_absolute_path()
    {
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        using var other = new TempFolder();
        var path = Path.Combine(other.Path, "custom.json");
        WriteInstance(path, "ypd-202-custom", "10.8.8.8", 9000, Secret);

        var loaded = GatewayConfigLoader.Load(path, exe.Path, cwd.Path);

        Assert.Equal(Path.GetFullPath(path), loaded.Path);
        Assert.Equal("ypd-202-custom", loaded.Options.ReaderId);
        Assert.Equal(9000, loaded.Options.Port);
    }

    [Fact]
    public void Load_prefers_the_executable_directory_when_both_exist()
    {
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        WriteInstance(Path.Combine(exe.Path, "start.json"), "ypd-202-start", "10.0.0.10", 8899, Secret);
        WriteInstance(Path.Combine(cwd.Path, "start.json"), "ypd-202-other", "10.9.9.9", 8899, Secret);

        var loaded = GatewayConfigLoader.Load("start.json", exe.Path, cwd.Path);

        Assert.Equal("ypd-202-start", loaded.Options.ReaderId);
        Assert.Equal("10.0.0.10", loaded.Options.Host);
    }

    [Fact]
    public void Load_merges_the_instance_file_over_appsettings_without_dropping_other_settings()
    {
        using var dir = new TempFolder();
        WriteAppSettings(dir.Path, pollMs: 1500);
        File.WriteAllText(Path.Combine(dir.Path, "start.json"), """
            {
              "Reader": {
                "ReaderId": "ypd-202-start",
                "Host": "10.0.0.10"
              }
            }
            """);

        var loaded = GatewayConfigLoader.Load("start.json", dir.Path, dir.Path);

        Assert.Equal("ypd-202-start", loaded.Options.ReaderId);
        Assert.Equal("10.0.0.10", loaded.Options.Host);
        Assert.Equal(8899, loaded.Options.Port);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), loaded.Options.PollInterval);
        Assert.Equal(20, loaded.Options.RepeatSuppressSeconds);
        Assert.Equal(Secret, loaded.Options.ServiceKey);
        Assert.Equal("http://localhost:5080", loaded.Options.BaseUrl);
        Assert.Equal("/api/v1/race-monitoring/timing-reads", loaded.Options.TimingReadsPath);
        AssertNoSecret(string.Join(Environment.NewLine, loaded.DescribeStartup()));
    }

    [Fact]
    public void Load_missing_file_reports_the_path()
    {
        using var dir = new TempFolder();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            GatewayConfigLoader.Load("missing.json", dir.Path, dir.Path));

        Assert.Contains("Không tìm thấy", ex.Message);
        Assert.Contains("missing.json", ex.Message);
    }

    [Fact]
    public void Load_invalid_json_does_not_echo_the_secret()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "start.json");
        File.WriteAllText(path, $$"""{ "Api": { "ServiceKey": "{{Secret}}" """);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            GatewayConfigLoader.Load(path, dir.Path, dir.Path));

        Assert.Contains("không phải JSON hợp lệ", ex.Message);
        AssertNoSecret(ex.Message);
    }

    [Fact]
    public void Load_rejects_invalid_host_port_and_url_without_echoing_the_secret()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "start.json");
        File.WriteAllText(path, $$"""
            {
              "Api": { "BaseUrl": "ftp://reader", "ServiceKey": "{{Secret}}" },
              "Reader": { "ReaderId": "bad id", "Host": "not a host", "Port": 70000 }
            }
            """);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            GatewayConfigLoader.Load(path, dir.Path, dir.Path));

        Assert.Contains("Api:BaseUrl không hợp lệ", ex.Message);
        Assert.Contains("Reader:ReaderId không hợp lệ", ex.Message);
        Assert.Contains("Reader:Host không hợp lệ", ex.Message);
        Assert.Contains("Reader:Port phải từ 1 đến 65535", ex.Message);
        AssertNoSecret(ex.Message);
    }

    [Fact]
    public void Omitted_port_defaults_to_8899()
    {
        using var dir = new TempFolder();
        File.WriteAllText(Path.Combine(dir.Path, "start.json"), $$"""
            {
              "Api": { "BaseUrl": "http://localhost:5080", "ServiceKey": "{{Secret}}" },
              "Reader": { "ReaderId": "ypd-202-start", "Host": "10.0.0.10" }
            }
            """);

        var loaded = GatewayConfigLoader.Load("start.json", dir.Path, dir.Path);

        Assert.Equal(8899, loaded.Options.Port);
    }

    [Fact]
    public void Save_and_load_round_trip_keeps_unedited_fields()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "start.json");
        var document = GatewayConfigLoader.ReadObject(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret, pollMs: 1500));
        GatewayConfigLoader.SetString(document, "Reader", "Host", "10.1.2.3");
        GatewayConfigStore.Save(path, document);

        var loaded = GatewayConfigLoader.Load(path, dir.Path, dir.Path);

        Assert.Equal("10.1.2.3", loaded.Options.Host);
        Assert.Equal("ypd-202-start", loaded.Options.ReaderId);
        Assert.Equal(Secret, loaded.Options.ServiceKey);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), loaded.Options.PollInterval);
        Assert.Empty(Directory.GetFiles(dir.Path, ".start.json.*.tmp"));
        AssertNoSecret(string.Join(Environment.NewLine, loaded.DescribeStartup()));
    }

    [Fact]
    public void Failed_save_leaves_the_original_file_and_temp_files()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));
        var info = new FileInfo(path) { IsReadOnly = true };
        try
        {
            var document = GatewayConfigLoader.ReadObject(path);
            GatewayConfigLoader.SetString(document, "Reader", "Host", "10.9.9.9");
            var ex = Assert.ThrowsAny<Exception>(() => GatewayConfigStore.Save(path, document));
            AssertNoSecret(ex.Message);
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(dir.Path, ".start.json.*.tmp"));
        }
        finally
        {
            info.IsReadOnly = false;
        }
    }

    [Fact]
    public void Not_writable_message_suggests_a_user_folder()
    {
        var message = GatewayConfigStore.DescribeNotWritable(@"D:\Program Files\RaceDay\start.json");

        Assert.Contains("start.json", message);
        Assert.Contains(Path.Combine("RaceDay", "RfidGateway"), message);
        Assert.DoesNotContain("Administrator", message);
        AssertNoSecret(message);
    }

    [Fact]
    public async Task Cancel_does_not_overwrite_an_existing_file()
    {
        using var console = new ConsoleCapture("1\n10.9.9.9\n8\n");
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.1", 8899, Secret));

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains("giữ nguyên", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
        AssertNoSecret(console.Error.ToString());
    }

    [Fact]
    public async Task Cancel_does_not_create_a_new_file()
    {
        using var console = new ConsoleCapture("8\n");
        WriteAppSettings(console.Dir.Path);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "start.json")));
        Assert.Contains("ypd-202-start", console.Output.ToString());
        Assert.DoesNotContain("GUID", console.Output.ToString(), StringComparison.OrdinalIgnoreCase);
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Save_updates_fields_keeps_the_service_key_and_hides_it()
    {
        using var console = new ConsoleCapture("1\n10.0.0.50\n2\n9000\n3\nypd-202-start\n4\nhttp://127.0.0.1:5080\n5\n\n7\n");
        var path = Path.Combine(console.Dir.Path, "start.json");
        WriteInstance(path, "ypd-202-old", "10.0.0.1", 8899, Secret, pollMs: 1500);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        var loaded = GatewayConfigLoader.Load(path, console.Dir.Path, console.Dir.Path);
        Assert.Equal("10.0.0.50", loaded.Options.Host);
        Assert.Equal(9000, loaded.Options.Port);
        Assert.Equal("ypd-202-start", loaded.Options.ReaderId);
        Assert.Equal("http://127.0.0.1:5080", loaded.Options.BaseUrl);
        Assert.Equal(Secret, loaded.Options.ServiceKey);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), loaded.Options.PollInterval);
        Assert.Contains("(đã cấu hình)", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Replacing_the_service_key_does_not_print_either_value()
    {
        using var console = new ConsoleCapture($"5\n{ReplacementSecret}\n7\n");
        var path = Path.Combine(console.Dir.Path, "start.json");
        WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        var loaded = GatewayConfigLoader.Load(path, console.Dir.Path, console.Dir.Path);
        Assert.Equal(ReplacementSecret, loaded.Options.ServiceKey);
        AssertNoSecret(console.Output.ToString());
        Assert.DoesNotContain(ReplacementSecret, console.Output.ToString());
    }

    [Fact]
    public async Task Going_back_uses_the_later_value_only_after_save()
    {
        using var console = new ConsoleCapture("1\n10.9.9.9\n1\n10.8.8.8\n7\n");
        WriteAppSettings(console.Dir.Path);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "finish.json"], console.Context);

        Assert.Equal(0, code);
        var loaded = GatewayConfigLoader.Load("finish.json", console.Dir.Path, console.Dir.Path);
        Assert.Equal("10.8.8.8", loaded.Options.Host);
        Assert.Equal("ypd-202-finish", loaded.Options.ReaderId);
        Assert.Equal(Secret, loaded.Options.ServiceKey);
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Save_is_refused_until_the_host_is_present()
    {
        using var console = new ConsoleCapture("7\n8\n");
        WriteAppSettings(console.Dir.Path);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "start.json")));
        Assert.Contains("Thiếu cấu hình Reader:Host", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Declining_the_suggested_folder_keeps_the_existing_file()
    {
        using var console = new ConsoleCapture("7\nn\n", trySave: (_, _) => new UnauthorizedAccessException("denied"));
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(1, code);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains(Path.Combine("RaceDay", "RfidGateway"), console.Output.ToString());
        Assert.DoesNotContain("Administrator", console.Output.ToString());
        Assert.Contains("Chưa lưu", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Accepting_the_suggested_folder_saves_there()
    {
        var saved = new List<string>();
        using var console = new ConsoleCapture("7\ny\n", trySave: (path, _) =>
        {
            saved.Add(path);
            return saved.Count == 1 ? new UnauthorizedAccessException("denied") : null;
        });
        var path = Path.Combine(console.Dir.Path, "finish.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-finish", "10.0.0.20", 8899, Secret));

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "finish.json"], console.Context);

        Assert.Equal(0, code);
        Assert.Equal(2, saved.Count);
        Assert.EndsWith(Path.Combine("RfidGateway", "finish.json"), saved[1]);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains("--config", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Invalid_json_setup_does_not_overwrite_the_file()
    {
        using var console = new ConsoleCapture("7\n");
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = $$"""{ "Api": { "ServiceKey": "{{Secret}}" """;
        File.WriteAllText(path, original);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(2, code);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains("Không ghi đè", console.Error.ToString());
        AssertNoSecret(console.Output.ToString());
        AssertNoSecret(console.Error.ToString());
    }

    [Fact]
    public async Task Wizard_probe_reports_connected_and_does_not_save()
    {
        using var console = new ConsoleCapture("6\n8\n");
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.Equal([("10.0.0.10", 8899)], console.Probes);
        Assert.Contains("Connected", console.Output.ToString());
        Assert.Contains("Không chạy inventory", console.Output.ToString());
        Assert.Equal(original, File.ReadAllText(path));
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Wizard_does_not_probe_without_a_host()
    {
        using var console = new ConsoleCapture("6\n8\n");
        WriteAppSettings(console.Dir.Path);

        await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Empty(console.Probes);
        Assert.Contains("Host", console.Output.ToString());
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "start.json")));
    }

    [Fact]
    public void New_start_and_finish_drafts_are_isolated()
    {
        using var dir = new TempFolder();
        WriteAppSettings(dir.Path);

        var start = GatewayConfigLoader.CreateNewDraft(Path.Combine(dir.Path, "start.json"), dir.Path);
        var finish = GatewayConfigLoader.CreateNewDraft(Path.Combine(dir.Path, "finish.json"), dir.Path);

        Assert.Equal("ypd-202-start", GatewayConfigLoader.ReadString(start, "Reader", "ReaderId"));
        Assert.Equal("ypd-202-finish", GatewayConfigLoader.ReadString(finish, "Reader", "ReaderId"));
        Assert.Equal("", GatewayConfigLoader.ReadString(start, "Reader", "Host"));
        Assert.Equal("", GatewayConfigLoader.ReadString(finish, "Reader", "Host"));
        Assert.Equal(Secret, GatewayConfigLoader.ReadString(start, "Api", "ServiceKey"));
        Assert.Equal(Secret, GatewayConfigLoader.ReadString(finish, "Api", "ServiceKey"));
        Assert.NotSame(start, finish);
    }

    [Fact]
    public void Two_instance_files_stay_isolated()
    {
        using var dir = new TempFolder();
        WriteAppSettings(dir.Path, pollMs: 1500);
        WriteInstance(Path.Combine(dir.Path, "start.json"), "ypd-202-start", "10.0.0.10", 8899, Secret);
        WriteInstance(Path.Combine(dir.Path, "finish.json"), "ypd-202-finish", "10.0.0.20", 9001, FinishSecret);

        var start = GatewayConfigLoader.Load("start.json", dir.Path, dir.Path);
        var finish = GatewayConfigLoader.Load("finish.json", dir.Path, dir.Path);
        GatewayConfigLoader.SetString(start.Document, "Reader", "ReaderId", "changed");

        var startAgain = GatewayConfigLoader.Load("start.json", dir.Path, dir.Path);

        Assert.Equal("ypd-202-start", startAgain.Options.ReaderId);
        Assert.Equal("10.0.0.10", startAgain.Options.Host);
        Assert.Equal(8899, startAgain.Options.Port);
        Assert.Equal(Secret, startAgain.Options.ServiceKey);
        Assert.Equal("ypd-202-finish", finish.Options.ReaderId);
        Assert.Equal("10.0.0.20", finish.Options.Host);
        Assert.Equal(9001, finish.Options.Port);
        Assert.Equal(FinishSecret, finish.Options.ServiceKey);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), start.Options.PollInterval);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), finish.Options.PollInterval);
        AssertNoSecret(string.Join(Environment.NewLine, start.DescribeStartup()));
        Assert.DoesNotContain(FinishSecret, string.Join(Environment.NewLine, finish.DescribeStartup()));
    }

    [Fact]
    public async Task Duplicate_reader_id_warns_and_still_runs()
    {
        using var console = new ConsoleCapture("");
        WriteAppSettings(console.Dir.Path);
        WriteInstance(Path.Combine(console.Dir.Path, "start.json"), "ypd-202-shared", "10.0.0.10", 8899, Secret);
        WriteInstance(Path.Combine(console.Dir.Path, "finish.json"), "ypd-202-shared", "10.0.0.20", 8899, FinishSecret);

        var code = await GatewayApplication.RunAsync(["--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.Equal("ypd-202-shared", Assert.Single(console.Runs).ReaderId);
        Assert.Contains("Cảnh báo", console.Error.ToString());
        Assert.Contains("finish.json", console.Error.ToString());
        Assert.Contains("ReaderId: ypd-202-shared", console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
        Assert.DoesNotContain(FinishSecret, console.Error.ToString());
    }

    [Fact]
    public async Task Config_selects_the_reader_id_for_each_instance()
    {
        using var console = new ConsoleCapture("");
        WriteAppSettings(console.Dir.Path, pollMs: 1500);
        WriteInstance(Path.Combine(console.Dir.Path, "start.json"), "ypd-202-start", "10.0.0.10", 8899, Secret);
        WriteInstance(Path.Combine(console.Dir.Path, "finish.json"), "ypd-202-finish", "10.0.0.20", 9001, FinishSecret);

        var startCode = await GatewayApplication.RunAsync(["--config", "start.json"], console.Context);
        var finishCode = await GatewayApplication.RunAsync(["--config", "finish.json"], console.Context);

        Assert.Equal(0, startCode);
        Assert.Equal(0, finishCode);
        Assert.Equal("ypd-202-start", console.Runs[0].ReaderId);
        Assert.Equal("10.0.0.10", console.Runs[0].Host);
        Assert.Equal(8899, console.Runs[0].Port);
        Assert.Equal(Secret, console.Runs[0].ServiceKey);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), console.Runs[0].PollInterval);
        Assert.Equal("ypd-202-finish", console.Runs[1].ReaderId);
        Assert.Equal("10.0.0.20", console.Runs[1].Host);
        Assert.Equal(9001, console.Runs[1].Port);
        Assert.Equal(FinishSecret, console.Runs[1].ServiceKey);
        Assert.Contains("ReaderId: ypd-202-start", console.Output.ToString());
        Assert.Contains("ReaderId: ypd-202-finish", console.Output.ToString());
        Assert.DoesNotContain("Cảnh báo", console.Error.ToString());
        AssertNoSecret(console.Output.ToString());
        Assert.DoesNotContain(FinishSecret, console.Output.ToString());
    }

    [Fact]
    public async Task Missing_config_does_not_start_the_gateway()
    {
        using var console = new ConsoleCapture("");

        var code = await GatewayApplication.RunAsync(["--config", "missing.json"], console.Context);

        Assert.Equal(2, code);
        Assert.Empty(console.Runs);
        Assert.Contains("Không tìm thấy", console.Error.ToString());
    }

    [Fact]
    public async Task Probe_disposes_the_connection_and_reports_connected()
    {
        var disposed = false;
        var result = await ReaderConnectionProbe.ProbeAsync(
            "10.0.0.10",
            8899,
            CancellationToken.None,
            (_, _, _) => Task.FromResult<IDisposable>(new DisposableAction(() => disposed = true)),
            TimeSpan.FromSeconds(1));

        Assert.True(result.Connected);
        Assert.StartsWith("Connected", result.Message);
        Assert.True(disposed);
    }

    [Fact]
    public async Task Probe_reports_failure()
    {
        var result = await ReaderConnectionProbe.ProbeAsync(
            "10.0.0.10",
            8899,
            CancellationToken.None,
            (_, _, _) => throw new IOException("connection refused"),
            TimeSpan.FromSeconds(1));

        Assert.False(result.Connected);
        Assert.StartsWith("Failed", result.Message);
        Assert.Contains("connection refused", result.Message);
    }

    [Fact]
    public async Task Probe_reports_timeout()
    {
        var result = await ReaderConnectionProbe.ProbeAsync(
            "10.0.0.10",
            8899,
            CancellationToken.None,
            async (_, _, token) =>
            {
                await Task.Delay(Timeout.Infinite, token);
                return new DisposableAction(() => { });
            },
            TimeSpan.FromMilliseconds(40));

        Assert.False(result.Connected);
        Assert.StartsWith("Failed", result.Message);
        Assert.Contains("Hết thời gian chờ", result.Message);
    }

    [Fact]
    public async Task Probe_uses_tcp_and_sends_no_inventory_bytes()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accept = listener.AcceptTcpClientAsync();

        var result = await ReaderConnectionProbe.ProbeAsync(IPAddress.Loopback.ToString(), port, CancellationToken.None);

        Assert.True(result.Connected);
        Assert.StartsWith("Connected", result.Message);
        using var server = await accept;
        using var stream = server.GetStream();
        var buffer = new byte[64];
        var received = new List<byte>();
        try
        {
            using var readLimit = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            var count = await stream.ReadAsync(buffer, readLimit.Token);
            if (count > 0)
            {
                received.AddRange(buffer.Take(count));
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
        }

        Assert.Empty(received);
        listener.Stop();
    }

    [Fact]
    public void Command_files_pin_config_next_to_the_shortcut_and_carry_no_secret()
    {
        var start = File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/Gateway-START.cmd"));
        var finish = File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/Gateway-FINISH.cmd"));

        Assert.Contains("%~dp0", start);
        Assert.Contains("--config", start);
        Assert.Contains("start.json", start);
        Assert.DoesNotContain("finish.json", start);
        Assert.Contains("%~dp0", finish);
        Assert.Contains("--config", finish);
        Assert.Contains("finish.json", finish);
        Assert.DoesNotContain("ServiceKey", start, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ServiceKey", finish, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dev-rfid-gateway-key", start);
        Assert.DoesNotContain("dev-rfid-gateway-key", finish);
    }

    [Fact]
    public void Example_files_use_distinct_reader_ids_and_a_blank_service_key()
    {
        var start = JsonDocument.Parse(File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/start.json.example")));
        var finish = JsonDocument.Parse(File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/finish.json.example")));

        Assert.Equal("ypd-202-start", start.RootElement.GetProperty("Reader").GetProperty("ReaderId").GetString());
        Assert.Equal("ypd-202-finish", finish.RootElement.GetProperty("Reader").GetProperty("ReaderId").GetString());
        Assert.Equal(8899, start.RootElement.GetProperty("Reader").GetProperty("Port").GetInt32());
        Assert.Equal(8899, finish.RootElement.GetProperty("Reader").GetProperty("Port").GetInt32());
        Assert.NotEqual(
            start.RootElement.GetProperty("Reader").GetProperty("Host").GetString(),
            finish.RootElement.GetProperty("Reader").GetProperty("Host").GetString());
        Assert.Equal("", start.RootElement.GetProperty("Api").GetProperty("ServiceKey").GetString());
        Assert.Equal("", finish.RootElement.GetProperty("Api").GetProperty("ServiceKey").GetString());

        var checkpoint = JsonDocument.Parse(File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/checkpoint1.json.example")));
        Assert.Equal("ypd-202-checkpoint1", checkpoint.RootElement.GetProperty("Reader").GetProperty("ReaderId").GetString());
        Assert.Equal("", checkpoint.RootElement.GetProperty("Api").GetProperty("ServiceKey").GetString());
        Assert.NotEqual(
            start.RootElement.GetProperty("Reader").GetProperty("ReaderId").GetString(),
            checkpoint.RootElement.GetProperty("Reader").GetProperty("ReaderId").GetString());
    }

    [Fact]
    public void Checkpoint_command_file_matches_the_existing_shortcuts_and_has_no_secret()
    {
        var checkpoint = File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/Gateway-CHECKPOINT1.cmd"));
        var start = File.ReadAllText(RepoFile("src/Gateways/RaceDay.RfidGateway/Gateway-START.cmd"));

        Assert.Contains("%~dp0", checkpoint);
        Assert.Contains("--config", checkpoint);
        Assert.Contains("checkpoint1.json", checkpoint);
        Assert.Contains("--config", start);
        Assert.Contains("start.json", start);
        Assert.DoesNotContain("ServiceKey", checkpoint, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("dev-rfid-gateway-key", checkpoint);
    }

    [Fact]
    public void Pairing_base_url_accepts_https_and_loopback_http_only()
    {
        Assert.True(GatewayConfigRules.IsPairingBaseUrl("https://timing.example"));
        Assert.True(GatewayConfigRules.IsPairingBaseUrl("http://localhost:5080"));
        Assert.True(GatewayConfigRules.IsPairingBaseUrl("http://127.0.0.1:5080"));
        Assert.True(GatewayConfigRules.IsPairingBaseUrl("http://[::1]:5080"));
        Assert.False(GatewayConfigRules.IsPairingBaseUrl("http://10.0.0.8:5080"));
        Assert.False(GatewayConfigRules.IsPairingBaseUrl("ftp://localhost"));
    }

    [Fact]
    public async Task Setup_picker_keeps_start_and_adds_checkpoint1()
    {
        using var console = new ConsoleCapture("3\n8\n");
        WriteAppSettings(console.Dir.Path);

        var code = await GatewayApplication.RunAsync(["--setup"], console.Context);

        Assert.Equal(0, code);
        Assert.Contains("ypd-202-checkpoint1", console.Output.ToString());
        Assert.Contains("checkpoint1.json", console.Output.ToString());
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "checkpoint1.json")));
        Assert.False(File.Exists(Path.Combine(console.Dir.Path, "start.json")));
    }

    [Fact]
    public async Task Http_base_url_outside_loopback_is_rejected_before_redeem()
    {
        var called = false;
        using var console = new ConsoleCapture(
            "9\n8\n",
            redeem: (_, _, _) =>
            {
                called = true;
                return Task.FromResult(new GatewayPairingRedeemResult(false, null, null, "Không đổi được mã ghép."));
            });
        var path = Path.Combine(console.Dir.Path, "start.json");
        WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret);
        File.WriteAllText(path, File.ReadAllText(path).Replace("http://localhost:5080", "http://10.0.0.8:5080", StringComparison.Ordinal));
        var original = File.ReadAllText(path);

        var code = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.False(called);
        Assert.Contains("localhost", console.Output.ToString());
        Assert.Equal(original, File.ReadAllText(path));
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Redeem_writes_reader_and_key_without_printing_them()
    {
        const string code = "pairing-code-do-not-print";
        const string readerId = "rd-00112233445566778899aabbccddeeff";
        using var console = new ConsoleCapture(
            $"4\nhttps://timing.example\n9\n{code}\n",
            redeem: (_, presented, _) =>
            {
                Assert.Equal(code, presented);
                return Task.FromResult(new GatewayPairingRedeemResult(true, readerId, ReplacementSecret, null));
            });
        var path = Path.Combine(console.Dir.Path, "start.json");
        WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret);

        var exit = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);
        var saved = File.ReadAllText(path);
        var text = console.Output.ToString();

        Assert.Equal(0, exit);
        Assert.Contains(readerId, saved);
        Assert.Contains(ReplacementSecret, saved);
        Assert.Contains("https://timing.example", saved);
        Assert.DoesNotContain(code, text);
        Assert.DoesNotContain(ReplacementSecret, text);
        AssertNoSecret(text);
    }

    [Fact]
    public async Task Redeem_that_cannot_save_keeps_the_old_file_and_asks_for_a_new_code()
    {
        const string code = "pairing-code-do-not-print";
        const string readerId = "rd-00112233445566778899aabbccddeeff";
        var oldKeyStillValid = true;
        using var console = new ConsoleCapture(
            $"9\n{code}\nn\n",
            trySave: (_, _) => new IOException("disk full"),
            redeem: (_, presented, _) =>
            {
                Assert.Equal(code, presented);
                oldKeyStillValid = false;
                return Task.FromResult(new GatewayPairingRedeemResult(true, readerId, ReplacementSecret, null));
            });
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));

        var exit = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);
        var text = console.Output.ToString();

        Assert.Equal(1, exit);
        Assert.False(oldKeyStillValid);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains(readerId, text);
        Assert.Contains("cấp lại mã ghép", text);
        Assert.Contains("File cũ được giữ nguyên", text);
        Assert.DoesNotContain(code, text);
        Assert.DoesNotContain(ReplacementSecret, text);
        AssertNoSecret(text);
    }

    [Fact]
    public async Task Unwritable_config_is_rejected_before_redeem()
    {
        var called = false;
        using var console = new ConsoleCapture(
            "9\nn\n8\n",
            redeem: (_, _, _) =>
            {
                called = true;
                return Task.FromResult(new GatewayPairingRedeemResult(false, null, null, "Không đổi được mã ghép."));
            });
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));
        File.SetAttributes(path, FileAttributes.ReadOnly);

        var exit = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);
        var text = console.Output.ToString();

        Assert.Equal(0, exit);
        Assert.False(called);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains("Chưa đổi mã ghép vì không ghi được file cấu hình.", text);
        Assert.Contains("File cũ được giữ nguyên", text);
        Assert.DoesNotContain("Khóa trước đó không còn dùng được", text);
        AssertNoSecret(text);
    }

    [Fact]
    public async Task Failed_redeem_does_not_change_the_existing_file()
    {
        const string code = "pairing-code-do-not-print";
        using var console = new ConsoleCapture(
            $"9\n{code}\n8\n",
            redeem: (_, _, _) => Task.FromResult(new GatewayPairingRedeemResult(false, null, null, "Không đổi được mã ghép.")));
        var path = Path.Combine(console.Dir.Path, "start.json");
        var original = File.ReadAllText(WriteInstance(path, "ypd-202-start", "10.0.0.10", 8899, Secret));

        var exit = await GatewayApplication.RunAsync(["--setup", "--config", "start.json"], console.Context);

        Assert.Equal(0, exit);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Contains("Không đổi được mã ghép.", console.Output.ToString());
        Assert.DoesNotContain(code, console.Output.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    [Fact]
    public async Task Same_port_as_checkpoint1_warns_and_still_runs()
    {
        using var console = new ConsoleCapture("");
        WriteInstance(Path.Combine(console.Dir.Path, "start.json"), "ypd-202-start", "10.0.0.10", 8899, Secret);
        WriteInstance(Path.Combine(console.Dir.Path, "checkpoint1.json"), "ypd-202-checkpoint1", "10.0.0.10", 8899, FinishSecret);

        var code = await GatewayApplication.RunAsync(["--config", "start.json"], console.Context);

        Assert.Equal(0, code);
        Assert.Equal("ypd-202-start", Assert.Single(console.Runs).ReaderId);
        Assert.Contains("checkpoint1.json", console.Error.ToString());
        Assert.Contains("Cảnh báo", console.Error.ToString());
        Assert.DoesNotContain(FinishSecret, console.Error.ToString());
        AssertNoSecret(console.Output.ToString());
    }

    private static void AssertNoSecret(string text)
    {
        Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain(FinishSecret, text);
        Assert.DoesNotContain(ReplacementSecret, text);
    }

    private static void WriteAppSettings(string directory, int pollMs = 1200)
    {
        File.WriteAllText(Path.Combine(directory, "appsettings.json"), $$"""
            {
              "Api": {
                "BaseUrl": "http://localhost:5080",
                "ServiceKey": "{{Secret}}",
                "TimingReadsPath": "/api/v1/race-monitoring/timing-reads",
                "ReadRequestsPath": "/api/v1/race-monitoring/rfid/read-requests"
              },
              "Reader": {
                "ReaderId": "ypd-202-base",
                "Host": "10.0.0.1",
                "Port": 8899,
                "PollIntervalMs": {{pollMs}},
                "RepeatSuppressSeconds": 20
              }
            }
            """);
    }

    private static string WriteInstance(string path, string readerId, string host, int port, string serviceKey, int? pollMs = null)
    {
        var poll = pollMs is null ? "" : $"""
            ,
                "PollIntervalMs": {pollMs.Value}
            """;
        File.WriteAllText(path, $$"""
            {
              "Api": {
                "BaseUrl": "http://localhost:5080",
                "ServiceKey": "{{serviceKey}}"
              },
              "Reader": {
                "ReaderId": "{{readerId}}",
                "Host": "{{host}}",
                "Port": {{port}}{{poll}}
              }
            }
            """);
        return path;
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

    private sealed class ConsoleCapture : IDisposable
    {
        public TempFolder Dir { get; } = new();
        public StringWriter Output { get; } = new();
        public StringWriter Error { get; } = new();
        public List<(string Host, int Port)> Probes { get; } = [];
        public List<GatewayRuntimeOptions> Runs { get; } = [];
        public GatewayApplicationContext Context { get; }

        public ConsoleCapture(
            string input,
            Func<string, System.Text.Json.Nodes.JsonObject, Exception?>? trySave = null,
            Func<string, string, CancellationToken, Task<GatewayPairingRedeemResult>>? redeem = null)
        {
            Context = new GatewayApplicationContext
            {
                Input = new StringReader(input),
                Output = Output,
                Error = Error,
                BaseDirectory = Dir.Path,
                WorkingDirectory = Dir.Path,
                Probe = (host, port, _) =>
                {
                    Probes.Add((host, port));
                    return Task.FromResult(new ReaderProbeResult(true, $"Connected — đã kết nối TCP tới {host}:{port}."));
                },
                TrySave = trySave ?? GatewayConfigStore.TrySave,
                RedeemPairing = redeem ?? GatewayPairingClient.RedeemAsync,
                RunOverride = (options, _, _) =>
                {
                    Runs.Add(options);
                    return Task.FromResult(0);
                }
            };
        }

        public void Dispose() => Dir.Dispose();
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-gw-" + Guid.NewGuid().ToString("N"));

        public TempFolder() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            if (!Directory.Exists(Path))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(Path, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(Path, recursive: true);
        }
    }

    private sealed class DisposableAction(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }
}
