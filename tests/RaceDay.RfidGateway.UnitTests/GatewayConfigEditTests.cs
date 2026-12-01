using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Organizer;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.UnitTests;

public sealed class GatewayConfigEditTests
{
    private const string Secret = "paired-key-do-not-print";

    [Fact]
    public void Paired_file_changes_only_the_edited_fields()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        var original = """
            {
              "Api": {
                "BaseUrl": "https://old.example",
                "ServiceKey": "paired-key-do-not-print",
                "TimingReadsPath": "/custom/timing",
                "ReadRequestsPath": "/custom/reads",
                "ExtraApi": "keep-api"
              },
              "Reader": {
                "ReaderId": "rd-finish",
                "Host": "192.168.4.1",
                "Port": 8899,
                "PollIntervalMs": 1500,
                "RepeatSuppressSeconds": 20,
                "Note": "keep-note"
              },
              "Station": {
                "Name": "CP-2",
                "Active": true
              }
            }
            """;
        File.WriteAllText(path, original);
        var before = Flatten(JsonNode.Parse(original)!);

        var session = GatewayConfigEditor.Open(path);
        Assert.Equal("rd-finish", session.ReaderId);
        Assert.True(session.ServiceKeyConfigured);
        Assert.Equal("ServiceKey: đã cấu hình", GatewayConfigEditor.DescribeServiceKey(session.ServiceKeyConfigured));
        AssertNoSecret(session);

        var result = GatewayConfigEditor.TryApply(
            session,
            "https://tunnel.example/race",
            "10.8.8.8",
            "9000",
            urlChangeAccepted: true);

        Assert.Equal(GatewayConfigEditStatus.Saved, result.Status);
        Assert.Equal("https://tunnel.example/race", result.GatewayBaseUrl);
        AssertNoSecret(result.Message);
        var after = Flatten(JsonNode.Parse(File.ReadAllText(path))!);
        var changed = ChangedKeys(before, after);
        Assert.Equal(["Api.BaseUrl", "Reader.Host", "Reader.Port"], changed);
        Assert.Equal("https://tunnel.example/race", after["Api.BaseUrl"]);
        Assert.Equal("10.8.8.8", after["Reader.Host"]);
        Assert.Equal("9000", after["Reader.Port"]);
        Assert.Equal(Secret, after["Api.ServiceKey"]);
        Assert.Equal("rd-finish", after["Reader.ReaderId"]);
        Assert.Empty(Directory.GetFiles(dir.Path, ".finish.json.*.tmp"));
    }

    [Fact]
    public void Alternate_key_casing_is_kept_and_not_duplicated()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "cp.json");
        File.WriteAllText(path, """
            {
              "api": { "baseUrl": "https://old.example", "serviceKey": "paired-key-do-not-print" },
              "reader": { "readerId": "rd-cp", "host": "10.0.0.2", "port": 8899, "note": "keep-me" }
            }
            """);

        var session = GatewayConfigEditor.Open(path);
        var result = GatewayConfigEditor.TryApply(session, "https://new.example", "10.0.0.3", "8899", urlChangeAccepted: true);

        Assert.Equal(GatewayConfigEditStatus.Saved, result.Status);
        var document = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.Equal(["api", "reader"], document.Select(property => property.Key).ToArray());
        var api = document["api"]!.AsObject();
        Assert.Equal(["baseUrl", "serviceKey"], api.Select(property => property.Key).ToArray());
        Assert.Equal("https://new.example", api["baseUrl"]!.GetValue<string>());
        Assert.Equal(Secret, api["serviceKey"]!.GetValue<string>());
        var reader = document["reader"]!.AsObject();
        Assert.Equal(["readerId", "host", "port", "note"], reader.Select(property => property.Key).ToArray());
        Assert.Equal("rd-cp", reader["readerId"]!.GetValue<string>());
        Assert.Equal("keep-me", reader["note"]!.GetValue<string>());
        AssertNoSecret(result.Message);
    }

    [Fact]
    public async Task Edited_url_is_what_config_switch_loads_for_the_next_run()
    {
        using var profiles = new TempFolder();
        using var exe = new TempFolder();
        using var cwd = new TempFolder();
        File.WriteAllText(Path.Combine(exe.Path, "appsettings.json"), """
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
        File.WriteAllText(Path.Combine(cwd.Path, "finish.json"), """
            {
              "Api": { "BaseUrl": "https://decoy.example", "ServiceKey": "cwd-key" },
              "Reader": { "ReaderId": "from-cwd", "Host": "203.0.113.8" }
            }
            """);
        var path = Path.Combine(profiles.Path, "finish.json");
        File.WriteAllText(path, """
            {
              "Api": {
                "BaseUrl": "https://old.example",
                "ServiceKey": "paired-key-do-not-print",
                "TimingReadsPath": "/custom/timing"
              },
              "Reader": {
                "ReaderId": "rd-finish",
                "Host": "192.168.4.1",
                "Port": 8899,
                "PollIntervalMs": 1500
              },
              "Custom": "stay"
            }
            """);

        var session = GatewayConfigEditor.Open(path);
        var saved = GatewayConfigEditor.TryApply(
            session,
            "https://tunnel.example",
            "10.1.1.1",
            "9001",
            urlChangeAccepted: true);
        Assert.True(saved.Saved);

        GatewayRuntimeOptions? seen = null;
        var output = new StringWriter();
        var code = await GatewayApplication.RunAsync(
            ["--config", path],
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
        Assert.Equal("https://tunnel.example", seen!.BaseUrl);
        Assert.Equal("10.1.1.1", seen.Host);
        Assert.Equal(9001, seen.Port);
        Assert.Equal("rd-finish", seen.ReaderId);
        Assert.Equal(Secret, seen.ServiceKey);
        Assert.Equal("/custom/timing", seen.TimingReadsPath);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), seen.PollInterval);
        var text = output.ToString();
        Assert.Contains("https://tunnel.example", text);
        Assert.Contains("rd-finish", text);
        Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain("dev-rfid-gateway-key", text);
        Assert.DoesNotContain("from-cwd", text);
        Assert.DoesNotContain("https://decoy.example", text);
    }

    [Fact]
    public void Unpaired_file_keeps_empty_reader_id_and_service_key()
    {
        using var dir = new TempFolder();
        var created = OrganizerProfileFactory.TryCreate(dir.Path, "checkpoint-nuoc-3km");
        Assert.True(created.Created);
        var before = File.ReadAllText(created.Path!);
        Assert.Contains("\"ReaderId\": \"\"", before);
        Assert.Contains("\"ServiceKey\": \"\"", before);

        var session = GatewayConfigEditor.Open(created.Path!);
        Assert.Equal("", session.ReaderId);
        Assert.False(session.ServiceKeyConfigured);
        Assert.Equal("ServiceKey: chưa cấu hình", GatewayConfigEditor.DescribeServiceKey(false));

        var result = GatewayConfigEditor.TryApply(
            session,
            "https://tunnel.example",
            "192.168.4.20",
            "8899",
            urlChangeAccepted: true);

        Assert.True(result.Saved);
        var document = GatewayConfigLoader.ReadObject(created.Path!);
        Assert.Equal("", GatewayConfigLoader.ReadString(document, "Reader", "ReaderId"));
        Assert.Equal("", GatewayConfigLoader.ReadString(document, "Api", "ServiceKey"));
        Assert.Equal("https://tunnel.example", GatewayConfigLoader.ReadString(document, "Api", "BaseUrl"));
        Assert.Equal("192.168.4.20", GatewayConfigLoader.ReadString(document, "Reader", "Host"));
        Assert.Equal(8899, GatewayConfigLoader.ReadInt(document, "Reader", "Port"));
        Assert.Equal(1200, GatewayConfigLoader.ReadInt(document, "Reader", "PollIntervalMs"));
        Assert.Equal("/api/v1/race-monitoring/timing-reads", GatewayConfigLoader.ReadString(document, "Api", "TimingReadsPath"));
        var text = File.ReadAllText(created.Path!);
        Assert.Contains("\"ReaderId\": \"\"", text);
        Assert.Contains("\"ServiceKey\": \"\"", text);
        AssertNoSecret(result.Message);
    }

    [Fact]
    public void Cancel_invalid_url_and_unconfirmed_change_keep_the_file()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        var original = PairedJson();
        File.WriteAllBytes(path, System.Text.Encoding.UTF8.GetBytes(original));
        var session = GatewayConfigEditor.Open(path);

        var cancel = GatewayConfigEditor.TryApplyFromEntry(
            session,
            "https://tunnel.example",
            "10.0.0.8",
            "9000",
            cancelled: true,
            urlChangeAccepted: true,
            trySave: Bomb);
        var invalid = GatewayConfigEditor.TryApply(session, "ftp://reader", "10.0.0.8", "9000", urlChangeAccepted: true, trySave: Bomb);
        var badHost = GatewayConfigEditor.TryApply(session, "https://tunnel.example", "bad host", "9000", urlChangeAccepted: true, trySave: Bomb);
        var badPort = GatewayConfigEditor.TryApply(session, "https://tunnel.example", "10.0.0.8", "70000", urlChangeAccepted: true, trySave: Bomb);
        var unconfirmed = GatewayConfigEditor.TryApply(session, "https://tunnel.example", "10.0.0.8", "9000", urlChangeAccepted: false, trySave: Bomb);

        Assert.Equal(GatewayConfigEditStatus.Cancelled, cancel.Status);
        Assert.Contains("Đã hủy", cancel.Message);
        Assert.Equal(GatewayConfigEditStatus.Invalid, invalid.Status);
        Assert.Contains("Api:BaseUrl không hợp lệ", invalid.Message);
        Assert.Equal(GatewayConfigEditStatus.Invalid, badHost.Status);
        Assert.Contains("Reader:Host không hợp lệ", badHost.Message);
        Assert.Equal(GatewayConfigEditStatus.Invalid, badPort.Status);
        Assert.Contains("Reader:Port phải từ 1 đến 65535", badPort.Message);
        Assert.Equal(GatewayConfigEditStatus.NeedsConfirmation, unconfirmed.Status);
        Assert.Contains("cùng WebAPI và cùng database", unconfirmed.Message);
        Assert.Contains("không gửi ServiceKey", unconfirmed.Message);
        Assert.Contains("tạo cấu hình mới", unconfirmed.Message);
        Assert.Contains("https://old.example", unconfirmed.Message);
        Assert.Contains("https://tunnel.example", unconfirmed.Message);
        AssertNoSecret(cancel.Message);
        AssertNoSecret(invalid.Message);
        AssertNoSecret(unconfirmed.Message);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void Write_failure_keeps_the_original_bytes()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        var original = PairedJson();
        File.WriteAllText(path, original);
        var session = GatewayConfigEditor.Open(path);
        var info = new FileInfo(path) { IsReadOnly = true };
        try
        {
            var result = GatewayConfigEditor.TryApply(
                session,
                "https://tunnel.example",
                "10.9.9.9",
                "9000",
                urlChangeAccepted: true);

            Assert.Equal(GatewayConfigEditStatus.WriteFailed, result.Status);
            Assert.Contains("File cũ được giữ nguyên", result.Message);
            AssertNoSecret(result.Message);
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(dir.Path, ".finish.json.*.tmp"));
        }
        finally
        {
            info.IsReadOnly = false;
        }
    }

    [Fact]
    public void Injected_write_error_does_not_publish_the_service_key()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        var original = PairedJson();
        File.WriteAllText(path, original);
        var session = GatewayConfigEditor.Open(path);

        var result = GatewayConfigEditor.TryApply(
            session,
            "https://tunnel.example",
            "10.9.9.9",
            "9000",
            urlChangeAccepted: true,
            trySave: (_, _) => new IOException("disk full " + Secret));

        Assert.Equal(GatewayConfigEditStatus.WriteFailed, result.Status);
        Assert.Contains("File cũ được giữ nguyên", result.Message);
        AssertNoSecret(result.Message);
        Assert.Equal(original, File.ReadAllText(path));
    }

    [Fact]
    public void File_changed_while_the_dialog_is_open_must_be_reloaded()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        File.WriteAllText(path, PairedJson());
        var session = GatewayConfigEditor.Open(path);
        var external = PairedJson().Replace("https://old.example", "https://external.example", StringComparison.Ordinal);
        File.WriteAllText(path, external);
        var called = false;

        var result = GatewayConfigEditor.TryApply(
            session,
            "https://dialog.example",
            "10.2.2.2",
            "9000",
            urlChangeAccepted: true,
            trySave: (_, _) =>
            {
                called = true;
                return new IOException("should not save");
            });

        Assert.False(called);
        Assert.Equal(GatewayConfigEditStatus.Conflict, result.Status);
        Assert.Contains("tải lại", result.Message);
        AssertNoSecret(result.Message);
        Assert.Equal(external, File.ReadAllText(path));
        Assert.DoesNotContain("https://dialog.example", File.ReadAllText(path));
    }

    [Fact]
    public void Deleted_file_is_not_recreated()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        File.WriteAllText(path, PairedJson());
        var session = GatewayConfigEditor.Open(path);
        File.Delete(path);

        var result = GatewayConfigEditor.TryApply(
            session,
            "https://tunnel.example",
            "10.2.2.2",
            "9000",
            urlChangeAccepted: true,
            trySave: Bomb);

        Assert.Equal(GatewayConfigEditStatus.Conflict, result.Status);
        Assert.Contains("tải lại", result.Message);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Same_values_do_not_rewrite_the_file()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        var original = "{\n  \"Api\": { \"BaseUrl\": \"https://old.example\", \"ServiceKey\": \"paired-key-do-not-print\" },\n  \"Reader\": { \"ReaderId\": \"rd-finish\", \"Host\": \"192.168.4.1\", \"Port\": 8899 }\n}\n";
        File.WriteAllText(path, original);
        var session = GatewayConfigEditor.Open(path);

        var result = GatewayConfigEditor.TryApply(
            session,
            "  https://old.example  ",
            "192.168.4.1",
            "8899",
            urlChangeAccepted: false,
            trySave: Bomb);

        Assert.Equal(GatewayConfigEditStatus.Saved, result.Status);
        Assert.Contains("Không có thay đổi", result.Message);
        Assert.Equal(original, File.ReadAllText(path));
        Assert.Equal(
            "URL Gateway (lần chạy sau): https://old.example",
            GatewayConfigEditor.DescribeNextRunUrl(result.GatewayBaseUrl));
    }

    [Theory]
    [InlineData("https://kept.example", "https://login.example", "https://kept.example")]
    [InlineData("", "https://login.example", "https://login.example")]
    [InlineData("   ", " https://login.example ", "https://login.example")]
    [InlineData(null, "https://login.example", "https://login.example")]
    public void Endpoint_save_keeps_a_gateway_url_already_in_the_file(string? existing, string login, string expected)
    {
        Assert.Equal(expected, GatewayConfigEditor.ResolveEndpointSaveBaseUrl(existing, login));
    }

    [Fact]
    public void Open_rejects_invalid_json_without_changing_the_file()
    {
        using var dir = new TempFolder();
        var path = Path.Combine(dir.Path, "finish.json");
        File.WriteAllText(path, "{ not json");

        var ex = Assert.Throws<InvalidOperationException>(() => GatewayConfigEditor.Open(path));

        Assert.Contains("không phải JSON hợp lệ", ex.Message);
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    private static string PairedJson() => """
        {
          "Api": { "BaseUrl": "https://old.example", "ServiceKey": "paired-key-do-not-print" },
          "Reader": { "ReaderId": "rd-finish", "Host": "192.168.4.1", "Port": 8899 }
        }
        """;

    private static Exception Bomb(string path, JsonObject document) =>
        throw new InvalidOperationException("Không được ghi file: " + path);

    private static void AssertNoSecret(GatewayConfigEditSession session)
    {
        foreach (var property in session.GetType().GetProperties())
        {
            if (property.GetValue(session) is string text)
            {
                AssertNoSecret(text);
            }
        }
    }

    private static void AssertNoSecret(string? text)
    {
        Assert.DoesNotContain(Secret, text ?? "");
        Assert.DoesNotContain("dev-rfid-gateway-key", text ?? "");
    }

    private static Dictionary<string, string> Flatten(JsonNode node)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(node, "", map);
        return map;
    }

    private static void Walk(JsonNode? node, string path, Dictionary<string, string> map)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj)
                {
                    var child = path.Length == 0 ? property.Key : path + "." + property.Key;
                    Walk(property.Value, child, map);
                }

                return;
            case JsonValue value when value.TryGetValue<string>(out var text):
                map[path] = text;
                return;
            case JsonValue value:
                map[path] = value.ToJsonString();
                return;
            case null:
                map[path] = "null";
                return;
            default:
                map[path] = node.ToJsonString();
                return;
        }
    }

    private static string[] ChangedKeys(Dictionary<string, string> before, Dictionary<string, string> after)
    {
        var keys = before.Keys.Union(after.Keys, StringComparer.Ordinal).OrderBy(key => key, StringComparer.Ordinal);
        return keys.Where(key => !string.Equals(before.GetValueOrDefault(key), after.GetValueOrDefault(key), StringComparison.Ordinal)).ToArray();
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "raceday-edit-" + Guid.NewGuid().ToString("N"));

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
