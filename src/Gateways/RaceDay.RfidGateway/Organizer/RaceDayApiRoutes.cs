namespace RaceDay.RfidGateway.Organizer;

public static class RaceDayApiRoutes
{
    public const string Login = "/api/v1/iam/auth/login";
    public const string MyEvents = "/api/v1/event/organizer/mine";
    public const string Health = "/api/v1/race-monitoring/health";
    public const string PairingCodes = "/api/v1/race-monitoring/rfid/readers/pairing-codes";
    public const string ReadRequests = "/api/v1/race-monitoring/rfid/read-requests";
    public const string Assignments = "/api/v1/race-monitoring/rfid/assignments";

    public static string Distances(Guid eventId) => $"/api/v1/event/organizer/{eventId:D}/distances";

    public static string Registrations(Guid eventId) => $"/api/v1/event/organizer/{eventId:D}/registrations";

    public static string Checkpoints(Guid eventId, Guid distanceId) =>
        $"/api/v1/race-monitoring/rfid/checkpoints?eventId={eventId:D}&distanceId={distanceId:D}";

    public static string Readers(Guid eventId) =>
        $"/api/v1/race-monitoring/rfid/readers?eventId={eventId:D}";

    public static string AssignmentsQuery(Guid eventId, Guid registrationId) =>
        $"{Assignments}?eventId={eventId:D}&registrationId={registrationId:D}";

    public static string Reissue(string readerId) =>
        $"/api/v1/race-monitoring/rfid/readers/{Uri.EscapeDataString(readerId)}/pairing-codes";

    public static string Revoke(string readerId) =>
        $"/api/v1/race-monitoring/rfid/readers/{Uri.EscapeDataString(readerId)}/revoke";

    public static string ReadRequest(Guid requestId) =>
        $"/api/v1/race-monitoring/rfid/read-requests/{requestId:D}";

    public static string CancelRead(Guid requestId) =>
        $"/api/v1/race-monitoring/rfid/read-requests/{requestId:D}/cancel";

    public static string CheckpointScan(string readerId) =>
        $"/api/v1/race-monitoring/rfid/readers/{Uri.EscapeDataString(readerId)}/checkpoint-scan";

    public static string Timeline(Guid eventId, string bibNumber, Guid? distanceId)
    {
        var path = $"/api/v1/race-monitoring/events/{eventId:D}/race-logs?bibNumber={Uri.EscapeDataString(bibNumber)}&page=1&pageSize=20";
        if (distanceId is Guid id && id != Guid.Empty)
        {
            path += $"&eventDistanceId={id:D}";
        }

        return path;
    }
}
