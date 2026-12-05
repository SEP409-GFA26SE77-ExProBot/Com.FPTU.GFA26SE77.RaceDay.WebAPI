using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Prizes;

/// <summary>Giải thưởng chỉ xét theo giới tính (không có chung cuộc / nhóm tuổi).</summary>
public enum PrizeGender
{
    Male = 0,
    Female = 1
}

/// <summary>
/// Phần thưởng của một hạng (Top N) trong một cự ly và một giới tính. Mỗi (cự ly, giới tính, hạng) chỉ có một dòng.
/// Tên giải và cự ly lấy qua khóa ngoại EventId / DistanceId, không chép lại.
/// </summary>
public sealed class EventPrize : Entity
{
    public const int MaxRank = 100;
    public const int MaxTitleLength = 100;
    public const int MaxRewardLength = 500;
    /// <summary>10 tỷ VNĐ — chặn nhập nhầm số.</summary>
    public const decimal MaxAmount = 10_000_000_000m;

    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public PrizeGender Gender { get; private set; }
    public int Rank { get; private set; }
    /// <summary>Tên hạng hiển thị, mặc định "Top N"; BTC đổi được (vd "Vô địch").</summary>
    public string Title { get; private set; } = string.Empty;
    /// <summary>Tiền thưởng (VNĐ, số nguyên). 0 = chỉ có hiện vật, trao tại lễ bế mạc.</summary>
    public decimal Amount { get; private set; }
    /// <summary>Phần thưởng khác ngoài tiền (cúp, huy chương…).</summary>
    public string? Reward { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private EventPrize()
    {
    }

    public static string DefaultTitle(int rank) => $"Top {rank}";

    public static EventPrize Create(
        Guid eventId,
        Guid distanceId,
        PrizeGender gender,
        int rank,
        string? title,
        decimal amount,
        string? reward,
        DateTime nowUtc)
    {
        if (eventId == Guid.Empty || distanceId == Guid.Empty)
        {
            throw new DomainException("Giải hoặc cự ly của giải thưởng không hợp lệ.");
        }

        if (!Enum.IsDefined(gender))
        {
            throw new DomainException("Giới tính của giải thưởng chỉ được là Nam hoặc Nữ.");
        }

        if (rank is < 1 or > MaxRank)
        {
            throw new DomainException($"Hạng phải từ 1 đến {MaxRank}.");
        }

        var t = (title ?? string.Empty).Trim();
        if (t.Length == 0)
        {
            throw new DomainException($"Tên hạng Top {rank} không được để trống.");
        }

        if (t.Length > MaxTitleLength)
        {
            throw new DomainException($"Tên hạng tối đa {MaxTitleLength} ký tự.");
        }

        if (amount < 0 || amount > MaxAmount)
        {
            throw new DomainException("Số tiền thưởng không hợp lệ.");
        }

        if (amount != decimal.Truncate(amount))
        {
            throw new DomainException("Số tiền thưởng phải là số nguyên (VNĐ).");
        }

        var r = string.IsNullOrWhiteSpace(reward) ? null : reward.Trim();
        if (r is { Length: > MaxRewardLength })
        {
            throw new DomainException($"Phần thưởng tối đa {MaxRewardLength} ký tự.");
        }

        if (amount == 0 && r is null)
        {
            throw new DomainException($"«{t}» cần có số tiền hoặc phần thưởng.");
        }

        return new EventPrize
        {
            EventId = eventId,
            DistanceId = distanceId,
            Gender = gender,
            Rank = rank,
            Title = t,
            Amount = amount,
            Reward = r,
            CreatedAtUtc = nowUtc
        };
    }
}
