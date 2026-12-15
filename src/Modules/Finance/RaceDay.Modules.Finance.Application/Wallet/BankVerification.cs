namespace RaceDay.Modules.Finance.Application.Wallet;

public sealed record SupportedBank(string Bin, string Name);
public sealed record VerifyBankRequest(string Bin, string AccountNumber);
public sealed record VerifiedBank(string Bin, string BankName, string AccountNumber, string AccountHolderName,
    DateTime VerifiedAtUtc, string VerificationToken);
public interface IBankVerification
{
    Task<IReadOnlyList<SupportedBank>> BanksAsync(CancellationToken ct);
    Task<VerifiedBank> VerifyAsync(Guid userId, VerifyBankRequest request, CancellationToken ct);
    VerifiedBank Resolve(Guid userId, BankAccountDto account);
}
