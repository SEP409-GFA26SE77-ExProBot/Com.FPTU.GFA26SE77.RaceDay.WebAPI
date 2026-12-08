using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway.Organizer;

public sealed class LocalAssignmentGate
{
    private readonly object _gate = new();
    private LocalAssignmentOrder? _current;

    public LocalAssignmentOrder? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Begin(Guid requestId, Guid registrationId, string readerId)
    {
        lock (_gate)
        {
            _current = new LocalAssignmentOrder(requestId, registrationId, readerId.Trim());
        }
    }

    public void End()
    {
        lock (_gate)
        {
            _current = null;
        }
    }
}

public sealed record OfflineAssignPick(
    Guid OrganizerId,
    Guid EventId,
    string EventName,
    Guid DistanceId,
    string DistanceName,
    Guid RegistrationId,
    string BibNumber,
    string FullName,
    string ProfilePath);
