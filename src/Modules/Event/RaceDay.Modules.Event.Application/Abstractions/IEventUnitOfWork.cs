using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.Application.Abstractions;

/// <summary>Event-module unit of work (own Postgres schema) — do not share IAM IUnitOfWork.</summary>
public interface IEventUnitOfWork : IUnitOfWork
{
    /// <summary>
    /// Runs <paramref name="action"/> in one database transaction when the store supports it.
    /// Default is a no-op wrapper so test fakes keep compiling.
    /// </summary>
    Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> action,
        CancellationToken cancellationToken = default)
        => action(cancellationToken);
}
