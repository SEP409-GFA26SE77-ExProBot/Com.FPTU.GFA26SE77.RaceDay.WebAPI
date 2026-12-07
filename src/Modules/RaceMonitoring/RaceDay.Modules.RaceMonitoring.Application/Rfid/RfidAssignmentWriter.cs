using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

/// <summary>
/// Ghi một cặp EPC–đăng ký. Bước đọc trước khi insert chỉ trả lời nhanh.
/// Hai chỉ mục duy nhất trên (giải, EPC) và (giải, đăng ký) mới chặn hai máy cùng ghi.
/// Khi chỉ mục từ chối, đọc lại dòng đã commit và trả đúng cặp hoặc 409, không ghi đè.
/// </summary>
internal static class RfidAssignmentWriter
{
    public static async Task<RfidAssignmentDto> SaveAsync(
        IRfidTagAssignmentRepository assignments,
        IRaceMonitoringUnitOfWork unitOfWork,
        RfidGatewayOptions options,
        Guid eventId,
        Guid registrationId,
        string normalizedTag,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var byTag = await assignments.FindByTagAsync(
            eventId, RfidTagAssignment.EpcScheme, normalizedTag, cancellationToken);
        var byRegistration = await assignments.FindByRegistrationAsync(
            eventId, registrationId, cancellationToken);
        var existing = SamePair(byTag, byRegistration, registrationId, normalizedTag);
        if (existing is not null)
        {
            return ToDto(existing, created: false);
        }

        RejectConflict(byTag, byRegistration);
        RfidConfigAssignmentGuard.EnsureNoConflict(options, eventId, registrationId, normalizedTag);
        var created = RfidTagAssignment.Create(
            eventId,
            registrationId,
            normalizedTag,
            userId,
            DateTime.UtcNow);
        assignments.Add(created);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (RfidConflictException)
        {
            var savedTag = await assignments.FindByTagAsync(
                eventId, RfidTagAssignment.EpcScheme, normalizedTag, cancellationToken);
            var savedRegistration = await assignments.FindByRegistrationAsync(
                eventId, registrationId, cancellationToken);
            var saved = SamePair(savedTag, savedRegistration, registrationId, normalizedTag);
            if (saved is not null)
            {
                return ToDto(saved, created: false);
            }

            RejectConflict(savedTag, savedRegistration);
            throw new RfidConflictException("EPC hoặc đăng ký đã được gán trong giải này.");
        }

        return ToDto(created, created: true);
    }

    private static RfidTagAssignment? SamePair(
        RfidTagAssignment? byTag,
        RfidTagAssignment? byRegistration,
        Guid registrationId,
        string normalizedTag)
    {
        if (IsSamePair(byTag, registrationId, normalizedTag))
        {
            return byTag;
        }

        if (IsSamePair(byRegistration, registrationId, normalizedTag))
        {
            return byRegistration;
        }

        return null;
    }

    private static void RejectConflict(RfidTagAssignment? byTag, RfidTagAssignment? byRegistration)
    {
        if (byTag is not null)
        {
            throw new RfidConflictException("EPC đã được gán cho đăng ký khác trong giải này.");
        }

        if (byRegistration is not null)
        {
            throw new RfidConflictException("Đăng ký đã được gán một EPC khác trong giải này.");
        }
    }

    private static bool IsSamePair(RfidTagAssignment? row, Guid registrationId, string tagId) =>
        row is not null
        && row.RegistrationId == registrationId
        && string.Equals(row.TagId, tagId, StringComparison.OrdinalIgnoreCase);

    private static RfidAssignmentDto ToDto(RfidTagAssignment row, bool created) =>
        new(
            row.Id,
            row.EventId,
            row.RegistrationId,
            row.TagScheme,
            row.TagId,
            row.AssignedByUserId,
            row.AssignedAtUtc,
            created);
}
