using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Contracts.Simulation;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Simulation;

public sealed class SimulationRaceLifecycle(
    IRaceEventRepository events,
    IEventUnitOfWork unitOfWork,
    TimeProvider clock) : ISimulationRaceLifecycle
{
    public async Task OnRunStartedAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        var race = await events.GetByIdWithDetailsAsync(eventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");
        var utcNow = clock.GetUtcNow().UtcDateTime;
        var closed = race.CloseRegistrationForRaceDay(utcNow);
        var started = race.TryStartRace(utcNow);
        if (!closed && !started) return;

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
