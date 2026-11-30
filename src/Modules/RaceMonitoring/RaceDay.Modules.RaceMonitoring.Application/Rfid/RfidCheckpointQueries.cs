using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public sealed record RfidCheckpointDto(
    Guid CheckpointId,
    Guid EventId,
    Guid DistanceId,
    string Name,
    string? Type,
    double Km);

public sealed record ListRfidCheckpointsQuery(Guid EventId, Guid DistanceId)
    : IRequest<IReadOnlyList<RfidCheckpointDto>>;

public sealed class ListRfidCheckpointsQueryValidator : AbstractValidator<ListRfidCheckpointsQuery>
{
    public ListRfidCheckpointsQueryValidator()
    {
        RuleFor(x => x.EventId).NotEmpty().WithMessage("Tham chiếu giải không hợp lệ.");
        RuleFor(x => x.DistanceId).NotEmpty().WithMessage("Tham chiếu cự ly không hợp lệ.");
    }
}

public sealed class ListRfidCheckpointsQueryHandler(
    IEventCheckpointQuery checkpoints,
    IEventOrganizerAccessQuery access,
    ICurrentUserAccessor currentUser) : IRequestHandler<ListRfidCheckpointsQuery, IReadOnlyList<RfidCheckpointDto>>
{
    public async Task<IReadOnlyList<RfidCheckpointDto>> Handle(
        ListRfidCheckpointsQuery request,
        CancellationToken cancellationToken)
    {
        if (request.EventId == Guid.Empty)
        {
            throw new DomainException("Tham chiếu giải không hợp lệ.");
        }

        if (request.DistanceId == Guid.Empty)
        {
            throw new DomainException("Tham chiếu cự ly không hợp lệ.");
        }

        await RfidOrganizerAccess.RequireOwnerAsync(request.EventId, access, currentUser, cancellationToken);
        var rows = await checkpoints.ListByEventAsync(request.EventId, cancellationToken);
        return rows
            .Where(row => row.DistanceId == request.DistanceId)
            .OrderBy(row => row.Km)
            .ThenBy(row => row.CheckpointName, StringComparer.OrdinalIgnoreCase)
            .Select(row => new RfidCheckpointDto(
                row.CheckpointId,
                row.EventId,
                row.DistanceId,
                row.CheckpointName,
                row.Type,
                row.Km))
            .ToArray();
    }
}
