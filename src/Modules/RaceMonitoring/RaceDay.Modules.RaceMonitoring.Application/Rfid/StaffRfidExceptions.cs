namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public sealed class StaffRfidForbiddenException(string message, string code = "staff-forbidden") : Exception(message)
{
    public string Code { get; } = code;
}

public sealed class StaffSessionUnauthorizedException(string message) : Exception(message);

public sealed class StaffCheckpointUnavailableException(string message, Exception inner)
    : Exception(message, inner);
