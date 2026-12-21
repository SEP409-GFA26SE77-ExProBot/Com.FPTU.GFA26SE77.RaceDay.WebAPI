using System.Text.Json;
using FluentValidation;
using MediatR;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Domain.Events;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Application.Events;

/// <summary>
/// ImageUrl: một ảnh chứa cả mặt trước và mặt sau áo. SizeChartImageUrl: ảnh bảng size do BTC tự thiết kế.
/// Cả hai là URL công khai trên Cloudflare R2 (trình duyệt tải thẳng qua presigned URL).
/// </summary>
public sealed record EventShirtDesignDto(
    string Name,
    string? Description,
    string? ImageUrl,
    string? SizeChartImageUrl);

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
                .WithMessage("Hình ảnh áo phải là URL http/https hợp lệ.");
            RuleFor(x => x.Shirt!.ImageUrl).MaximumLength(1000);
            RuleFor(x => x.Shirt!.SizeChartImageUrl).Must(IsWebUrl)
                .When(x => !string.IsNullOrWhiteSpace(x.Shirt!.SizeChartImageUrl))
                .WithMessage("Ảnh bảng size phải là URL http/https hợp lệ.");
            RuleFor(x => x.Shirt!.SizeChartImageUrl).MaximumLength(1000);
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

        var apparel = new StoredEventApparel(request.Shirt, request.Bib);
        race.SetApparelJson(JsonSerializer.Serialize(apparel, JsonOptions));

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ApparelConfigUpdated, userId,
            "RaceEvent", race.Id, apparel, cancellationToken);

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib);
    }
}

/// <summary>Loại ảnh race-kit: shirt (ảnh áo 2 mặt), size-chart (ảnh bảng size), bib (mẫu BIB).</summary>
public sealed record CreateApparelUploadUrlCommand(
    Guid EventId,
    string Kind,
    string FileName,
    string ContentType,
    long SizeBytes) : IRequest<PresignedUpload>;

public sealed class CreateApparelUploadUrlCommandValidator
    : AbstractValidator<CreateApparelUploadUrlCommand>
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public static readonly IReadOnlySet<string> Kinds =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "shirt", "size-chart", "bib" };

    public static readonly IReadOnlySet<string> ImageTypes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public CreateApparelUploadUrlCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Kind).Must(kind => Kinds.Contains(kind ?? string.Empty))
            .WithMessage("kind không hợp lệ. Dùng: shirt | size-chart | bib.");
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.ContentType).Must(type => ImageTypes.Contains(type ?? string.Empty))
            .WithMessage("Chỉ nhận ảnh JPG, PNG hoặc WEBP.");
        RuleFor(x => x.SizeBytes).InclusiveBetween(1, MaxBytes)
            .WithMessage("Ảnh phải nhỏ hơn hoặc bằng 10 MB.");
    }
}

public sealed class CreateApparelUploadUrlCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IFileStorage storage)
    : IRequestHandler<CreateApparelUploadUrlCommand, PresignedUpload>
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(10);

    public async Task<PresignedUpload> Handle(
        CreateApparelUploadUrlCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var extension = request.ContentType.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg"
        };
        var folder = $"event-apparel/{race.Id:N}/{request.Kind.ToLowerInvariant()}";

        try
        {
            return await storage.CreatePresignedUploadAsync(
                "image" + extension, request.ContentType.ToLowerInvariant(), folder, Ttl, cancellationToken);
        }
        catch (NotSupportedException)
        {
            throw new DomainException(
                "Máy chủ chưa cấu hình Cloudflare R2 (Storage:Provider=R2) nên chưa tải ảnh trực tiếp được.");
        }
    }
}
