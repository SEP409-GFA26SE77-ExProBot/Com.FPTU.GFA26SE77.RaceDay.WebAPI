namespace RaceDay.RfidGateway.Organizer;

public enum AssignmentRenewal
{
    None,
    Renew,
    Ignore
}

/// <summary>
/// Một lần bấm Đọc thẻ. Request RaceDay hết hạn sau 60 giây thì được thay bằng request mới
/// chỉ khi thao tác này vẫn đang chờ, đúng BIB và đầu đọc, và request cũ đã kết thúc.
/// EPC đã giữ không chuyển sang request khác. Hủy, dừng Gateway, đóng form hoặc đổi phiên thì kết thúc.
/// </summary>
public sealed class AssignmentWatch
{
    public bool Active { get; private set; }
    public bool Holding { get; private set; }
    public bool Renewing { get; private set; }
    public Guid EventId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public string ReaderId { get; private set; } = "";
    public Guid? RequestId { get; private set; }

    public void Begin(Guid eventId, Guid registrationId, string readerId, Guid requestId)
    {
        Active = true;
        Holding = false;
        Renewing = false;
        EventId = eventId;
        RegistrationId = registrationId;
        ReaderId = readerId.Trim();
        RequestId = requestId;
    }

    public void End()
    {
        Active = false;
        Holding = false;
        Renewing = false;
    }

    public void NoteHeld(Guid requestId)
    {
        if (Active && RequestId == requestId)
        {
            Holding = true;
        }
    }

    public bool TryBeginRenewal()
    {
        if (!Active || Holding || Renewing || RequestId is null)
        {
            return false;
        }

        Renewing = true;
        return true;
    }

    public void Replace(Guid requestId)
    {
        if (!Active || Holding)
        {
            return;
        }

        RequestId = requestId;
        Renewing = false;
    }

    public void FinishRenewalAttempt() => Renewing = false;

    public AssignmentRenewal Decide(
        ReadRequestItem? item,
        bool gatewayRunning,
        Guid selectedRegistrationId,
        string? selectedReaderId)
    {
        if (item is null || !Active)
        {
            return AssignmentRenewal.None;
        }

        if (RequestId is Guid current && item.RequestId != current)
        {
            return AssignmentRenewal.Ignore;
        }

        if (Holding || Renewing || !gatewayRunning)
        {
            return AssignmentRenewal.None;
        }

        if (!string.Equals(item.Status, "Expired", StringComparison.Ordinal))
        {
            return AssignmentRenewal.None;
        }

        return AssignmentSessionPolicy.SameSelection(
            RegistrationId,
            ReaderId,
            selectedRegistrationId,
            selectedReaderId)
            ? AssignmentRenewal.Renew
            : AssignmentRenewal.None;
    }
}
