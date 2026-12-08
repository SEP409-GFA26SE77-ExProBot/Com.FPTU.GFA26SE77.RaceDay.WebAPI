using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Prizes;

public enum PrizeGenderGroup
{
    All = 0,
    Male = 1,
    Female = 2
}

public enum PrizeAwardStatus
{
    Awarded = 0,
    BankSubmitted = 1,
    Paid = 2,
    ConfirmedByRunner = 3,
    Cancelled = 4
}

public static class PrizePaymentMethods
{
    public const string BankTransfer = "bank_transfer";
    public const string Cash = "cash";
    public const string InKind = "in_kind";

    public static string Normalize(string? raw)
    {
        var v = (raw ?? string.Empty).Trim().ToLowerInvariant();
        return v switch
        {
            "" or BankTransfer or "bank" => BankTransfer,
            Cash => Cash,
            InKind or "gift" => InKind,
            _ => throw new DomainException("Phương thức trao thưởng không hợp lệ (bank_transfer, cash hoặc in_kind).")
        };
    }
}

public sealed class EventPrizeTier : AggregateRoot
{
    public Guid EventId { get; private set; }
    public Guid? DistanceId { get; private set; }
    public PrizeGenderGroup GenderGroup { get; private set; } = PrizeGenderGroup.All;
    public int Rank { get; private set; } = 1;
    public string Title { get; private set; } = string.Empty;
    public decimal CashAmount { get; private set; }
    public string? ItemReward { get; private set; }
    public string Currency { get; private set; } = "VND";
    public int SortOrder { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private EventPrizeTier() { }

    public static EventPrizeTier Create(
        Guid eventId,
        Guid? distanceId,
        PrizeGenderGroup genderGroup,
        int rank,
        string title,
        decimal cashAmount,
        string? itemReward,
        int sortOrder,
        string currency = "VND")
    {
        if (eventId == Guid.Empty)
        {
            throw new DomainException("Giải đấu không hợp lệ.");
        }

        if (rank < 1 || rank > 100)
        {
            throw new DomainException("Hạng giải thưởng phải từ 1 đến 100.");
        }

        var cleanTitle = (title ?? string.Empty).Trim();
        if (cleanTitle.Length == 0 || cleanTitle.Length > 150)
        {
            throw new DomainException("Tên hạng mục giải thưởng phải từ 1 đến 150 ký tự.");
        }

        if (cashAmount < 0)
        {
            throw new DomainException("Số tiền thưởng không được âm.");
        }

        var cleanItem = string.IsNullOrWhiteSpace(itemReward) ? null : itemReward.Trim();
        if (cleanItem is { Length: > 300 })
        {
            throw new DomainException("Mô tả hiện vật tối đa 300 ký tự.");
        }

        if (cashAmount == 0 && cleanItem is null)
        {
            throw new DomainException("Cần nhập số tiền thưởng hoặc mô tả hiện vật.");
        }

        var now = DateTime.UtcNow;
        return new EventPrizeTier
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            DistanceId = distanceId,
            GenderGroup = genderGroup,
            Rank = rank,
            Title = cleanTitle,
            CashAmount = Math.Round(cashAmount, 0, MidpointRounding.AwayFromZero),
            ItemReward = cleanItem,
            Currency = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim().ToUpperInvariant(),
            SortOrder = sortOrder,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }
}

public sealed class EventPrizeAward : AggregateRoot
{
    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid? PrizeTierId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public Guid RunnerUserId { get; private set; }
    public string RunnerName { get; private set; } = string.Empty;
    public string RunnerEmail { get; private set; } = string.Empty;
    public string? BibNumber { get; private set; }
    public string DistanceName { get; private set; } = string.Empty;
    public string? Gender { get; private set; }
    public int Rank { get; private set; }
    public string PrizeTitle { get; private set; } = string.Empty;
    public decimal CashAmount { get; private set; }
    public string? ItemReward { get; private set; }
    public string Currency { get; private set; } = "VND";
    public PrizeAwardStatus Status { get; private set; } = PrizeAwardStatus.Awarded;

    // Runner-submitted payout account
    public string? BankName { get; private set; }
    public string? BankAccountNumber { get; private set; }
    public string? BankAccountHolder { get; private set; }
    public string? BankNote { get; private set; }
    public DateTime? BankSubmittedAtUtc { get; private set; }

    // Organizer offline payout confirmation
    public string? PaymentMethod { get; private set; }
    public string? TransferReference { get; private set; }
    public string? ReceiptUrl { get; private set; }
    public string? PaidNote { get; private set; }
    public DateTime? PaidAtUtc { get; private set; }
    public Guid? PaidByUserId { get; private set; }

    // Runner receipt confirmation
    public DateTime? RunnerConfirmedAtUtc { get; private set; }
    public string? RunnerConfirmNote { get; private set; }

    // Cancellation
    public string? CancelReason { get; private set; }
    public DateTime? CancelledAtUtc { get; private set; }

    public DateTime AwardedAtUtc { get; private set; }
    public Guid AwardedByUserId { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    private EventPrizeAward() { }

    public static EventPrizeAward Create(
        Guid eventId,
        Guid distanceId,
        Guid? prizeTierId,
        Guid registrationId,
        Guid runnerUserId,
        string runnerName,
        string runnerEmail,
        string? bibNumber,
        string distanceName,
        string? gender,
        int rank,
        string prizeTitle,
        decimal cashAmount,
        string? itemReward,
        Guid awardedByUserId,
        string currency = "VND")
    {
        if (eventId == Guid.Empty || distanceId == Guid.Empty || registrationId == Guid.Empty || runnerUserId == Guid.Empty)
        {
            throw new DomainException("Thông tin trao giải không hợp lệ.");
        }

        if (rank < 1 || rank > 100)
        {
            throw new DomainException("Hạng đạt giải không hợp lệ.");
        }

        var cleanTitle = (prizeTitle ?? string.Empty).Trim();
        if (cleanTitle.Length == 0 || cleanTitle.Length > 150)
        {
            throw new DomainException("Tên giải thưởng phải từ 1 đến 150 ký tự.");
        }

        if (cashAmount < 0)
        {
            throw new DomainException("Số tiền thưởng không được âm.");
        }

        var cleanItem = string.IsNullOrWhiteSpace(itemReward) ? null : itemReward.Trim();
        if (cashAmount == 0 && cleanItem is null)
        {
            throw new DomainException("Cần có số tiền thưởng hoặc hiện vật đi kèm.");
        }

        var now = DateTime.UtcNow;
        return new EventPrizeAward
        {
            Id = Guid.NewGuid(),
            EventId = eventId,
            DistanceId = distanceId,
            PrizeTierId = prizeTierId,
            RegistrationId = registrationId,
            RunnerUserId = runnerUserId,
            RunnerName = string.IsNullOrWhiteSpace(runnerName) ? "Vận động viên" : runnerName.Trim(),
            RunnerEmail = (runnerEmail ?? string.Empty).Trim(),
            BibNumber = string.IsNullOrWhiteSpace(bibNumber) ? null : bibNumber.Trim(),
            DistanceName = string.IsNullOrWhiteSpace(distanceName) ? "Cự ly" : distanceName.Trim(),
            Gender = string.IsNullOrWhiteSpace(gender) ? null : gender.Trim(),
            Rank = rank,
            PrizeTitle = cleanTitle,
            CashAmount = Math.Round(cashAmount, 0, MidpointRounding.AwayFromZero),
            ItemReward = cleanItem is { Length: > 300 } ? cleanItem[..300] : cleanItem,
            Currency = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim().ToUpperInvariant(),
            Status = PrizeAwardStatus.Awarded,
            AwardedAtUtc = now,
            AwardedByUserId = awardedByUserId,
            UpdatedAtUtc = now
        };
    }

    public void SubmitBankInfo(string bankName, string accountNumber, string accountHolder, string? note = null)
    {
        if (Status is PrizeAwardStatus.Paid or PrizeAwardStatus.ConfirmedByRunner or PrizeAwardStatus.Cancelled)
        {
            throw new DomainException("Chỉ có thể cập nhật tài khoản nhận thưởng trước khi giải thưởng được chi trả.");
        }

        var bank = (bankName ?? string.Empty).Trim();
        var acc = (accountNumber ?? string.Empty).Trim();
        var holder = (accountHolder ?? string.Empty).Trim();
        if (bank.Length == 0 || bank.Length > 120)
        {
            throw new DomainException("Vui lòng nhập tên ngân hàng hợp lệ.");
        }

        if (acc.Length == 0 || acc.Length > 40)
        {
            throw new DomainException("Vui lòng nhập số tài khoản hợp lệ.");
        }

        if (holder.Length == 0 || holder.Length > 120)
        {
            throw new DomainException("Vui lòng nhập tên chủ tài khoản hợp lệ.");
        }

        BankName = bank;
        BankAccountNumber = acc;
        BankAccountHolder = holder;
        BankNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim().Length > 300 ? note.Trim()[..300] : note.Trim();
        BankSubmittedAtUtc = DateTime.UtcNow;
        Status = PrizeAwardStatus.BankSubmitted;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void MarkPaid(
        Guid paidByUserId,
        string? paymentMethod,
        string? transferReference,
        string? receiptUrl,
        string? paidNote)
    {
        if (Status == PrizeAwardStatus.Cancelled)
        {
            throw new DomainException("Suất trao giải đã bị hủy.");
        }

        if (Status is PrizeAwardStatus.Paid or PrizeAwardStatus.ConfirmedByRunner)
        {
            throw new DomainException("Giải thưởng này đã được xác nhận chi trả trước đó.");
        }

        var method = PrizePaymentMethods.Normalize(paymentMethod);
        var cleanRef = string.IsNullOrWhiteSpace(transferReference) ? null : transferReference.Trim();
        if (cleanRef is { Length: > 120 })
        {
            throw new DomainException("Mã giao dịch tối đa 120 ký tự.");
        }

        var cleanReceipt = string.IsNullOrWhiteSpace(receiptUrl) ? null : receiptUrl.Trim();
        if (cleanReceipt is not null)
        {
            if (cleanReceipt.Length > 1000)
            {
                throw new DomainException("Link biên lai quá dài.");
            }

            if (!cleanReceipt.StartsWith("/", StringComparison.Ordinal)
                && !(Uri.TryCreate(cleanReceipt, UriKind.Absolute, out var uri)
                     && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
            {
                throw new DomainException("Link biên lai phải là URL hợp lệ.");
            }
        }

        var cleanNote = string.IsNullOrWhiteSpace(paidNote) ? null : paidNote.Trim();
        if (cleanNote is { Length: > 500 })
        {
            throw new DomainException("Ghi chú chi trả tối đa 500 ký tự.");
        }

        PaymentMethod = method;
        TransferReference = cleanRef;
        ReceiptUrl = cleanReceipt;
        PaidNote = cleanNote;
        PaidAtUtc = DateTime.UtcNow;
        PaidByUserId = paidByUserId;
        Status = PrizeAwardStatus.Paid;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void ConfirmByRunner(string? note = null)
    {
        if (Status == PrizeAwardStatus.ConfirmedByRunner)
        {
            return;
        }

        if (Status != PrizeAwardStatus.Paid)
        {
            throw new DomainException("Chỉ có thể xác nhận nhận thưởng sau khi Ban tổ chức đã chi trả.");
        }

        var cleanNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        RunnerConfirmNote = cleanNote is { Length: > 500 } ? cleanNote[..500] : cleanNote;
        RunnerConfirmedAtUtc = DateTime.UtcNow;
        Status = PrizeAwardStatus.ConfirmedByRunner;
        UpdatedAtUtc = DateTime.UtcNow;
    }

    public void Cancel(string? reason)
    {
        if (Status is PrizeAwardStatus.Paid or PrizeAwardStatus.ConfirmedByRunner)
        {
            throw new DomainException("Không thể hủy suất thưởng đã chi trả.");
        }

        if (Status == PrizeAwardStatus.Cancelled)
        {
            return;
        }

        var clean = string.IsNullOrWhiteSpace(reason) ? "BTC điều chỉnh danh sách trao giải." : reason.Trim();
        CancelReason = clean.Length > 500 ? clean[..500] : clean;
        CancelledAtUtc = DateTime.UtcNow;
        Status = PrizeAwardStatus.Cancelled;
        UpdatedAtUtc = DateTime.UtcNow;
    }
}
