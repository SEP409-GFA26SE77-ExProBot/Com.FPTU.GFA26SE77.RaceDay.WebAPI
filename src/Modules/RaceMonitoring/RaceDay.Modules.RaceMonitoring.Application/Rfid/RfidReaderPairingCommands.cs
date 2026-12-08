using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Contracts.Events;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.RaceMonitoring.Application.Rfid;

public sealed record RfidPairingCodeDto(
    string ReaderId,
    string PairingCode,
    DateTime ExpiresAtUtc,
    Guid EventId,
    Guid DistanceId,
    Guid CheckpointId);

public sealed record RfidRedeemedReaderDto(string ReaderId, string ServiceKey);

public sealed record RfidReaderRevocationDto(string ReaderId, string Status);

public sealed record IssueRfidPairingCodeCommand(Guid EventId, Guid DistanceId, Guid CheckpointId)
    : IRequest<RfidPairingCodeDto>;

public sealed class IssueRfidPairingCodeCommandValidator : AbstractValidator<IssueRfidPairingCodeCommand>
{
    public IssueRfidPairingCodeCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty().WithMessage("Tham chiếu giải không hợp lệ.");
        RuleFor(x => x.DistanceId).NotEmpty().WithMessage("Tham chiếu cự ly không hợp lệ.");
        RuleFor(x => x.CheckpointId).NotEmpty().WithMessage("Tham chiếu checkpoint không hợp lệ.");
    }
}

public sealed class IssueRfidPairingCodeCommandHandler(
    IRfidReaderRepository readers,
    IRaceMonitoringUnitOfWork unitOfWork,
    IEventCheckpointQuery checkpoints,
    IEventOrganizerAccessQuery access,
    ICurrentUserAccessor currentUser,
    TimeProvider clock) : IRequestHandler<IssueRfidPairingCodeCommand, RfidPairingCodeDto>
{
    public async Task<RfidPairingCodeDto> Handle(
        IssueRfidPairingCodeCommand request,
        CancellationToken cancellationToken)
    {
        await RfidOrganizerAccess.RequireOwnerAsync(request.EventId, access, currentUser, cancellationToken);
        var checkpoint = await RequireCheckpointAsync(checkpoints, request.CheckpointId, request.EventId, request.DistanceId, cancellationToken);
        var now = UtcNow(clock);
        var code = RfidReaderSecrets.NewToken();
        var reader = RfidReader.Issue(
            RfidReaderSecrets.NewReaderId(),
            checkpoint.EventId,
            checkpoint.DistanceId,
            checkpoint.CheckpointId,
            RfidReaderSecrets.HashToken(code),
            now,
            now.AddMinutes(RfidReader.PairingLifetimeMinutes));
        readers.Add(reader);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new RfidPairingCodeDto(
            reader.ReaderId,
            code,
            reader.ExpiresAtUtc,
            reader.EventId,
            reader.DistanceId,
            reader.CheckpointId);
    }

    internal static async Task<EventCheckpointInfo> RequireCheckpointAsync(
        IEventCheckpointQuery checkpoints,
        Guid checkpointId,
        Guid eventId,
        Guid distanceId,
        CancellationToken cancellationToken)
    {
        var checkpoint = await checkpoints.GetAsync(checkpointId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy checkpoint.");
        if (checkpoint.EventId != eventId)
        {
            throw new DomainException("Checkpoint không thuộc giải này.");
        }

        if (checkpoint.DistanceId != distanceId)
        {
            throw new DomainException("Checkpoint không thuộc cự ly này.");
        }

        return checkpoint;
    }

    internal static DateTime UtcNow(TimeProvider clock)
    {
        var value = clock.GetUtcNow().UtcDateTime;
        return value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
    }
}

public sealed record RedeemRfidPairingCodeCommand(string? Code) : IRequest<RfidRedeemedReaderDto>;

public sealed class RedeemRfidPairingCodeCommandValidator : AbstractValidator<RedeemRfidPairingCodeCommand>
{
    public RedeemRfidPairingCodeCommandValidator()
    {
        RuleFor(x => x.Code).NotEmpty().WithMessage(RfidReaderSecrets.InvalidCodeMessage);
    }
}

public sealed class RedeemRfidPairingCodeCommandHandler(
    IRfidReaderRepository readers,
    TimeProvider clock) : IRequestHandler<RedeemRfidPairingCodeCommand, RfidRedeemedReaderDto>
{
    public async Task<RfidRedeemedReaderDto> Handle(
        RedeemRfidPairingCodeCommand request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
        {
            throw new DomainException(RfidReaderSecrets.InvalidCodeMessage);
        }

        var key = RfidReaderSecrets.NewToken();
        var redeemed = await readers.RedeemAsync(
            RfidReaderSecrets.HashToken(request.Code),
            RfidReaderSecrets.HashToken(key),
            IssueRfidPairingCodeCommandHandler.UtcNow(clock),
            cancellationToken);
        if (redeemed is null)
        {
            throw new DomainException(RfidReaderSecrets.InvalidCodeMessage);
        }

        return new RfidRedeemedReaderDto(redeemed.ReaderId, key);
    }
}

public sealed record ReissueRfidPairingCodeCommand(string? ReaderId) : IRequest<RfidPairingCodeDto>;

public sealed class ReissueRfidPairingCodeCommandValidator : AbstractValidator<ReissueRfidPairingCodeCommand>
{
    public ReissueRfidPairingCodeCommandValidator()
    {
        RuleFor(x => x.ReaderId).NotEmpty().WithMessage("Mã đầu đọc không hợp lệ.");
    }
}

public sealed class ReissueRfidPairingCodeCommandHandler(
    IRfidReaderRepository readers,
    IRaceMonitoringUnitOfWork unitOfWork,
    IEventOrganizerAccessQuery access,
    ICurrentUserAccessor currentUser,
    TimeProvider clock) : IRequestHandler<ReissueRfidPairingCodeCommand, RfidPairingCodeDto>
{
    public async Task<RfidPairingCodeDto> Handle(
        ReissueRfidPairingCodeCommand request,
        CancellationToken cancellationToken)
    {
        var row = await readers.FindByReaderIdAsync(request.ReaderId!.Trim(), cancellationToken)
            ?? throw new DomainException("Không tìm thấy đầu đọc.");
        await RfidOrganizerAccess.RequireOwnerAsync(row.EventId, access, currentUser, cancellationToken);
        var code = RfidReaderSecrets.NewToken();
        var now = IssueRfidPairingCodeCommandHandler.UtcNow(clock);
        row.ReplacePairingCode(RfidReaderSecrets.HashToken(code), now.AddMinutes(RfidReader.PairingLifetimeMinutes));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new RfidPairingCodeDto(
            row.ReaderId,
            code,
            row.ExpiresAtUtc,
            row.EventId,
            row.DistanceId,
            row.CheckpointId);
    }
}

public sealed record RevokeRfidReaderCommand(string? ReaderId) : IRequest<RfidReaderRevocationDto>;

public sealed class RevokeRfidReaderCommandValidator : AbstractValidator<RevokeRfidReaderCommand>
{
    public RevokeRfidReaderCommandValidator()
    {
        RuleFor(x => x.ReaderId).NotEmpty().WithMessage("Mã đầu đọc không hợp lệ.");
    }
}

public sealed class RevokeRfidReaderCommandHandler(
    IRfidReaderRepository readers,
    IRaceMonitoringUnitOfWork unitOfWork,
    IEventOrganizerAccessQuery access,
    ICurrentUserAccessor currentUser) : IRequestHandler<RevokeRfidReaderCommand, RfidReaderRevocationDto>
{
    public async Task<RfidReaderRevocationDto> Handle(
        RevokeRfidReaderCommand request,
        CancellationToken cancellationToken)
    {
        var row = await readers.FindByReaderIdAsync(request.ReaderId!.Trim(), cancellationToken)
            ?? throw new DomainException("Không tìm thấy đầu đọc.");
        await RfidOrganizerAccess.RequireOwnerAsync(row.EventId, access, currentUser, cancellationToken);
        row.Revoke();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new RfidReaderRevocationDto(row.ReaderId, RfidReaderCatalog.StatusName(row.Status));
    }
}
