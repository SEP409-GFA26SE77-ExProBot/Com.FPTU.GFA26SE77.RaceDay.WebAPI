namespace RaceDay.Modules.Event.Infrastructure.Persistence;

public sealed class PrizeEvidenceContent
{
    public Guid Id { get; init; }
    public required byte[] Bytes { get; init; }
}
