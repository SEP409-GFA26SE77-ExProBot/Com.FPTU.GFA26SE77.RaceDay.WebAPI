using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

/// <summary>Tên giải là duy nhất trên toàn hệ thống (không phân biệt hoa thường, bỏ khoảng trắng đầu/cuối).</summary>
public static class RaceEventNames
{
    public static string Normalize(string? name) => (name ?? string.Empty).Trim().ToLowerInvariant();

    public static string TakenMessage(string name) =>
        $"Tên giải «{name.Trim()}» đã được sử dụng. Vui lòng chọn tên khác.";

    public static async Task EnsureAvailableAsync(
        IRaceEventRepository events,
        string name,
        Guid? excludeEventId,
        CancellationToken cancellationToken)
    {
        if (await events.NameExistsAsync(name, excludeEventId, cancellationToken))
        {
            throw new DomainException(TakenMessage(name));
        }
    }

    /// <summary>
    /// Tên tạm cho giải nháp tạo tự động (gói): nếu trùng thì thêm hậu tố « (2)», « (3)»…
    /// BTC đổi tên thật ở Hồ sơ giải.
    /// </summary>
    public static async Task<string> MakeUniqueAsync(
        IRaceEventRepository events,
        string baseName,
        CancellationToken cancellationToken)
    {
        var trimmed = baseName.Trim();
        if (!await events.NameExistsAsync(trimmed, null, cancellationToken))
        {
            return trimmed;
        }

        for (var i = 2; i < 1000; i++)
        {
            var suffix = $" ({i})";
            var head = trimmed.Length + suffix.Length > 200 ? trimmed[..(200 - suffix.Length)].TrimEnd() : trimmed;
            var candidate = head + suffix;
            if (!await events.NameExistsAsync(candidate, null, cancellationToken))
            {
                return candidate;
            }
        }

        return $"{trimmed[..Math.Min(trimmed.Length, 160)]} ({Guid.NewGuid():N})";
    }
}
