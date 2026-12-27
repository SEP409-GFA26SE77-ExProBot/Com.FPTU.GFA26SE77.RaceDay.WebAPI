namespace RaceDay.Modules.Event.Application.Prizes;

public interface IPrizeCaseDto : IPrizeEvidenceLinks
{
    Guid Id { get; }
    string Title { get; }
    new string[] PaymentEvidenceLinks { get; set; }
    new string[] DisputeEvidenceLinks { get; set; }
    string[] IPrizeEvidenceLinks.ReceiptEvidenceLinks => [];
}

public interface IPrizeDisputeReader
{
    Task PopulateAsync(IReadOnlyList<IPrizeCaseDto> authorized, bool reports, CancellationToken ct);
}
