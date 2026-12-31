using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Modules.Event.Domain.Registrations;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Registrations;

/// <summary>
/// Kết thúc cự ly khi có kết quả chính thức, hết cut-off hoặc xe chốt đoàn tới đích: chốt VĐV còn lại
/// (<see cref="DistanceCloseOut"/>) và kết thúc giải khi mọi cự ly có VĐV đã kết thúc.
/// </summary>
public interface IDistanceCompletion
{
    /// <summary>Trả về các VĐV vừa được chốt DNF/DNS/DQ.</summary>
    Task<IReadOnlyList<ClosedRunner>> FinishAsync(
        Guid eventId, Guid distanceId, DistanceEnd? end = null, CancellationToken cancellationToken = default);
}

public sealed class DistanceCompletion(
    IRaceEventRepository events,
    IEventRegistrationRepository registrations,
    IEventUnitOfWork unitOfWork,
    TimeProvider clock,
    DistanceCloseOut closeOut) : IDistanceCompletion, IDistanceFinisher
{
    public async Task<IReadOnlyList<ClosedRunner>> FinishAsync(
        Guid eventId, Guid distanceId, DistanceEnd? end = null, CancellationToken cancellationToken = default)
    {
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var distance = race.GetDistance(distanceId);
        var rows = await registrations.ListByEventAsync(eventId, cancellationToken);
        var nowUtc = end?.AtUtc ?? clock.GetUtcNow().UtcDateTime;

        var closed = await closeOut.ApplyAsync(distance, rows, nowUtc, end, cancellationToken);
        race.FinishDistance(distanceId, DistancesWithRunners(rows), nowUtc);
        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await closeOut.NotifyAsync(race, distance, closed, cancellationToken);
        return closed;
    }

    Task IDistanceFinisher.FinishAsync(Guid eventId, Guid distanceId, CancellationToken cancellationToken)
        => FinishAsync(eventId, distanceId, null, cancellationToken);

    /// <summary>Cự ly có VĐV tham gia thật. Cự ly không ai đăng ký thì không giữ giải ở trạng thái đang chạy.</summary>
    public static IReadOnlySet<Guid> DistancesWithRunners(IEnumerable<EventRegistration> registrations)
        => registrations
            .Where(r => r.Status is RegistrationStatus.Confirmed or RegistrationStatus.Finished)
            .Select(r => r.DistanceId)
            .ToHashSet();
}
