using RaceDay.Shared.Domain.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Prizes;

/// <summary>Trạng thái trao thưởng của một VĐV trúng giải. "Không đạt giải" không lưu dòng nào.</summary>
public enum PrizeAwardStatus
{
    /// <summary>A — đã thông báo trúng giải, chờ VĐV nhập STK / BTC chuyển tiền.</summary>
    Notified = 0,
    /// <summary>B — BTC xác nhận đã chuyển tiền.</summary>
    Paid = 1,
    /// <summary>C — VĐV báo chưa nhận được tiền (đã gửi Manager + BTC).</summary>
    NotReceived = 2,
    /// <summary>Trạng thái cuối — VĐV xác nhận đã nhận, hoặc giải chỉ có hiện vật (trao tại lễ bế mạc).</summary>
    Received = 3
}

/// <summary>
/// Một VĐV trúng một giải thưởng, tạo khi BTC công bố kết quả cự ly. Đồng hạng thì mỗi người một dòng và nhận đủ.
/// Tên hạng, số tiền, phần thưởng là snapshot của <see cref="EventPrize"/> lúc công bố.
/// </summary>
public sealed class EventPrizeAward : Entity
{
    public const int MaxBankNameLength = 120;
    public const int MaxAccountNumberLength = 50;
    public const int MaxAccountHolderLength = 120;

    public Guid EventId { get; private set; }
    public Guid DistanceId { get; private set; }
    public Guid PrizeId { get; private set; }
    public Guid RegistrationId { get; private set; }
    public Guid RunnerUserId { get; private set; }
    public PrizeGender Gender { get; private set; }
    public int Rank { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string? Reward { get; private set; }
    public PrizeAwardStatus Status { get; private set; }
    public string? BankName { get; private set; }
    public string? BankAccountNumber { get; private set; }
    public string? BankAccountHolder { get; private set; }
    public DateTime? BankUpdatedAtUtc { get; private set; }
    public DateTime NotifiedAtUtc { get; private set; }
    /// <summary>Lần BTC xác nhận chuyển gần nhất. Khác null = đã từng chuyển tiền (chặn hủy công bố).</summary>
    public DateTime? PaidAtUtc { get; private set; }
    public Guid? PaidByUserId { get; private set; }
    public DateTime? NotReceivedAtUtc { get; private set; }
    public int NotReceivedCount { get; private set; }
    public DateTime? ReceivedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public bool LegacyPaid { get; private set; }
    public ICollection<PrizeEvidence> Evidence { get; } = new List<PrizeEvidence>();
    public int CurrentAttempt => Status == PrizeAwardStatus.NotReceived ? NotReceivedCount : NotReceivedCount + 1;

    private void Attach(Guid actor, string purpose, IReadOnlyList<PrizeEvidence> files, DateTime now)
    {
        if (files.Count > 5 || (purpose != PrizeEvidence.Dispute && files.Count == 0)
            || files.Select(f => f.Digest).Distinct().Count() != files.Count
            || files.Any(f => f.AwardId != Id || f.UploaderId != actor || f.Purpose != purpose
                || f.Attempt != NotReceivedCount + 1 || f.AttachedAtUtc != null
                || Evidence.Any(old => old.AttachedAtUtc != null && old.Digest == f.Digest)))
            throw new DomainException("Minh chứng không hợp lệ hoặc đã sử dụng.", "INVALID_EVIDENCE");

        foreach (var file in files)
        {
            file.Attach(now);
            if (!Evidence.Contains(file)) Evidence.Add(file);
        }
    }

    public bool HasMoney => Amount > 0;
    public bool HasBankAccount => !string.IsNullOrWhiteSpace(BankAccountNumber);
    public bool HasBeenPaid => PaidAtUtc is not null;
    /// <summary>Nhập / sửa STK khi BTC chưa chuyển (A) hoặc VĐV vừa báo chưa nhận (C).</summary>
    public bool CanSubmitBankAccount => HasMoney && Status is (PrizeAwardStatus.Notified or PrizeAwardStatus.NotReceived);
    public bool CanConfirmPaid => HasMoney && HasBankAccount && Status is (PrizeAwardStatus.Notified or PrizeAwardStatus.NotReceived);

    private EventPrizeAward()
    {
    }

    public static EventPrizeAward Create(EventPrize prize, Guid registrationId, Guid runnerUserId, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(prize);
        if (registrationId == Guid.Empty || runnerUserId == Guid.Empty)
        {
            throw new DomainException("Đăng ký trúng giải không hợp lệ.");
        }

        var award = new EventPrizeAward
        {
            EventId = prize.EventId,
            DistanceId = prize.DistanceId,
            PrizeId = prize.Id,
            RegistrationId = registrationId,
            RunnerUserId = runnerUserId,
            Gender = prize.Gender,
            Rank = prize.Rank,
            Title = prize.Title,
            Amount = prize.Amount,
            Reward = prize.Reward,
            NotifiedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc,
            Status = PrizeAwardStatus.Notified
        };

        // Giải chỉ có hiện vật đã trao tại lễ bế mạc — bỏ qua bước chuyển tiền.
        if (!award.HasMoney)
        {
            award.Status = PrizeAwardStatus.Received;
            award.ReceivedAtUtc = nowUtc;
        }

        return award;
    }

    public void SubmitBankAccount(string? bankName, string? accountNumber, string? accountHolder, DateTime nowUtc)
    {
        if (!HasMoney)
        {
            throw new DomainException("Giải này không có tiền thưởng nên không cần số tài khoản.");
        }

        if (!CanSubmitBankAccount)
        {
            throw new DomainException("BTC đã xác nhận chuyển tiền, không thể sửa số tài khoản.");
        }

        var bank = Required(bankName, "Tên ngân hàng", MaxBankNameLength);
        var number = Required(accountNumber, "Số tài khoản", MaxAccountNumberLength).Replace(" ", string.Empty);
        var holder = Required(accountHolder, "Tên chủ tài khoản", MaxAccountHolderLength);

        BankName = bank;
        BankAccountNumber = number;
        BankAccountHolder = holder;
        BankUpdatedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>BTC xác nhận đã chuyển tiền: A → B, hoặc C → B (chuyển lại sau khi VĐV báo chưa nhận).</summary>
    public void ConfirmPaid(Guid organizerUserId, DateTime nowUtc, IReadOnlyList<PrizeEvidence> files)
    {
        if (!HasMoney)
        {
            throw new DomainException("Giải này không có tiền thưởng.");
        }

        if (Status is not (PrizeAwardStatus.Notified or PrizeAwardStatus.NotReceived))
        {
            throw PrizeEvidence.InvalidStatus();
        }

        if (!HasBankAccount)
        {
            throw new DomainException("VĐV chưa nhập số tài khoản nhận tiền.");
        }

        Attach(organizerUserId, PrizeEvidence.Payment, files, nowUtc);
        LegacyPaid = false;
        Status = PrizeAwardStatus.Paid;
        PaidAtUtc = nowUtc;
        PaidByUserId = organizerUserId;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>VĐV xác nhận đã nhận tiền: B → trạng thái cuối.</summary>
    public void ConfirmReceived(DateTime nowUtc, IReadOnlyList<PrizeEvidence> files)
    {
        if (Status != PrizeAwardStatus.Paid)
        {
            throw PrizeEvidence.InvalidStatus();
        }

        if (!LegacyPaid && !Evidence.Any(f => f.Attempt == CurrentAttempt
            && f.Purpose == PrizeEvidence.Payment && f.AttachedAtUtc != null))
            throw new DomainException("Thiếu minh chứng chuyển khoản.", "PAYMENT_EVIDENCE_REQUIRED");

        Attach(RunnerUserId, PrizeEvidence.Receipt, files, nowUtc);
        Status = PrizeAwardStatus.Received;
        ReceivedAtUtc = nowUtc;
        UpdatedAtUtc = nowUtc;
    }

    /// <summary>VĐV báo chưa nhận được tiền: B → C.</summary>
    public void ReportNotReceived(DateTime nowUtc, IReadOnlyList<PrizeEvidence>? files = null)
    {
        if (Status != PrizeAwardStatus.Paid)
        {
            throw PrizeEvidence.InvalidStatus();
        }

        Attach(RunnerUserId, PrizeEvidence.Dispute, files ?? [], nowUtc);
        Status = PrizeAwardStatus.NotReceived;
        NotReceivedAtUtc = nowUtc;
        NotReceivedCount++;
        UpdatedAtUtc = nowUtc;
    }

    private static string Required(string? value, string label, int maxLength)
    {
        var v = (value ?? string.Empty).Trim();
        if (v.Length == 0)
        {
            throw new DomainException($"{label} không được để trống.");
        }

        if (v.Length > maxLength)
        {
            throw new DomainException($"{label} tối đa {maxLength} ký tự.");
        }

        return v;
    }
}
