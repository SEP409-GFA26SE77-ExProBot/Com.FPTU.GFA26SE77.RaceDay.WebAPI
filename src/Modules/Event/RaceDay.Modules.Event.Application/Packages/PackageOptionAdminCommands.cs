using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Packages;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Packages;

public sealed record PackageDurationOptionDto(
    Guid Id,
    string Name,
    int Months,
    decimal Price,
    string Status,
    int SortOrder,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    int UsageCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record PackageCapacityOptionDto(
    Guid Id,
    string Name,
    int MaxParticipants,
    decimal AddOnFee,
    string Status,
    int SortOrder,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    int UsageCount,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

internal static class PackageOptionDtoMapper
{
    public static PackageDurationOptionDto ToDto(PackageDurationOption d, int usageCount = 0) => new(
        d.Id, d.Name, d.Months, d.Price,
        d.Status == PackageOptionStatus.Active ? "active" : "inactive",
        d.SortOrder, d.EffectiveFromUtc, d.EffectiveToUtc, usageCount,
        d.CreatedAtUtc, d.UpdatedAtUtc);

    public static PackageCapacityOptionDto ToDto(PackageCapacityOption c, int usageCount = 0) => new(
        c.Id, c.Name, c.MaxParticipants, c.AddOnFee,
        c.Status == PackageOptionStatus.Active ? "active" : "inactive",
        c.SortOrder, c.EffectiveFromUtc, c.EffectiveToUtc, usageCount,
        c.CreatedAtUtc, c.UpdatedAtUtc);
}

// ── Duration options ──────────────────────────────────────────────

public sealed record ListPackageDurationsQuery : IRequest<IReadOnlyList<PackageDurationOptionDto>>;

public sealed class ListPackageDurationsQueryHandler(
    IPackageDurationOptionRepository repo,
    IEventPackagePurchaseRepository purchases)
    : IRequestHandler<ListPackageDurationsQuery, IReadOnlyList<PackageDurationOptionDto>>
{
    public async Task<IReadOnlyList<PackageDurationOptionDto>> Handle(ListPackageDurationsQuery request, CancellationToken cancellationToken)
    {
        var items = await repo.ListAllAsync(cancellationToken);
        var counts = await purchases.CountGroupByDurationMonthsAsync(cancellationToken);
        return items
            .Select(d => PackageOptionDtoMapper.ToDto(d, counts.GetValueOrDefault(d.Months)))
            .ToList();
    }
}

public sealed record CreatePackageDurationCommand(
    string Name,
    int Months,
    decimal Price,
    int? SortOrder,
    DateTime? EffectiveFromUtc = null,
    DateTime? EffectiveToUtc = null) : IRequest<PackageDurationOptionDto>;

public sealed class CreatePackageDurationCommandValidator : AbstractValidator<CreatePackageDurationCommand>
{
    public CreatePackageDurationCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Months).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Price).GreaterThanOrEqualTo(0);
        When(x => x.EffectiveFromUtc.HasValue && x.EffectiveToUtc.HasValue, () =>
            RuleFor(x => x).Must(x => x.EffectiveToUtc!.Value > x.EffectiveFromUtc!.Value)
                .WithMessage("Thời điểm kết thúc áp dụng phải sau thời điểm bắt đầu áp dụng."));
    }
}

public sealed class CreatePackageDurationCommandHandler(
    IPackageDurationOptionRepository repo,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CreatePackageDurationCommand, PackageDurationOptionDto>
{
    public async Task<PackageDurationOptionDto> Handle(CreatePackageDurationCommand request, CancellationToken cancellationToken)
    {
        if (await repo.ExistsByMonthsAsync(request.Months, cancellationToken))
            throw new DomainException($"Thời hạn {request.Months} tháng đã tồn tại.");

        var option = PackageDurationOption.Create(
            request.Name,
            request.Months,
            request.Price,
            request.SortOrder ?? request.Months,
            request.EffectiveFromUtc,
            request.EffectiveToUtc);
        await repo.AddAsync(option, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PackageOptionDtoMapper.ToDto(option, usageCount: 0);
    }
}

public sealed record UpdatePackageDurationCommand(
    Guid Id,
    string? Name,
    decimal? Price,
    int? SortOrder,
    bool? Active,
    DateTime? EffectiveFromUtc = null,
    bool ClearEffectiveFrom = false,
    DateTime? EffectiveToUtc = null,
    bool ClearEffectiveTo = false) : IRequest<PackageDurationOptionDto>;

public sealed class UpdatePackageDurationCommandHandler(
    IPackageDurationOptionRepository repo,
    IEventPackagePurchaseRepository purchases,
    IEventUnitOfWork unitOfWork,
    TimeProvider? clock = null) : IRequestHandler<UpdatePackageDurationCommand, PackageDurationOptionDto>
{
    public async Task<PackageDurationOptionDto> Handle(UpdatePackageDurationCommand request, CancellationToken cancellationToken)
    {
        var option = await repo.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new DomainException("Không tìm thấy thời hạn gói.");

        var now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var wasAvailable = option.IsAvailableAt(now);

        option.Update(
            request.Name,
            request.Price,
            request.SortOrder,
            request.EffectiveFromUtc,
            request.ClearEffectiveFrom,
            request.EffectiveToUtc,
            request.ClearEffectiveTo);

        if (request.Active.HasValue)
        {
            if (request.Active.Value) option.Activate();
            else option.Deactivate();
        }

        if (wasAvailable && !option.IsAvailableAt(now))
        {
            var all = await repo.ListAllAsync(cancellationToken);
            var otherAvailable = all.Any(x => x.Id != option.Id && x.IsAvailableAt(now));
            if (!otherAvailable)
            {
                throw new DomainException(
                    "Không thể ẩn hoặc đưa ra ngoài hiệu lực gói thời hạn đang mở bán cuối cùng. " +
                    "Hệ thống cần ít nhất 1 gói thời hạn khả dụng để BTC đăng ký tạo giải.");
            }
        }

        repo.Update(option);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var usageCount = await purchases.CountByDurationMonthsAsync(option.Months, cancellationToken);
        return PackageOptionDtoMapper.ToDto(option, usageCount);
    }
}

public sealed record DeletePackageDurationCommand(Guid Id) : IRequest;

public sealed class DeletePackageDurationCommandHandler(
    IPackageDurationOptionRepository repo,
    IEventPackagePurchaseRepository purchases,
    IEventUnitOfWork unitOfWork,
    TimeProvider? clock = null) : IRequestHandler<DeletePackageDurationCommand>
{
    public async Task Handle(DeletePackageDurationCommand request, CancellationToken cancellationToken)
    {
        var option = await repo.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new DomainException("Không tìm thấy thời hạn gói.");

        var usageCount = await purchases.CountByDurationMonthsAsync(option.Months, cancellationToken);
        if (usageCount > 0)
        {
            throw new DomainException(
                $"Không thể xóa gói thời hạn «{option.Name}» vì đã có {usageCount} đơn đăng ký gói sử dụng mức này. " +
                "Hãy dùng chức năng Ẩn hoặc đặt ngày hết hạn — các đơn đã mua vẫn giữ nguyên giá đã chốt.");
        }

        var now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (option.IsAvailableAt(now))
        {
            var all = await repo.ListAllAsync(cancellationToken);
            var otherAvailable = all.Any(x => x.Id != option.Id && x.IsAvailableAt(now));
            if (!otherAvailable)
            {
                throw new DomainException(
                    "Không thể xóa gói thời hạn đang mở bán cuối cùng. " +
                    "Hãy thêm hoặc kích hoạt gói thời hạn khác trước khi xóa.");
            }
        }

        repo.Remove(option);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

// ── Capacity options ──────────────────────────────────────────────

public sealed record ListPackageCapacitiesQuery : IRequest<IReadOnlyList<PackageCapacityOptionDto>>;

public sealed class ListPackageCapacitiesQueryHandler(
    IPackageCapacityOptionRepository repo,
    IEventPackagePurchaseRepository purchases)
    : IRequestHandler<ListPackageCapacitiesQuery, IReadOnlyList<PackageCapacityOptionDto>>
{
    public async Task<IReadOnlyList<PackageCapacityOptionDto>> Handle(ListPackageCapacitiesQuery request, CancellationToken cancellationToken)
    {
        var items = await repo.ListAllAsync(cancellationToken);
        var counts = await purchases.CountGroupByParticipantCapAsync(cancellationToken);
        return items
            .Select(c => PackageOptionDtoMapper.ToDto(c, counts.GetValueOrDefault(c.MaxParticipants)))
            .ToList();
    }
}

public sealed record CreatePackageCapacityCommand(
    string Name,
    int MaxParticipants,
    decimal AddOnFee,
    int? SortOrder,
    DateTime? EffectiveFromUtc = null,
    DateTime? EffectiveToUtc = null) : IRequest<PackageCapacityOptionDto>;

public sealed class CreatePackageCapacityCommandValidator : AbstractValidator<CreatePackageCapacityCommand>
{
    public CreatePackageCapacityCommandValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.MaxParticipants).GreaterThanOrEqualTo(1);
        RuleFor(x => x.AddOnFee).GreaterThanOrEqualTo(0);
        When(x => x.EffectiveFromUtc.HasValue && x.EffectiveToUtc.HasValue, () =>
            RuleFor(x => x).Must(x => x.EffectiveToUtc!.Value > x.EffectiveFromUtc!.Value)
                .WithMessage("Thời điểm kết thúc áp dụng phải sau thời điểm bắt đầu áp dụng."));
    }
}

public sealed class CreatePackageCapacityCommandHandler(
    IPackageCapacityOptionRepository repo,
    IEventUnitOfWork unitOfWork) : IRequestHandler<CreatePackageCapacityCommand, PackageCapacityOptionDto>
{
    public async Task<PackageCapacityOptionDto> Handle(CreatePackageCapacityCommand request, CancellationToken cancellationToken)
    {
        if (await repo.ExistsByCapAsync(request.MaxParticipants, cancellationToken))
            throw new DomainException($"Quy mô {request.MaxParticipants} VĐV đã tồn tại.");

        var option = PackageCapacityOption.Create(
            request.Name,
            request.MaxParticipants,
            request.AddOnFee,
            request.SortOrder ?? request.MaxParticipants,
            request.EffectiveFromUtc,
            request.EffectiveToUtc);
        await repo.AddAsync(option, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return PackageOptionDtoMapper.ToDto(option, usageCount: 0);
    }
}

public sealed record UpdatePackageCapacityCommand(
    Guid Id,
    string? Name,
    decimal? AddOnFee,
    int? SortOrder,
    bool? Active,
    DateTime? EffectiveFromUtc = null,
    bool ClearEffectiveFrom = false,
    DateTime? EffectiveToUtc = null,
    bool ClearEffectiveTo = false) : IRequest<PackageCapacityOptionDto>;

public sealed class UpdatePackageCapacityCommandHandler(
    IPackageCapacityOptionRepository repo,
    IEventPackagePurchaseRepository purchases,
    IEventUnitOfWork unitOfWork,
    TimeProvider? clock = null) : IRequestHandler<UpdatePackageCapacityCommand, PackageCapacityOptionDto>
{
    public async Task<PackageCapacityOptionDto> Handle(UpdatePackageCapacityCommand request, CancellationToken cancellationToken)
    {
        var option = await repo.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new DomainException("Không tìm thấy quy mô VĐV.");

        var now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        var wasAvailable = option.IsAvailableAt(now);

        option.Update(
            request.Name,
            request.AddOnFee,
            request.SortOrder,
            request.EffectiveFromUtc,
            request.ClearEffectiveFrom,
            request.EffectiveToUtc,
            request.ClearEffectiveTo);

        if (request.Active.HasValue)
        {
            if (request.Active.Value) option.Activate();
            else option.Deactivate();
        }

        if (wasAvailable && !option.IsAvailableAt(now))
        {
            var all = await repo.ListAllAsync(cancellationToken);
            var otherAvailable = all.Any(x => x.Id != option.Id && x.IsAvailableAt(now));
            if (!otherAvailable)
            {
                throw new DomainException(
                    "Không thể ẩn hoặc đưa ra ngoài hiệu lực quy mô VĐV đang mở bán cuối cùng. " +
                    "Hệ thống cần ít nhất 1 mức quy mô VĐV khả dụng để BTC đăng ký tạo giải.");
            }
        }

        repo.Update(option);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var usageCount = await purchases.CountByParticipantCapAsync(option.MaxParticipants, cancellationToken);
        return PackageOptionDtoMapper.ToDto(option, usageCount);
    }
}

public sealed record DeletePackageCapacityCommand(Guid Id) : IRequest;

public sealed class DeletePackageCapacityCommandHandler(
    IPackageCapacityOptionRepository repo,
    IEventPackagePurchaseRepository purchases,
    IEventUnitOfWork unitOfWork,
    TimeProvider? clock = null) : IRequestHandler<DeletePackageCapacityCommand>
{
    public async Task Handle(DeletePackageCapacityCommand request, CancellationToken cancellationToken)
    {
        var option = await repo.GetByIdAsync(request.Id, cancellationToken)
            ?? throw new DomainException("Không tìm thấy quy mô VĐV.");

        var usageCount = await purchases.CountByParticipantCapAsync(option.MaxParticipants, cancellationToken);
        if (usageCount > 0)
        {
            throw new DomainException(
                $"Không thể xóa quy mô «{option.Name}» vì đã có {usageCount} đơn đăng ký gói sử dụng mức này. " +
                "Hãy dùng chức năng Ẩn hoặc đặt ngày hết hạn — các đơn đã mua vẫn giữ nguyên giá đã chốt.");
        }

        var now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (option.IsAvailableAt(now))
        {
            var all = await repo.ListAllAsync(cancellationToken);
            var otherAvailable = all.Any(x => x.Id != option.Id && x.IsAvailableAt(now));
            if (!otherAvailable)
            {
                throw new DomainException(
                    "Không thể xóa quy mô VĐV đang mở bán cuối cùng. " +
                    "Hãy thêm hoặc kích hoạt mức quy mô khác trước khi xóa.");
            }
        }

        repo.Remove(option);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
