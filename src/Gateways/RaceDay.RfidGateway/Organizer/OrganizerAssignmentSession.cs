using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.Organizer;

public enum AssignmentMode
{
    None,
    Offline,
    Online
}

/// <summary>Request đang mở bị bỏ khi đổi BIB, đổi đầu đọc hoặc Hủy. Online thì form hủy trên RaceDay.</summary>
public readonly record struct OpenAssignmentRequest(Guid RequestId, bool Online);

/// <summary>
/// Kết quả tạo yêu cầu online. Attachable sai thì không gắn request này vào phiên:
/// form hủy request trên server nếu server đã tạo, và không đổi BIB hay EPC đang hiện.
/// </summary>
public readonly record struct OnlineReadStart(ApiCall<ReadRequestItem> Created, bool Attachable)
{
    public Guid? RequestToCancel =>
        !Attachable
        && Created.Succeeded
        && Created.Value is { RequestId: var id }
        && id != Guid.Empty
            ? id
            : null;
}

/// <summary>
/// Một phiên gán. Chế độ đổi khi Organizer chọn danh sách offline hoặc chọn BIB online,
/// kể cả khi hai bên cùng registration. Nạp lại combo không gọi các hàm này.
/// </summary>
public sealed class OrganizerAssignmentSession
{
    public AssignmentMode Mode { get; private set; }
    public Guid RegistrationId { get; private set; }
    public string ReaderId { get; private set; } = "";
    public string BibNumber { get; private set; } = "";
    public Guid? RequestId { get; private set; }
    public bool Holding { get; private set; }
    public string? HeldEpc { get; private set; }
    public OfflineAssignPick? Offline { get; private set; }
    private int _generation;

    public bool HasReadTarget =>
        Mode != AssignmentMode.None
        && RegistrationId != Guid.Empty
        && !string.IsNullOrWhiteSpace(ReaderId);

    public OpenAssignmentRequest? ChooseOffline(OfflineAssignPick pick, string? readerId)
    {
        _generation++;
        var dropped = DropOpen();
        Offline = pick;
        Mode = AssignmentMode.Offline;
        RegistrationId = pick.RegistrationId;
        BibNumber = pick.BibNumber.Trim();
        ReaderId = readerId?.Trim() ?? "";
        return dropped;
    }

    public OpenAssignmentRequest? ChooseOnline(Guid registrationId, string? bibNumber, string? readerId)
    {
        var bib = bibNumber?.Trim() ?? "";
        var reader = readerId?.Trim() ?? "";
        if (Mode == AssignmentMode.Online
            && RegistrationId == registrationId
            && string.Equals(BibNumber, bib, StringComparison.Ordinal)
            && string.Equals(ReaderId, reader, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        _generation++;
        var dropped = DropOpen();
        Offline = null;
        Mode = AssignmentMode.Online;
        RegistrationId = registrationId;
        BibNumber = bib;
        ReaderId = reader;
        return dropped;
    }

    public OpenAssignmentRequest? SetReader(string? readerId)
    {
        var next = readerId?.Trim() ?? "";
        if (string.Equals(ReaderId, next, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        _generation++;
        var dropped = DropOpen();
        ReaderId = next;
        return dropped;
    }

    public Guid OpenLocalRead()
    {
        var id = Guid.NewGuid();
        RequestId = id;
        Holding = false;
        HeldEpc = null;
        return id;
    }

    public async Task<OnlineReadStart> BeginOnlineAsync(
        Func<Guid, string, CancellationToken, Task<ApiCall<ReadRequestItem>>> create,
        CancellationToken cancellationToken)
    {
        if (Mode != AssignmentMode.Online || RegistrationId == Guid.Empty || string.IsNullOrWhiteSpace(ReaderId))
        {
            return new OnlineReadStart(
                ApiCall<ReadRequestItem>.Fail(
                    new OrganizerFailure(OrganizerFailureKind.Other, "Chọn BIB và một đầu đọc đã ghép.")),
                Attachable: false);
        }

        var generation = _generation;
        var registration = RegistrationId;
        var reader = ReaderId;
        var created = await create(registration, reader, cancellationToken);
        var current = generation == _generation
            && Mode == AssignmentMode.Online
            && RegistrationId == registration
            && string.Equals(ReaderId, reader, StringComparison.OrdinalIgnoreCase);
        if (!current)
        {
            return new OnlineReadStart(created, Attachable: false);
        }

        if (created.Succeeded && created.Value is { RequestId: var id } && id != Guid.Empty)
        {
            AttachOnline(id);
        }

        return new OnlineReadStart(created, Attachable: true);
    }

    public void AttachOnline(Guid requestId)
    {
        RequestId = requestId;
        Holding = false;
        HeldEpc = null;
    }

    public bool Matches(AssignmentReadReport report)
    {
        if (RequestId is not Guid open || open == Guid.Empty || open != report.RequestId)
        {
            return false;
        }

        if (report.RegistrationId is Guid registration
            && registration != Guid.Empty
            && registration != RegistrationId)
        {
            return false;
        }

        return string.IsNullOrWhiteSpace(report.ReaderId)
            || string.Equals(report.ReaderId.Trim(), ReaderId, StringComparison.OrdinalIgnoreCase);
    }

    public void NoteHeld(string epc)
    {
        if (RequestId is null || string.IsNullOrWhiteSpace(epc))
        {
            return;
        }

        Holding = true;
        HeldEpc = epc.Trim();
    }

    public bool CanConfirm(ReadRequestItem? request) =>
        Holding
        && request is not null
        && RequestId == request.RequestId
        && request.RegistrationId == RegistrationId
        && ReaderEquals(request.ReaderId)
        && RfidReadRequestRules.CanConfirm(request.Status, request.TagIds);

    public string HeldLine() =>
        Holding && !string.IsNullOrWhiteSpace(HeldEpc) && !string.IsNullOrWhiteSpace(BibNumber)
            ? $"BIB {BibNumber} · EPC: {HeldEpc}"
            : "EPC: —";

    public OfflineAssignmentResult ConfirmOffline(OfflineAssignmentStore store, string? baseUrl, DateTime confirmedAtUtc)
    {
        if (Mode != AssignmentMode.Offline || Offline is not { } pick || !Holding || string.IsNullOrWhiteSpace(HeldEpc))
        {
            return new OfflineAssignmentResult(
                OfflineAssignmentOutcome.WriteFailed,
                null,
                "Chưa giữ được một EPC. Chưa lưu ánh xạ.");
        }

        var result = store.Confirm(
            baseUrl,
            pick.OrganizerId,
            pick.EventId,
            pick.DistanceId,
            pick.RegistrationId,
            pick.BibNumber,
            pick.FullName,
            HeldEpc,
            ReaderId,
            confirmedAtUtc);
        DropOpen();
        return result;
    }

    public async Task<ApiCall<AssignmentItem>?> ConfirmOnlineAsync(
        Func<Guid, string, CancellationToken, Task<ApiCall<AssignmentItem>>> confirm,
        CancellationToken cancellationToken)
    {
        if (Mode != AssignmentMode.Online
            || !Holding
            || RequestId is not Guid requestId
            || requestId == Guid.Empty
            || string.IsNullOrWhiteSpace(HeldEpc))
        {
            return null;
        }

        return await confirm(requestId, HeldEpc, cancellationToken);
    }

    public OpenAssignmentRequest? Cancel()
    {
        _generation++;
        return DropOpen();
    }

    private OpenAssignmentRequest? DropOpen()
    {
        Holding = false;
        HeldEpc = null;
        if (RequestId is not Guid id || id == Guid.Empty)
        {
            RequestId = null;
            return null;
        }

        var online = Mode == AssignmentMode.Online;
        RequestId = null;
        return new OpenAssignmentRequest(id, online);
    }

    private bool ReaderEquals(string? readerId) =>
        !string.IsNullOrWhiteSpace(ReaderId)
        && string.Equals(ReaderId, readerId?.Trim(), StringComparison.OrdinalIgnoreCase);
}
