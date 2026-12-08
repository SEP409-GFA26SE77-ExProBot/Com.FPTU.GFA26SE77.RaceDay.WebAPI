namespace RaceDay.Modules.Event.Application.Disputes;

public sealed record RunnerPageDto<T>(IReadOnlyList<T> Items, int TotalCount, int Page, int PageSize)
{
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public sealed record RecentJoinedEventDto(
    Guid Id, string Name, DateOnly Date, DateOnly? EndDate, string Location);
