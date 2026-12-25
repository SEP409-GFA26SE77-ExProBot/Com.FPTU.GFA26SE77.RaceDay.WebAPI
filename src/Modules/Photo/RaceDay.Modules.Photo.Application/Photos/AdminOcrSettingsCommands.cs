using FluentValidation;
using MediatR;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Modules.Photo.Application.Disputes;
using RaceDay.Modules.Photo.Domain;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Application.Photos;

public sealed record PhotoOcrConfigDto(
    double ThresholdAuto,
    double ThresholdReviewMin,
    double WeightModel,
    double WeightMatch,
    double MatchAutoMin,
    double MatchReviewMin,
    double MatchBoostMax,
    double AmbiguousPenalty,
    double AmbiguousDelta,
    double ReportSoftCap,
    int WorkerMaxParallel,
    DateTime UpdatedAtUtc,
    Guid? UpdatedByUserId,
    PhotoOcrConfigDefaultsDto Defaults);

public sealed record PhotoOcrConfigDefaultsDto(
    double ThresholdAuto,
    double ThresholdReviewMin,
    double WeightModel,
    double WeightMatch,
    double MatchAutoMin,
    double MatchReviewMin,
    double MatchBoostMax,
    double AmbiguousPenalty,
    double AmbiguousDelta,
    double ReportSoftCap,
    int WorkerMaxParallel);

public static class PhotoOcrConfigDtoMapper
{
    public static readonly PhotoOcrConfigDefaultsDto Defaults = new(
        PhotoOcrConfig.DefaultThresholdAuto,
        PhotoOcrConfig.DefaultThresholdReviewMin,
        PhotoOcrConfig.DefaultWeightModel,
        PhotoOcrConfig.DefaultWeightMatch,
        PhotoOcrConfig.DefaultMatchAutoMin,
        PhotoOcrConfig.DefaultMatchReviewMin,
        PhotoOcrConfig.DefaultMatchBoostMax,
        PhotoOcrConfig.DefaultAmbiguousPenalty,
        PhotoOcrConfig.DefaultAmbiguousDelta,
        PhotoOcrConfig.DefaultReportSoftCap,
        PhotoOcrConfig.DefaultWorkerMaxParallel);

    public static PhotoOcrConfigDto ToDto(PhotoOcrConfig cfg) => new(
        cfg.ThresholdAuto,
        cfg.ThresholdReviewMin,
        cfg.WeightModel,
        cfg.WeightMatch,
        cfg.MatchAutoMin,
        cfg.MatchReviewMin,
        cfg.MatchBoostMax,
        cfg.AmbiguousPenalty,
        cfg.AmbiguousDelta,
        cfg.ReportSoftCap,
        cfg.WorkerMaxParallel,
        cfg.UpdatedAtUtc,
        cfg.UpdatedByUserId,
        Defaults);
}

public sealed record GetPhotoOcrConfigQuery : IRequest<PhotoOcrConfigDto>;

public sealed class GetPhotoOcrConfigQueryHandler(
    IPhotoOcrConfigRepository configs,
    IPhotoUnitOfWork unitOfWork,
    IPhotoOcrSettings ocrSettings,
    IPhotoOcrSettingsCache settingsCache) : IRequestHandler<GetPhotoOcrConfigQuery, PhotoOcrConfigDto>
{
    public async Task<PhotoOcrConfigDto> Handle(
        GetPhotoOcrConfigQuery request,
        CancellationToken cancellationToken)
    {
        var cfg = await configs.GetSingletonAsync(cancellationToken);
        if (cfg is null)
        {
            cfg = PhotoOcrConfig.CreateDefault(
                ocrSettings.ThresholdAuto,
                ocrSettings.ThresholdReviewMin,
                ocrSettings.WorkerMaxParallel);
            await configs.AddAsync(cfg, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        settingsCache.ApplySnapshot(cfg);
        return PhotoOcrConfigDtoMapper.ToDto(cfg);
    }
}

public sealed record UpdatePhotoOcrConfigCommand(
    double ThresholdAuto,
    double ThresholdReviewMin,
    double WeightModel,
    double MatchAutoMin,
    double MatchReviewMin,
    double MatchBoostMax,
    double AmbiguousPenalty,
    double AmbiguousDelta,
    double ReportSoftCap,
    int WorkerMaxParallel) : IRequest<PhotoOcrConfigDto>;

public sealed class UpdatePhotoOcrConfigCommandValidator : AbstractValidator<UpdatePhotoOcrConfigCommand>
{
    public UpdatePhotoOcrConfigCommandValidator()
    {
        RuleFor(x => x.ThresholdReviewMin)
            .InclusiveBetween(0.30, 0.98)
            .WithMessage("ThresholdReviewMin phải từ 0.30 đến 0.98.");
        RuleFor(x => x.ThresholdAuto)
            .InclusiveBetween(0.50, 0.99)
            .GreaterThan(x => x.ThresholdReviewMin)
            .WithMessage("ThresholdAuto phải lớn hơn ThresholdReviewMin và không vượt quá 0.99.");
        RuleFor(x => x.ReportSoftCap)
            .InclusiveBetween(0.50, 0.99)
            .GreaterThanOrEqualTo(x => x.ThresholdAuto)
            .WithMessage("ReportSoftCap phải ≥ ThresholdAuto và ≤ 0.99.");
        RuleFor(x => x.WeightModel)
            .InclusiveBetween(0.50, 0.90)
            .WithMessage("WeightModel phải nằm trong [0.50, 0.90].");
        RuleFor(x => x.MatchReviewMin)
            .InclusiveBetween(0.50, 0.99)
            .WithMessage("MatchReviewMin phải nằm trong [0.50, 0.99].");
        RuleFor(x => x.MatchAutoMin)
            .InclusiveBetween(0.55, 1.00)
            .GreaterThan(x => x.MatchReviewMin)
            .WithMessage("MatchAutoMin phải lớn hơn MatchReviewMin và ≤ 1.00.");
        RuleFor(x => x.MatchBoostMax)
            .InclusiveBetween(0.00, 0.15)
            .WithMessage("MatchBoostMax phải nằm trong [0.00, 0.15].");
        RuleFor(x => x.AmbiguousPenalty)
            .InclusiveBetween(0.01, 0.30)
            .WithMessage("AmbiguousPenalty phải nằm trong [0.01, 0.30].");
        RuleFor(x => x.AmbiguousDelta)
            .InclusiveBetween(0.01, 0.20)
            .WithMessage("AmbiguousDelta phải nằm trong [0.01, 0.20].");
        RuleFor(x => x.WorkerMaxParallel)
            .InclusiveBetween(1, 8)
            .WithMessage("WorkerMaxParallel phải từ 1 đến 8.");
    }
}

public sealed class UpdatePhotoOcrConfigCommandHandler(
    IPhotoOcrConfigRepository configs,
    IPhotoUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IPhotoOcrSettingsCache settingsCache,
    IEventBus? eventBus = null) : IRequestHandler<UpdatePhotoOcrConfigCommand, PhotoOcrConfigDto>
{
    public async Task<PhotoOcrConfigDto> Handle(
        UpdatePhotoOcrConfigCommand request,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập tài khoản Quản trị viên.");

        var cfg = await configs.GetSingletonAsync(cancellationToken);
        var isNew = cfg is null;
        cfg ??= PhotoOcrConfig.CreateDefault();

        var previous = new
        {
            cfg.ThresholdAuto,
            cfg.ThresholdReviewMin,
            cfg.WeightModel,
            cfg.WeightMatch,
            cfg.MatchAutoMin,
            cfg.MatchReviewMin,
            cfg.MatchBoostMax,
            cfg.AmbiguousPenalty,
            cfg.AmbiguousDelta,
            cfg.ReportSoftCap,
            cfg.WorkerMaxParallel
        };

        cfg.ApplyUpdate(
            thresholdAuto: request.ThresholdAuto,
            thresholdReviewMin: request.ThresholdReviewMin,
            weightModel: request.WeightModel,
            matchAutoMin: request.MatchAutoMin,
            matchReviewMin: request.MatchReviewMin,
            matchBoostMax: request.MatchBoostMax,
            ambiguousPenalty: request.AmbiguousPenalty,
            ambiguousDelta: request.AmbiguousDelta,
            reportSoftCap: request.ReportSoftCap,
            workerMaxParallel: request.WorkerMaxParallel,
            actorUserId: actorId);

        if (isNew)
        {
            await configs.AddAsync(cfg, cancellationToken);
        }
        else
        {
            configs.Update(cfg);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        settingsCache.ApplySnapshot(cfg);

        await PhotoAudit.PublishAsync(
            eventBus,
            "PhotoOcrConfigUpdated",
            actorId,
            "PhotoOcrConfig",
            cfg.Id,
            new
            {
                previous,
                current = new
                {
                    cfg.ThresholdAuto,
                    cfg.ThresholdReviewMin,
                    cfg.WeightModel,
                    cfg.WeightMatch,
                    cfg.MatchAutoMin,
                    cfg.MatchReviewMin,
                    cfg.MatchBoostMax,
                    cfg.AmbiguousPenalty,
                    cfg.AmbiguousDelta,
                    cfg.ReportSoftCap,
                    cfg.WorkerMaxParallel
                }
            },
            cancellationToken);

        return PhotoOcrConfigDtoMapper.ToDto(cfg);
    }
}

public sealed record ResetPhotoOcrConfigCommand : IRequest<PhotoOcrConfigDto>;

public sealed class ResetPhotoOcrConfigCommandHandler(
    IPhotoOcrConfigRepository configs,
    IPhotoUnitOfWork unitOfWork,
    ICurrentUserAccessor currentUser,
    IPhotoOcrSettingsCache settingsCache,
    IEventBus? eventBus = null) : IRequestHandler<ResetPhotoOcrConfigCommand, PhotoOcrConfigDto>
{
    public async Task<PhotoOcrConfigDto> Handle(
        ResetPhotoOcrConfigCommand request,
        CancellationToken cancellationToken)
    {
        var actorId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập tài khoản Quản trị viên.");

        var cfg = await configs.GetSingletonAsync(cancellationToken);
        var isNew = cfg is null;
        cfg ??= PhotoOcrConfig.CreateDefault();

        cfg.ResetToDefaults(actorId);

        if (isNew)
        {
            await configs.AddAsync(cfg, cancellationToken);
        }
        else
        {
            configs.Update(cfg);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        settingsCache.ApplySnapshot(cfg);

        await PhotoAudit.PublishAsync(
            eventBus,
            "PhotoOcrConfigReset",
            actorId,
            "PhotoOcrConfig",
            cfg.Id,
            new
            {
                resetToDefaults = true,
                cfg.ThresholdAuto,
                cfg.ThresholdReviewMin,
                cfg.WeightModel,
                cfg.WeightMatch,
                cfg.ReportSoftCap,
                cfg.WorkerMaxParallel
            },
            cancellationToken);

        return PhotoOcrConfigDtoMapper.ToDto(cfg);
    }
}
