using RaceDay.Shared.Domain.Abstractions;

namespace RaceDay.Modules.RaceMonitoring.Domain.StaffMonitoring;

/// <summary>
/// Race-day notification for Race-staff / organizer (DNS, DNF, DQ, kit not received, broom wagon arrival).
/// View only. Names are snapshots; ids refer to Event with no cross-schema foreign keys.
/// </summary>
public sealed class OpsNotification : Entity
{
    public const int NameMaxLength = 200;
    public const int DetailMaxLength = 1000;

    public Guid EventId { get; private set; }
    public string EventName { get; private set; } = string.Empty;
    public string Type { get; private set; } = string.Empty;
    public Guid? RegistrationId { get; private set; }
    public string? BibNumber { get; private set; }
    public string? RunnerName { get; private set; }
    public string? DistanceName { get; private set; }
    public string? Detail { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private OpsNotification() { }

    public static OpsNotification Create(
        Guid eventId,
        string eventName,
        string type,
        Guid? registrationId,
        string? bibNumber,
        string? runnerName,
        string? distanceName,
        string? detail,
        DateTime occurredAtUtc,
        DateTime nowUtc) => new()
    {
        EventId = eventId,
        EventName = Clip(eventName, NameMaxLength) ?? string.Empty,
        Type = type,
        RegistrationId = registrationId,
        BibNumber = Clip(bibNumber, 30),
        RunnerName = Clip(runnerName, NameMaxLength),
        DistanceName = Clip(distanceName, NameMaxLength),
        Detail = Clip(detail, DetailMaxLength),
        OccurredAtUtc = DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc),
        CreatedAtUtc = nowUtc
    };

    private static string? Clip(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var text = value.Trim();
        return text.Length > max ? text[..max] : text;
    }
}
