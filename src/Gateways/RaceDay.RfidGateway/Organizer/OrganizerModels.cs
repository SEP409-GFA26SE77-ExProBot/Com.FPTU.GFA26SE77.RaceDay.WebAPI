namespace RaceDay.RfidGateway.Organizer;

public sealed record ApiCall<T>(bool Succeeded, T? Value, OrganizerFailure Failure)
{
    public static ApiCall<T> Ok(T? value) => new(true, value, OrganizerFailure.None);

    public static ApiCall<T> Fail(OrganizerFailure failure) => new(false, default, failure);
}

public sealed class LoginSession
{
    public Guid UserId { get; set; }
    public string? FullName { get; set; }
    public string? Username { get; set; }
    public string? Role { get; set; }
    public string? AccessToken { get; set; }
    public bool MustChangePassword { get; set; }

    public override string ToString() =>
        string.Join(" · ", new[] { FullName, Username, Role }.Where(item => !string.IsNullOrWhiteSpace(item)));
}

public sealed class OrganizerEventItem
{
    public Guid Id { get; set; }
    public string? Name { get; set; }
    public string? Date { get; set; }
    public string? Status { get; set; }
}

public sealed class OrganizerDistancePage
{
    public Guid EventId { get; set; }
    public List<OrganizerDistanceItem>? Distances { get; set; }
}

public sealed class OrganizerDistanceItem
{
    public Guid Id { get; set; }
    public string? Name { get; set; }
    public double DistanceKm { get; set; }
}

public sealed class RfidCheckpointItem
{
    public Guid CheckpointId { get; set; }
    public Guid EventId { get; set; }
    public Guid DistanceId { get; set; }
    public string? Name { get; set; }
    public string? Type { get; set; }
    public double Km { get; set; }
}

public sealed class RfidReaderItem
{
    public string? ReaderId { get; set; }
    public Guid EventId { get; set; }
    public Guid CheckpointId { get; set; }
    public string? Mode { get; set; }
    public Guid? DistanceId { get; set; }
    public string? Status { get; set; }
}

public sealed class RegistrationItem
{
    public Guid Id { get; set; }
    public Guid EventId { get; set; }
    public Guid DistanceId { get; set; }
    public string? Status { get; set; }
    public string? FullName { get; set; }
    public string? BibNumber { get; set; }
    public string? DistanceLabel { get; set; }
    public double? DistanceKm { get; set; }
    public DateTime? CheckedInAtUtc { get; set; }
}

public sealed class ServerAssignmentItem
{
    public Guid AssignmentId { get; set; }
    public Guid EventId { get; set; }
    public Guid RegistrationId { get; set; }
    public string? TagScheme { get; set; }
    public string? TagId { get; set; }
}

public sealed class IssuedPairingCode
{
    public string? ReaderId { get; set; }
    public string? PairingCode { get; set; }

    public override string ToString() => ReaderId ?? "";
}

public sealed class ReadRequestItem
{
    public Guid RequestId { get; set; }
    public Guid RegistrationId { get; set; }
    public string? ReaderId { get; set; }
    public string? Status { get; set; }
    public List<string>? TagIds { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
}

public sealed class AssignmentItem
{
    public Guid AssignmentId { get; set; }
    public string? TagId { get; set; }
    public bool Created { get; set; }
}

public sealed class SyncedAssignmentItem
{
    public Guid AssignmentId { get; set; }
    public Guid EventId { get; set; }
    public Guid RegistrationId { get; set; }
    public string? TagScheme { get; set; }
    public string? TagId { get; set; }
    public bool Created { get; set; }
}

public sealed class ReaderModeItem
{
    public string? ReaderId { get; set; }
    public string? Mode { get; set; }
}

public sealed class ReaderRevocationItem
{
    public string? ReaderId { get; set; }
    public string? Status { get; set; }
}

public sealed class TimelinePage
{
    public List<TimelineItem>? Items { get; set; }
    public int Total { get; set; }
}

public sealed class TimelineItem
{
    public Guid Id { get; set; }
    public long Sequence { get; set; }
    public string? BibNumber { get; set; }
    public Guid? CheckpointId { get; set; }
    public string? CheckpointName { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string? EventType { get; set; }
    public string? ScanMethod { get; set; }
}

public static class CheckpointLabels
{
    public static string Format(string? name, string? type, double km)
    {
        var title = string.IsNullOrWhiteSpace(name) ? "Checkpoint" : name.Trim();
        var kind = type switch
        {
            "Start" => "START",
            "Finish" => "FINISH",
            null or "" => null,
            _ => type
        };
        string? kmText = km > 0 ? $"{km:0.##} km" : null;
        return string.Join(" · ", new[] { title, kind, kmText }.Where(item => !string.IsNullOrWhiteSpace(item)));
    }

    public static string RegistryStatus(string? status) => status switch
    {
        "paired" => "Đã ghép",
        "pending" => "Chờ ghép",
        "revoked" => "Đã thu hồi",
        "configured" => "Cấu hình demo",
        null or "" => "—",
        _ => status
    };

    public static bool IsUsableReader(string? status) =>
        status is "paired" or "configured";
}
