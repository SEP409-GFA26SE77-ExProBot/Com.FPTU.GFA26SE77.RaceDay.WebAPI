using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Prizes;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Prizes;

/// <summary>Một hạng giải thưởng. gender = male | female.</summary>
public sealed record EventPrizeDto(
    Guid Id,
    Guid DistanceId,
    string Gender,
    int Rank,
    string Title,
    decimal Amount,
    string? Reward);

/// <summary>
/// Giải thưởng trên thẻ vé của chính VĐV. status = not_eligible | notified | paid | not_received | received.
/// Null khi cự ly chưa công bố kết quả.
/// </summary>
public sealed record RegistrationPrizeDto(
    string Status,
    Guid? AwardId = null,
    string? Title = null,
    int? Rank = null,
    string? Gender = null,
    decimal? Amount = null,
    string? Reward = null,
    string? BankName = null,
    string? BankAccountNumber = null,
    string? BankAccountHolder = null,
    DateTime? NotifiedAtUtc = null,
    DateTime? BankUpdatedAtUtc = null,
    DateTime? PaidAtUtc = null,
    DateTime? NotReceivedAtUtc = null,
    DateTime? ReceivedAtUtc = null,
    bool CanSubmitBankAccount = false,
    bool CanConfirmReceived = false,
    bool CanReportNotReceived = false) : IPrizeEvidenceLinks
{
    public string[] PaymentEvidenceLinks { get; init; } = [];
    public string[] ReceiptEvidenceLinks { get; init; } = [];
    public string[] DisputeEvidenceLinks { get; init; } = [];
}

public static class PrizeApi
{
    public const string Male = "male";
    public const string Female = "female";

    /// <summary>Không trúng giải ở cự ly đã công bố. Không lưu dòng nào, chỉ trả về API.</summary>
    public const string NotEligible = "not_eligible";

    public static string ToApi(PrizeGender gender) => gender == PrizeGender.Female ? Female : Male;

    public static PrizeGender ParseGender(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        Male => PrizeGender.Male,
        Female => PrizeGender.Female,
        _ => throw new DomainException("Giới tính của giải thưởng phải là male hoặc female.")
    };

    /// <summary>Giới tính dùng cho <c>LeaderboardRanking.Rank</c>.</summary>
    public static string ToLeaderboardGender(PrizeGender gender)
        => gender == PrizeGender.Female
            ? Registrations.LeaderboardRanking.Female
            : Registrations.LeaderboardRanking.Male;

    public static string ToApi(PrizeAwardStatus status) => status switch
    {
        PrizeAwardStatus.Paid => "paid",
        PrizeAwardStatus.NotReceived => "not_received",
        PrizeAwardStatus.Received => "received",
        _ => "notified"
    };

    public static EventPrizeDto ToDto(EventPrize p)
        => new(p.Id, p.DistanceId, ToApi(p.Gender), p.Rank, p.Title, p.Amount, p.Reward);

    public static RegistrationPrizeDto ToRunnerDto(EventPrizeAward a) => new(
        ToApi(a.Status),
        a.Id,
        a.Title,
        a.Rank,
        ToApi(a.Gender),
        a.Amount,
        a.Reward,
        a.BankName,
        a.BankAccountNumber,
        a.BankAccountHolder,
        a.NotifiedAtUtc,
        a.BankUpdatedAtUtc,
        a.PaidAtUtc,
        a.NotReceivedAtUtc,
        a.ReceivedAtUtc,
        CanSubmitBankAccount: a.CanSubmitBankAccount,
        CanConfirmReceived: a.Status == PrizeAwardStatus.Paid,
        CanReportNotReceived: a.Status == PrizeAwardStatus.Paid)
    {
        PaymentEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Payment),
        ReceiptEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Receipt),
        DisputeEvidenceLinks = PrizeEvidenceService.Links(a, PrizeEvidence.Dispute)
    };

    /// <summary>
    /// Trúng giải → trạng thái trao thưởng. Cự ly đã công bố mà không trúng → not_eligible (mọi đăng ký đã duyệt
    /// của cự ly, kể cả DNF/DQ/DNS). Chưa công bố → null.
    /// </summary>
    public static RegistrationPrizeDto? ForRegistration(
        EventRegistration registration, EventDistance? distance, EventPrizeAward? award)
    {
        if (award is not null && award.RegistrationId == registration.Id
            && award.RunnerUserId == registration.RunnerUserId && award.EventId == registration.EventId)
        {
            return ToRunnerDto(award);
        }

        return distance is { ResultsPublished: true }
               && registration.Status is (RegistrationStatus.Confirmed or RegistrationStatus.Finished)
            ? new RegistrationPrizeDto(NotEligible)
            : null;
    }
}
