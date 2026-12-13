using System.Text.Json;
using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

public sealed record EventShirtSizeDto(
    string Size,
    decimal ChestWidth,
    decimal ShirtLength,
    decimal SleeveLength);

public sealed record EventShirtDesignDto(
    string Name,
    string? Description,
    string? ImageUrl,
    string? BackImageUrl,
    IReadOnlyList<EventShirtSizeDto>? AvailableSizes = null);

public sealed record EventBibDesignDto(
    string Name,
    string? Description,
    string? ImageUrl);

public sealed record EventApparelDto(
    Guid EventId,
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib);

internal sealed record StoredEventApparel(
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib);

public sealed record GetPublicEventApparelQuery(Guid EventId) : IRequest<EventApparelDto>;

public sealed class GetPublicEventApparelQueryHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetPublicEventApparelQuery, EventApparelDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly HashSet<RaceEventStatus> PublicStatuses =
    [
        RaceEventStatus.Approved,
        RaceEventStatus.RegistrationOpen,
        RaceEventStatus.Closed,
        RaceEventStatus.Completed
    ];

    public async Task<EventApparelDto> Handle(
        GetPublicEventApparelQuery request,
        CancellationToken cancellationToken)
    {
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        RaceEventAccessPolicy.EnsureCanView(race, currentUser, PublicStatuses);

        var apparel = JsonSerializer.Deserialize<StoredEventApparel>(race.ApparelJson, JsonOptions)
            ?? throw new DomainException("Cấu hình apparel của giải không hợp lệ.");

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib);
    }
}

public sealed record GetEventApparelQuery(Guid EventId) : IRequest<EventApparelDto>;

public sealed class GetEventApparelQueryHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser)
    : IRequestHandler<GetEventApparelQuery, EventApparelDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<EventApparelDto> Handle(
        GetEventApparelQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var apparel = JsonSerializer.Deserialize<StoredEventApparel>(race.ApparelJson, JsonOptions)
            ?? throw new DomainException("Cấu hình apparel của giải không hợp lệ.");

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib);
    }
}

public sealed record ReplaceEventApparelCommand(
    Guid EventId,
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib) : IRequest<EventApparelDto>;

public sealed class ReplaceEventApparelCommandValidator
    : AbstractValidator<ReplaceEventApparelCommand>
{
    public ReplaceEventApparelCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();

        When(x => x.Shirt is not null, () =>
        {
            RuleFor(x => x.Shirt!.Name).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Shirt!.Description).MaximumLength(1000);
            RuleFor(x => x.Shirt!.ImageUrl).Must(IsWebUrl)
                .When(x => !string.IsNullOrWhiteSpace(x.Shirt!.ImageUrl))
                .WithMessage("Ảnh mặt trước phải là URL http/https hợp lệ.");
            RuleFor(x => x.Shirt!.ImageUrl).MaximumLength(1000);
            RuleFor(x => x.Shirt!.BackImageUrl).Must(IsWebUrl)
                .When(x => !string.IsNullOrWhiteSpace(x.Shirt!.BackImageUrl))
                .WithMessage("Ảnh mặt sau phải là URL http/https hợp lệ.");
            RuleFor(x => x.Shirt!.BackImageUrl).MaximumLength(1000);
            RuleFor(x => x.Shirt!.AvailableSizes)
                .Must(sizes => sizes is null || sizes.Count <= 20)
                .WithMessage("Tối đa 20 size áo.");
            RuleForEach(x => x.Shirt!.AvailableSizes!)
                .SetValidator(new EventShirtSizeDtoValidator())
                .When(x => x.Shirt!.AvailableSizes is not null);
            RuleFor(x => x.Shirt!.AvailableSizes)
                .Must(sizes => sizes is null
                    || sizes.Select(size => size?.Size?.Trim() ?? string.Empty)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Count() == sizes.Count)
                .WithMessage("Size áo không được trùng.");
        });

        When(x => x.Bib is not null, () =>
        {
            RuleFor(x => x.Bib!.Name).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Bib!.Description).MaximumLength(1000);
            RuleFor(x => x.Bib!.ImageUrl).MaximumLength(1000);
            RuleFor(x => x.Bib!.ImageUrl).Must(IsWebUrl)
                .When(x => !string.IsNullOrWhiteSpace(x.Bib!.ImageUrl))
                .WithMessage("Ảnh BIB phải là URL http/https hợp lệ.");
        });
    }

    private static bool IsWebUrl(string? value)
        => Uri.TryCreate(value, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}

public sealed class EventShirtSizeDtoValidator : AbstractValidator<EventShirtSizeDto>
{
    public EventShirtSizeDtoValidator()
    {
        RuleFor(x => x.Size).NotEmpty().MaximumLength(20);
        RuleFor(x => x.ChestWidth).InclusiveBetween(1m, 200m);
        RuleFor(x => x.ShirtLength).InclusiveBetween(1m, 200m);
        RuleFor(x => x.SleeveLength).InclusiveBetween(1m, 200m);
    }
}

public sealed class ReplaceEventApparelCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IEventUnitOfWork unitOfWork,
    IEventBus eventBus)
    : IRequestHandler<ReplaceEventApparelCommand, EventApparelDto>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<EventApparelDto> Handle(
        ReplaceEventApparelCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var shirt = request.Shirt is null
            ? null
            : request.Shirt with { AvailableSizes = request.Shirt.AvailableSizes ?? [] };
        var apparel = new StoredEventApparel(shirt, request.Bib);
        race.SetApparelJson(JsonSerializer.Serialize(apparel, JsonOptions));

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ApparelConfigUpdated, userId,
            "RaceEvent", race.Id, apparel, cancellationToken);

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib);
    }
}
