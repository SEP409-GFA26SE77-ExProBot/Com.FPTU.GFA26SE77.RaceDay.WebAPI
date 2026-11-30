namespace RaceDay.Modules.RaceMonitoring.Contracts.StaffIncidents;

/// <param name="ZoneName">Labels of the zones the staff member is assigned to, for display.</param>
public sealed record StaffIncidentStaff(Guid EventId, Guid UserId, string Name, string Role, string? ZoneName);

public sealed record StaffIncidentPoint(double Latitude, double Longitude, double? AccuracyMeters);

/// <param name="IncidentType">One of <see cref="StaffIncidentTypes.All"/>.</param>
public sealed record StaffReportInput(
    StaffIncidentStaff Staff,
    string IncidentType,
    string Description,
    string? PhotoUrl,
    StaffIncidentPoint? Location,
    DateTimeOffset ReportedAtUtc);

/// <summary>
/// Positioning → race_monitoring.staff_incidents. Out-of-zone rows are written only when the zone state changes,
/// never per GPS sample.
/// </summary>
public interface IStaffIncidentSink
{
    /// <summary>Opens an out-of-zone row. No-op when this staff member already has one open for the event.</summary>
    Task RecordLeftZoneAsync(
        StaffIncidentStaff staff,
        StaffIncidentPoint location,
        DateTimeOffset leftAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>Closes the open out-of-zone row, if any.</summary>
    Task RecordReturnedAsync(
        Guid eventId,
        Guid userId,
        DateTimeOffset returnedAtUtc,
        CancellationToken cancellationToken = default);

    Task<StaffIncidentItem> RecordReportAsync(StaffReportInput report, CancellationToken cancellationToken = default);
}

/// <summary>Read side for the organizer's staff notification page. View only: there is no handling workflow.</summary>
public interface IStaffIncidentQuery
{
    /// <summary>
    /// Notification feed of one event, newest first. Each out-of-zone row gives a <see cref="StaffActivityTypes.LeftZone"/>
    /// entry and, once the staff member is back, a separate <see cref="StaffActivityTypes.ReturnedToZone"/> entry;
    /// each report gives a <see cref="StaffActivityTypes.Report"/> entry.
    /// </summary>
    Task<StaffActivityPage> ListActivityAsync(StaffActivityFilter filter, CancellationToken cancellationToken = default);
}

/// <param name="Group">Null for everything, else <see cref="StaffActivityGroups"/>.</param>
/// <param name="Search">Matches staff name, role, zone or description.</param>
public sealed record StaffActivityFilter(Guid EventId, string? Group, string? Search, int Page, int PageSize);

/// <summary>One notification: who (staff), did what (<see cref="Type"/>), when (<see cref="OccurredAtUtc"/>).</summary>
/// <param name="Id">Stable per notification: "{incidentId}:{type}".</param>
/// <param name="LeftZoneAtUtc">Zone entries only: when the staff member left the zone.</param>
/// <param name="ReturnedAtUtc">Zone entries only: when they came back; null while still outside.</param>
/// <param name="DnfCount">Broom entries only: runners set to DNF; null while the sweep is pending (grace period).</param>
/// <param name="Latitude">Where it happened. Null for <see cref="StaffActivityTypes.ReturnedToZone"/> (not recorded) and reports sent without GPS.</param>
public sealed record StaffActivityItem(
    string Id,
    Guid IncidentId,
    string Type,
    Guid UserId,
    string StaffName,
    string Role,
    string? ZoneName,
    string? IncidentType,
    string? Description,
    string? PhotoUrl,
    double? Latitude,
    double? Longitude,
    double? AccuracyMeters,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset? LeftZoneAtUtc,
    DateTimeOffset? ReturnedAtUtc,
    int? DnfCount = null,
    DateTimeOffset? DnfAppliedAtUtc = null);

/// <param name="ZoneCount">Left + returned notifications of the whole event.</param>
/// <param name="CurrentlyOutsideCount">Staff members still outside their zone.</param>
public sealed record StaffActivityPage(
    IReadOnlyList<StaffActivityItem> Items,
    int Total,
    int Page,
    int PageSize,
    int ZoneCount,
    int ReportCount,
    int CurrentlyOutsideCount,
    DateTimeOffset ServerNowUtc,
    int BroomCount = 0);

public static class StaffActivityTypes
{
    public const string LeftZone = "LeftZone";
    public const string ReturnedToZone = "ReturnedToZone";
    public const string Report = "Report";
    /// <summary>Xe chốt đoàn tới checkpoint (ZoneName = checkpoint, Description = BIB chuyển DNF).</summary>
    public const string BroomArrived = "BroomArrived";
}

public static class StaffActivityGroups
{
    public const string Zone = "Zone";
    public const string Report = "Report";
    public const string Broom = "Broom";
}

/// <summary>A report as stored, returned to the staff app right after <see cref="IStaffIncidentSink.RecordReportAsync"/>.</summary>
public sealed record StaffIncidentItem(
    Guid Id,
    string Kind,
    Guid UserId,
    string StaffName,
    string Role,
    string? ZoneName,
    string? IncidentType,
    string? Description,
    string? PhotoUrl,
    double? Latitude,
    double? Longitude,
    double? AccuracyMeters,
    DateTimeOffset OccurredAtUtc,
    DateTimeOffset? ReturnedAtUtc);

public static class StaffIncidentKinds
{
    public const string OutOfZone = "OutOfZone";
    public const string Report = "Report";
    public const string BroomCheckpoint = "BroomCheckpoint";
}

/// <summary>Report types staff can pick (names of RaceMonitoring's ContingencyIncidentType).</summary>
public static class StaffIncidentTypes
{
    public static readonly IReadOnlyList<string> All =
        ["Weather", "CourseHazard", "Medical", "Security", "Logistics", "Other"];
}

/// <summary>A broom wagon GPS sample within the radius of a map course checkpoint (Positioning → RaceMonitoring).</summary>
/// <param name="CourseCheckpointId">Map course checkpoint id (event checkpoint ExternalId).</param>
public sealed record BroomCheckpointProximity(
    StaffIncidentStaff Staff,
    Guid DistanceId,
    string CourseCheckpointId,
    StaffIncidentPoint Location,
    DateTimeOffset CapturedAtUtc);

/// <summary>
/// Records the first time a broom wagon reaches each checkpoint (notification on the organizer feed). Runners behind
/// it are set to DNF later by the cut-off monitor, after the grace period, so late RFID uploads land first.
/// </summary>
public interface IBroomWagonArrivalSink
{
    /// <returns>Checkpoint label when this sample recorded a new arrival; null when ignored or already recorded.</returns>
    Task<string?> RecordProximityAsync(BroomCheckpointProximity proximity, CancellationToken cancellationToken = default);
}
