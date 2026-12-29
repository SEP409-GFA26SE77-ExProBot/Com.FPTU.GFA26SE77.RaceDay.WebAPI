using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;

namespace RaceDay.Modules.Event.Application.Prizes;

/// <summary>
/// Xác định người trúng giải khi BTC công bố kết quả một cự ly: xếp hạng theo giới tính bằng
/// <see cref="LeaderboardRanking"/> (chip time, đồng hạng 1, 2, 2, 4) rồi ghép hạng với giải thưởng cùng
/// (cự ly, giới tính, hạng). Đồng hạng thì mỗi người nhận đủ giải của hạng đó.
/// </summary>
public static class PrizeAwarding
{
    private static readonly PrizeGender[] Genders = [PrizeGender.Male, PrizeGender.Female];

    public static IReadOnlyList<EventPrizeAward> Compute(
        Guid distanceId,
        IEnumerable<EventPrize> prizes,
        IEnumerable<EventRegistration> registrations,
        DateTime nowUtc)
    {
        var regs = registrations as IReadOnlyCollection<EventRegistration> ?? registrations.ToList();
        var distancePrizes = prizes.Where(p => p.DistanceId == distanceId).ToList();
        var awards = new List<EventPrizeAward>();

        foreach (var gender in Genders)
        {
            var byRank = distancePrizes.Where(p => p.Gender == gender).ToDictionary(p => p.Rank);
            if (byRank.Count == 0)
            {
                continue;
            }

            var lastRank = byRank.Keys.Max();
            foreach (var ranked in LeaderboardRanking.Rank(regs, distanceId, PrizeApi.ToLeaderboardGender(gender)))
            {
                if (ranked.Rank > lastRank)
                {
                    break;
                }

                if (byRank.TryGetValue(ranked.Rank, out var prize))
                {
                    // Vé nhóm: giải thuộc VĐV đã nhận vé, không phải người mua. Vé chưa ai nhận thì tạm ghi cho người mua.
                    var ownerId = ranked.Registration.RunnerUserId ?? ranked.Registration.UserId;
                    awards.Add(EventPrizeAward.Create(prize, ranked.Registration.Id, ownerId, nowUtc));
                }
            }
        }

        return awards;
    }
}
