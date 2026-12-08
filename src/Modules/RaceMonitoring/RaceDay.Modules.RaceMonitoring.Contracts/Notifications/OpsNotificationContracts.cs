namespace RaceDay.Modules.RaceMonitoring.Contracts.Notifications;

/// <summary>
/// One race-day notification for Race-staff and the organizer (runner set to DNS/DNF/DQ, runner says the kit was not
/// received, broom wagon reached a checkpoint). Stored in race_monitoring.ops_notifications and pushed on the
/// notification stream. Names are snapshots.
/// </summary>
/// <param name="Type">One of <see cref="OpsNotificationTypes"/>.</param>
/// <param name="Detail">Reason / note shown under the title.</param>
public sealed record OpsNotificationInput(
    Guid EventId,
    string EventName,
    string Type,
    Guid? RegistrationId,
    string? BibNumber,
    string? RunnerName,
    string? DistanceName,
    string? Detail,
    DateTimeOffset OccurredAtUtc);

/// <summary>Event / Positioning → RaceMonitoring. Failures are logged by the caller and never fail the main action.</summary>
public interface IOpsNotificationSink
{
    Task RecordAsync(IReadOnlyCollection<OpsNotificationInput> items, CancellationToken cancellationToken = default);
}

public static class OpsNotificationTypes
{
    public const string KitNotReceived = "KitNotReceived";
    public const string RunnerDns = "RunnerDns";
    public const string RunnerDnf = "RunnerDnf";
    public const string RunnerDq = "RunnerDq";
    public const string BroomArrived = "BroomArrived";

    public static readonly IReadOnlyList<string> All = [KitNotReceived, RunnerDns, RunnerDnf, RunnerDq, BroomArrived];
}
