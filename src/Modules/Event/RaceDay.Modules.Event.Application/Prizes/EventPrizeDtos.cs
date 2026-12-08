using RaceDay.Modules.Event.Domain.Prizes;

namespace RaceDay.Modules.Event.Application.Prizes;

public sealed record EventPrizeTierDto(
    Guid Id,
    Guid EventId,
    Guid? DistanceId,
    string? DistanceName,
    string GenderGroup,
    int Rank,
    string Title,
    decimal CashAmount,
    string? ItemReward,
    string Currency,
    int SortOrder);

public sealed record EventPrizeTiersResponseDto(
    Guid EventId,
    decimal PlannedBudget,
    string Currency,
    IReadOnlyList<EventPrizeTierDto> Items);

public sealed record SavePrizeTierInput(
    Guid? DistanceId,
    string GenderGroup,
    int Rank,
    string Title,
    decimal CashAmount,
    string? ItemReward);

public sealed record EventPrizeSummaryDto(
    Guid EventId,
    string EventName,
    string Currency,
    decimal PlannedBudget,
    decimal AwardedTotal,
    decimal PaidTotal,
    decimal PendingPayTotal,
    int TierCount,
    int AwardCount,
    int BankSubmittedCount,
    int PaidCount,
    int ConfirmedCount);

public sealed record EventPrizeAwardDto(
    Guid Id,
    Guid EventId,
    string EventName,
    Guid DistanceId,
    Guid? PrizeTierId,
    Guid RegistrationId,
    Guid RunnerUserId,
    string RunnerName,
    string RunnerEmail,
    string? BibNumber,
    string DistanceName,
    string? Gender,
    int Rank,
    string PrizeTitle,
    decimal CashAmount,
    string? ItemReward,
    string Currency,
    string Status,
    string? BankName,
    string? BankAccountNumber,
    string? BankAccountHolder,
    string? BankNote,
    DateTime? BankSubmittedAtUtc,
    string? PaymentMethod,
    string? TransferReference,
    string? ReceiptUrl,
    string? PaidNote,
    DateTime? PaidAtUtc,
    DateTime? RunnerConfirmedAtUtc,
    string? RunnerConfirmNote,
    string? CancelReason,
    DateTime? CancelledAtUtc,
    DateTime AwardedAtUtc);

public sealed record OrganizerPrizeAwardsPagedDto(
    IReadOnlyList<EventPrizeAwardDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    EventPrizeSummaryDto Summary);

public sealed record RunnerPrizeAwardsPagedDto(
    IReadOnlyList<EventPrizeAwardDto> Items,
    int Page,
    int PageSize,
    int TotalCount,
    decimal TotalReceivedAmount,
    decimal PendingAmount,
    int TotalAwards,
    int PaidCount,
    int ConfirmedCount,
    int AwaitingBankCount,
    string Currency);

public sealed record SuggestedPrizeAwardDto(
    Guid? PrizeTierId,
    Guid DistanceId,
    string DistanceName,
    Guid RegistrationId,
    Guid RunnerUserId,
    string RunnerName,
    string RunnerEmail,
    string? BibNumber,
    string? Gender,
    int Rank,
    long? ResultSeconds,
    string PrizeTitle,
    decimal CashAmount,
    string? ItemReward,
    bool AlreadyAwarded);

public sealed record GrantPrizeAwardInput(
    Guid? PrizeTierId,
    Guid DistanceId,
    Guid RegistrationId,
    int Rank,
    string PrizeTitle,
    decimal CashAmount,
    string? ItemReward);

public static class PrizeMappings
{
    public static string ToApi(PrizeGenderGroup g) => g switch
    {
        PrizeGenderGroup.Male => "Male",
        PrizeGenderGroup.Female => "Female",
        _ => "All"
    };

    public static PrizeGenderGroup ParseGenderGroup(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "male" or "nam" or "m" => PrizeGenderGroup.Male,
        "female" or "nu" or "nữ" or "f" => PrizeGenderGroup.Female,
        _ => PrizeGenderGroup.All
    };

    public static string ToApi(PrizeAwardStatus s) => s switch
    {
        PrizeAwardStatus.Awarded => "awarded",
        PrizeAwardStatus.BankSubmitted => "bank_submitted",
        PrizeAwardStatus.Paid => "paid",
        PrizeAwardStatus.ConfirmedByRunner => "confirmed",
        PrizeAwardStatus.Cancelled => "cancelled",
        _ => s.ToString().ToLowerInvariant()
    };

    public static EventPrizeAwardDto ToDto(EventPrizeAward a, string eventName) => new(
        a.Id,
        a.EventId,
        eventName,
        a.DistanceId,
        a.PrizeTierId,
        a.RegistrationId,
        a.RunnerUserId,
        a.RunnerName,
        a.RunnerEmail,
        a.BibNumber,
        a.DistanceName,
        a.Gender,
        a.Rank,
        a.PrizeTitle,
        a.CashAmount,
        a.ItemReward,
        a.Currency,
        ToApi(a.Status),
        a.BankName,
        a.BankAccountNumber,
        a.BankAccountHolder,
        a.BankNote,
        a.BankSubmittedAtUtc,
        a.PaymentMethod,
        a.TransferReference,
        a.ReceiptUrl,
        a.PaidNote,
        a.PaidAtUtc,
        a.RunnerConfirmedAtUtc,
        a.RunnerConfirmNote,
        a.CancelReason,
        a.CancelledAtUtc,
        a.AwardedAtUtc);
}
