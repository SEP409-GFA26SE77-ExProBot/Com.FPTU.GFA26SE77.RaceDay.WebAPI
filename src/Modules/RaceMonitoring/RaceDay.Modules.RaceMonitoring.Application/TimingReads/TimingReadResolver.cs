using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Application.TimingReads;

public interface ITimingReadResolver
{
    Task<TimingAssignment> ResolveAsync(
        string readerId,
        string tagScheme,
        string tagId,
        CancellationToken cancellationToken = default);
}

public sealed record TimingAssignment(Guid EventId, Guid CheckpointId, Guid RegistrationId);

/// <summary>
/// Dòng registry, kể cả Pending hoặc Revoked, không rơi xuống cấu hình. Chỉ Paired mới gắn giải và checkpoint.
/// Reader chỉ có trong RfidGateway:Readers vẫn đi đường demo. EPC có dòng DB thì dùng ngay; không có thì dùng Tags Phase 1.
/// </summary>
public sealed class TimingReadResolver(
    RfidGatewayOptions options,
    IRfidTagAssignmentRepository assignments,
    IRfidReaderRepository? readers = null) : ITimingReadResolver
{
    public async Task<TimingAssignment> ResolveAsync(
        string readerId,
        string tagScheme,
        string tagId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(readerId))
        {
            throw new DomainException("Mã đầu đọc không hợp lệ.");
        }

        var readerKey = readerId.Trim();
        var registry = readers is null
            ? null
            : await readers.FindByReaderIdAsync(readerKey, cancellationToken);
        Guid eventId;
        Guid checkpointId;
        if (registry is not null)
        {
            if (registry.Status != RfidReaderStatus.Paired
                || registry.EventId == Guid.Empty
                || registry.CheckpointId == Guid.Empty)
            {
                throw new DomainException(
                    registry.Status == RfidReaderStatus.Revoked
                        ? "Đầu đọc đã bị thu hồi."
                        : "Đầu đọc chưa được ghép.");
            }

            eventId = registry.EventId;
            checkpointId = registry.CheckpointId;
        }
        else
        {
            var configured = options.Readers
                .Where(reader => string.Equals(reader.ReaderId?.Trim(), readerKey, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (configured.Count != 1 || configured[0].EventId == Guid.Empty || configured[0].CheckpointId == Guid.Empty)
            {
                throw new DomainException(
                    configured.Count > 1
                        ? "Đầu đọc được gán nhiều hơn một checkpoint."
                        : "Đầu đọc chưa được gán checkpoint.");
            }

            eventId = configured[0].EventId;
            checkpointId = configured[0].CheckpointId;
        }

        var normalizedTag = TimingTagIdentity.Normalize(tagScheme, tagId);
        var stored = await assignments.FindByTagAsync(
            eventId,
            RfidTagAssignment.EpcScheme,
            normalizedTag,
            cancellationToken);
        if (stored is not null)
        {
            return new TimingAssignment(eventId, checkpointId, stored.RegistrationId);
        }

        var scheme = tagScheme.Trim();
        var tags = options.Tags
            .Where(tag => SameTag(tag, eventId, scheme, normalizedTag))
            .ToList();
        if (tags.Count != 1 || tags[0].RegistrationId == Guid.Empty)
        {
            throw new DomainException(
                tags.Count > 1
                    ? "Thẻ được gán nhiều hơn một đăng ký trong phạm vi giải này."
                    : "Thẻ chưa được gán cho vận động viên trong phạm vi giải này.");
        }

        return new TimingAssignment(eventId, checkpointId, tags[0].RegistrationId);
    }

    private static bool SameTag(RfidTagBinding tag, Guid eventId, string scheme, string normalizedTag)
    {
        if (tag.EventId != eventId
            || string.IsNullOrWhiteSpace(tag.TagScheme)
            || string.IsNullOrWhiteSpace(tag.TagId)
            || !tag.TagScheme.Trim().Equals(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            return TimingTagIdentity.Normalize(tag.TagScheme, tag.TagId) == normalizedTag;
        }
        catch (DomainException)
        {
            return false;
        }
    }
}

public static class TimingTagIdentity
{
    public static string Normalize(string? tagScheme, string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagScheme))
        {
            throw new DomainException("Hệ thẻ không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(tagId))
        {
            throw new DomainException("Mã thẻ không hợp lệ.");
        }

        var scheme = tagScheme.Trim();
        var value = tagId.Trim().Replace(" ", "", StringComparison.Ordinal).Replace(":", "", StringComparison.Ordinal);
        if (!scheme.Equals("EPC", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        var hex = value.ToUpperInvariant();
        if (hex.Length < 4 || hex.Length % 2 != 0 || hex.Any(character => !Uri.IsHexDigit(character)))
        {
            throw new DomainException("EPC không hợp lệ.");
        }

        return hex;
    }
}
