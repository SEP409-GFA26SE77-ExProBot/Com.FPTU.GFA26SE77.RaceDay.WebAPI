using System.Text.Json;
using System.Text.Json.Serialization;

namespace RaceDay.RfidGateway.Organizer;

public static class OfflineBibPaths
{
    public const string FolderName = "offline";

    public static string Root(string? baseDirectory = null) =>
        Path.GetFullPath(Path.Combine(baseDirectory ?? AppContext.BaseDirectory, FolderName));
}

public sealed class OfflineBibRegistration
{
    public Guid RegistrationId { get; set; }

    [JsonConverter(typeof(JsonStringOnlyConverter))]
    public string BibNumber { get; set; } = "";

    public string FullName { get; set; } = "";

    public string Status { get; set; } = "";
}

public sealed record OfflineDownloadScope(
    string BaseUrl,
    Guid OrganizerId,
    Guid EventId,
    string EventName,
    string? EventDate,
    Guid DistanceId,
    string DistanceName);

public enum OfflineBibDownloadStatus
{
    Saved,
    Failed,
    Cancelled,
    NotWritable
}

public sealed record OfflineBibDownloadResult(
    OfflineBibDownloadStatus Status,
    OfflineDownloadScope Scope,
    int BibCount,
    DateTime? DownloadedAtUtc,
    bool AppliesToCurrentSelection,
    string Message,
    string? StoragePath,
    OrganizerFailureKind FailureKind);

public sealed record OfflineRosterSnapshot(
    Guid CommitId,
    Guid OrganizerId,
    Guid EventId,
    string EventName,
    string? EventDate,
    Guid DistanceId,
    string DistanceName,
    DateTime DownloadedAtUtc,
    IReadOnlyList<OfflineBibRegistration> Registrations);

public sealed record OfflineRosterOpen(bool Ok, string Message, OfflineRosterSnapshot? Roster);

public sealed record SavedDistanceEntry(
    Guid DistanceId,
    string Name,
    DateTime DownloadedAtUtc,
    IReadOnlyList<OfflineBibRegistration> Registrations)
{
    public int BibCount => Registrations.Count;
}

public sealed record SavedEventEntry(
    Guid OrganizerId,
    Guid EventId,
    string Name,
    string? Date,
    string Label,
    IReadOnlyList<SavedDistanceEntry> Distances);

public sealed record OfflineCatalogSnapshot(
    string Root,
    string? EnvironmentKey,
    string EnvironmentDirectory,
    string Message,
    IReadOnlyList<SavedEventEntry> Events,
    IReadOnlyList<string> UnreadablePaths);

public sealed class OfflineBibWriteException : IOException
{
    public OfflineBibWriteException(string storagePath, Exception inner)
        : base($"Không ghi được danh sách BIB vào '{storagePath}'. {inner.Message}", inner)
    {
        StoragePath = storagePath;
    }

    public string StoragePath { get; }
}

/// <summary>BIB giữ nguyên dạng chuỗi. Số JSON làm mất số 0 ở đầu nên không được nhận.</summary>
public sealed class JsonStringOnlyConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException("bibNumber phải là chuỗi.");
        }

        return reader.GetString() ?? "";
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
