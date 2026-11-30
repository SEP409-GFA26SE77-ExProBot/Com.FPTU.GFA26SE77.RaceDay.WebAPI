using System.Text.Json;

namespace RaceDay.RfidGateway.Organizer;

/// <summary>URL, tên đăng nhập và đường dẫn file Gateway. Không lưu mật khẩu, token, mã ghép hay khóa.</summary>
public sealed class OrganizerUiPreferences
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string BaseUrl { get; set; } = "http://localhost:5080";

    public string Username { get; set; } = "";

    public string ConfigPath { get; set; } = "";

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RaceDay",
        "RfidGateway",
        "organizer-ui.json");

    public static string ProfileDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "RaceDay",
        "RfidGateway");

    public static readonly string[] StandardFiles = ["start.json", "finish.json", "checkpoint1.json"];

    public static OrganizerUiPreferences Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new OrganizerUiPreferences();
            }

            var loaded = JsonSerializer.Deserialize<OrganizerUiPreferences>(File.ReadAllText(path), Json);
            return loaded ?? new OrganizerUiPreferences();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new OrganizerUiPreferences();
        }
    }

    public void Save(string path)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var copy = new OrganizerUiPreferences
        {
            BaseUrl = BaseUrl.Trim(),
            Username = Username.Trim(),
            ConfigPath = ConfigPath.Trim()
        };
        File.WriteAllText(path, JsonSerializer.Serialize(copy, Json) + Environment.NewLine);
    }
}
