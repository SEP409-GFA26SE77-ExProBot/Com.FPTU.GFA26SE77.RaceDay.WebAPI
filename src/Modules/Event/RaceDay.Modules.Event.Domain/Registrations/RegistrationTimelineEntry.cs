using RaceDay.Shared.Domain.Abstractions;

namespace RaceDay.Modules.Event.Domain.Registrations;

/// <summary>
/// One step a runner's registration reached (append-only). Written by <see cref="EventRegistration"/> methods and
/// saved by the Event DbContext together with the registration; never edited or deleted.
/// </summary>
public sealed class RegistrationTimelineEntry : Entity
{
    public const int NoteMaxLength = 1000;

    public Guid RegistrationId { get; private set; }
    public Guid EventId { get; private set; }
    /// <summary>One of <see cref="RegistrationTimelineSteps"/>.</summary>
    public string Step { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    /// <summary>Who did it; null for the runner's own actions done by the system or for automatic steps.</summary>
    public Guid? ActorUserId { get; private set; }
    public string? Note { get; private set; }

    private RegistrationTimelineEntry() { }

    internal static RegistrationTimelineEntry Create(
        Guid registrationId, Guid eventId, string step, DateTime occurredAtUtc, Guid? actorUserId, string? note)
    {
        var text = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (text?.Length > NoteMaxLength) text = text[..NoteMaxLength];
        return new RegistrationTimelineEntry
        {
            RegistrationId = registrationId,
            EventId = eventId,
            Step = step,
            OccurredAtUtc = occurredAtUtc.Kind == DateTimeKind.Utc
                ? occurredAtUtc
                : DateTime.SpecifyKind(occurredAtUtc, DateTimeKind.Utc),
            ActorUserId = actorUserId is { } id && id != Guid.Empty ? id : null,
            Note = text
        };
    }
}

public static class RegistrationTimelineSteps
{
    public const string Registered = "Registered";
    public const string Paid = "Paid";
    public const string Confirmed = "Confirmed";
    /// <summary>Runner pressed «Tôi muốn check-in»: the check-in QR exists from here on.</summary>
    public const string TicketActivated = "TicketActivated";
    public const string Rejected = "Rejected";
    public const string Cancelled = "Cancelled";
    /// <summary>Staff scanned the QR / looked up the CCCD at the kit desk.</summary>
    public const string CheckedIn = "CheckedIn";
    /// <summary>Staff confirmed the kit was handed over.</summary>
    public const string KitCollected = "KitCollected";
    /// <summary>Runner pressed «Chưa nhận kit» after staff confirmed the kit.</summary>
    public const string KitNotReceivedReported = "KitNotReceivedReported";
    public const string KitSupportResolved = "KitSupportResolved";
    /// <summary>Gun time reached: the runner joined the race (marker only, not used for timing).</summary>
    public const string Running = "Running";
    /// <summary>First read at a Start-type checkpoint (RFID mat or staff start scan); chip time starts here.</summary>
    public const string StartChip = "StartChip";
    public const string Finished = "Finished";
    public const string ResultRemoved = "ResultRemoved";
    public const string Dns = "DNS";
    public const string Dnf = "DNF";
    public const string Dq = "DQ";
}
