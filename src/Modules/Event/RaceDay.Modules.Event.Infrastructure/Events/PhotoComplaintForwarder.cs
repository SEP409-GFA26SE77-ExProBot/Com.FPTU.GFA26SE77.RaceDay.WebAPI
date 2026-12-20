using Microsoft.EntityFrameworkCore;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Complaints;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;

namespace RaceDay.Modules.Event.Infrastructure.Events;

/// <summary>
/// Tạo khiếu nại danh mục "photo" cho BTC khi VĐV khiếu nại ảnh. Cự ly lấy từ đăng ký của người gửi trong giải;
/// người gửi không có đăng ký (ảnh công khai) thì dùng cự ly đầu tiên của giải.
/// </summary>
public sealed class PhotoComplaintForwarder(EventDbContext db) : IPhotoComplaintForwarder
{
    public const string WrongTagTitle = "Khiếu nại ảnh: sai BIB / nhầm ảnh";
    public const string RemovalTitle = "Khiếu nại ảnh: yêu cầu gỡ ảnh";

    public async Task ForwardAsync(PhotoComplaintForward request, CancellationToken cancellationToken = default)
    {
        var registration = await db.Registrations.AsNoTracking()
            .Where(x => x.EventId == request.EventId
                && (x.RequiresTicketClaim ? x.ParticipantUserId == request.ReporterUserId && !x.TicketSuspended
                    : x.UserId == request.ReporterUserId && !x.IsProxy)
                && x.Status != RegistrationStatus.Cancelled
                && x.Status != RegistrationStatus.Rejected)
            .OrderByDescending(x => x.Status == RegistrationStatus.Confirmed || x.Status == RegistrationStatus.Finished)
            .Select(x => new { x.DistanceId, x.FullName, x.BibNumber })
            .FirstOrDefaultAsync(cancellationToken);

        var distanceId = registration?.DistanceId
            ?? await db.Distances.AsNoTracking()
                .Where(x => x.EventId == request.EventId)
                .OrderBy(x => x.DistanceKm)
                .Select(x => (Guid?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);
        if (distanceId is null)
        {
            return;
        }

        var removal = request.Kind == "removal";
        var bibs = request.PhotoBibs.Where(b => !string.IsNullOrWhiteSpace(b)).ToArray();
        var reporter = registration is null
            ? "Người dùng (chưa đăng ký giải)"
            : $"VĐV {registration.FullName}{(string.IsNullOrWhiteSpace(registration.BibNumber) ? string.Empty : $" (BIB {registration.BibNumber})")}";
        var content = string.Join('\n', new[]
        {
            $"{reporter} {(removal ? "yêu cầu gỡ ảnh" : "báo ảnh gắn sai BIB / nhầm ảnh")}.",
            $"Lý do: {request.Reason.Trim()}",
            bibs.Length == 0 ? "BIB trên ảnh: chưa gắn" : $"BIB trên ảnh: {string.Join(", ", bibs)}",
            "Photographer của giải xử lý ảnh; BTC theo dõi và phản hồi VĐV tại đây.",
            $"Mã ảnh: {request.PhotoId}",
            $"Mã khiếu nại ảnh: {request.DisputeId}"
        });

        var links = Uri.TryCreate(request.PhotoUrl, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
                ? new[] { uri.ToString() }
                : Array.Empty<string>();

        var complaint = EventComplaint.CreatePhotoComplaint(
            request.EventId,
            distanceId.Value,
            request.ReporterUserId,
            bibs.FirstOrDefault(),
            removal ? RemovalTitle : WrongTagTitle,
            content,
            links);

        db.Complaints.Add(complaint);
        await db.SaveChangesAsync(cancellationToken);
    }
}
