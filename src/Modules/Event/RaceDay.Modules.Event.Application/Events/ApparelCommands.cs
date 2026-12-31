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

/// <summary>ShirtSizes: các size áo BTC cho VĐV chọn khi đăng ký. Null = BTC chưa cấu hình (form dùng bộ size mặc định).</summary>
public sealed record EventApparelDto(
    Guid EventId,
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib,
    IReadOnlyList<string>? ShirtSizes = null);

internal sealed record StoredEventApparel(
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib,
    IReadOnlyList<string>? ShirtSizes = null);

/// <summary>Size áo theo giải: chuẩn hoá khi BTC lưu và kiểm tra khi VĐV đăng ký.</summary>
public static class EventShirtSizes
{
    /// <summary>Bằng giới hạn cột ShirtSize của đơn đăng ký.</summary>
    public const int MaxLabelLength = 20;
    public const int MaxCount = 20;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static IReadOnlyList<string>? Normalize(IReadOnlyList<string>? sizes)
        => sizes?.Select(size => size.Trim()).ToArray();

    /// <summary>
    /// Trả về size đúng nhãn BTC đã đặt. Không chọn size thì hợp lệ; giải chưa cấu hình size thì nhận mọi giá trị.
    /// currentSize: size đã có trên đơn cũ, được giữ lại dù BTC đã bỏ size đó.
    /// </summary>
    public static string? Resolve(RaceEvent race, string? size, string? currentSize = null)
    {
        var picked = size?.Trim();
        if (string.IsNullOrEmpty(picked))
        {
            return null;
        }

        var allowed = JsonSerializer.Deserialize<StoredEventApparel>(race.ApparelJson, JsonOptions)?.ShirtSizes;
        if (allowed is null || string.Equals(picked, currentSize?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return picked;
        }

        return allowed.FirstOrDefault(x => string.Equals(x, picked, StringComparison.OrdinalIgnoreCase))
            ?? throw new DomainException(
                $"Giải không có size áo «{picked}». Vui lòng chọn một trong các size: {string.Join(", ", allowed)}.");
    }
}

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
        RaceEventStatus.InProgress,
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

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib, apparel.ShirtSizes);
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

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib, apparel.ShirtSizes);
    }
}

public sealed record ReplaceEventApparelCommand(
    Guid EventId,
    EventShirtDesignDto? Shirt,
    EventBibDesignDto? Bib,
    IReadOnlyList<string>? ShirtSizes = null) : IRequest<EventApparelDto>;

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

        When(x => x.ShirtSizes is not null, () =>
        {
            RuleFor(x => x.ShirtSizes!).Cascade(CascadeMode.Stop)
                .Must(sizes => sizes.Count is >= 1 and <= EventShirtSizes.MaxCount)
                .WithMessage($"Cần chọn từ 1 đến {EventShirtSizes.MaxCount} size áo.")
                .Must(sizes => sizes.All(size => !string.IsNullOrWhiteSpace(size)
                    && size.Trim().Length <= EventShirtSizes.MaxLabelLength))
                .WithMessage($"Tên size áo không được trống và tối đa {EventShirtSizes.MaxLabelLength} ký tự.")
                .Must(sizes => sizes.Select(size => size.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase).Count() == sizes.Count)
                .WithMessage("Các size áo không được trùng nhau.");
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

        // Client cũ không gửi shirtSizes: giữ danh sách size đang lưu.
        var shirtSizes = EventShirtSizes.Normalize(request.ShirtSizes)
            ?? JsonSerializer.Deserialize<StoredEventApparel>(race.ApparelJson, JsonOptions)?.ShirtSizes;
        var apparel = new StoredEventApparel(request.Shirt, request.Bib, shirtSizes);
        race.SetApparelJson(JsonSerializer.Serialize(apparel, JsonOptions));

        events.Update(race);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await EventAudit.PublishAsync(eventBus, EventAudit.ApparelConfigUpdated, userId,
            "RaceEvent", race.Id, apparel, cancellationToken);

        return new EventApparelDto(race.Id, apparel.Shirt, apparel.Bib, apparel.ShirtSizes);
    }
}

/// <summary>
/// Tải một ảnh race-kit qua API (giống luồng ảnh Photographer): API nhận file rồi đẩy lên storage (R2).
/// Kind: shirt (ảnh áo 2 mặt), size-chart (ảnh bảng size), bib (mẫu BIB). DB chỉ lưu FileUrl trả về.
/// </summary>
public sealed record UploadApparelImageCommand(
    Guid EventId,
    string Kind,
    Stream Content,
    string FileName,
    string ContentType,
    long SizeBytes) : IRequest<StoredFile>;

public sealed class UploadApparelImageCommandValidator
    : AbstractValidator<UploadApparelImageCommand>
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public static readonly IReadOnlySet<string> Kinds =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "shirt", "size-chart", "bib" };

    public static readonly IReadOnlySet<string> ImageTypes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "image/jpeg", "image/png", "image/webp" };

    public UploadApparelImageCommandValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.Kind).Must(kind => Kinds.Contains(kind ?? string.Empty))
            .WithMessage("Loại ảnh không hợp lệ. Dùng: shirt | size-chart | bib.");
        RuleFor(x => x.ContentType).Must(type => ImageTypes.Contains(type ?? string.Empty))
            .WithMessage("Chỉ nhận ảnh JPG, PNG hoặc WEBP.");
        RuleFor(x => x.SizeBytes).InclusiveBetween(1, MaxBytes)
            .WithMessage("Ảnh phải nhỏ hơn hoặc bằng 10 MB.");
    }
}

public sealed class UploadApparelImageCommandHandler(
    IRaceEventRepository events,
    ICurrentUserAccessor currentUser,
    IFileStorage storage)
    : IRequestHandler<UploadApparelImageCommand, StoredFile>
{
    public async Task<StoredFile> Handle(
        UploadApparelImageCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId ?? throw new DomainException("Cần đăng nhập.");
        var race = await events.GetByIdWithDetailsAsync(request.EventId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy giải.");

        if (!currentUser.IsAdmin && race.OrganizerUserId != userId)
        {
            throw new DomainException("Bạn không phải chủ giải này.");
        }

        var contentType = request.ContentType.ToLowerInvariant();
        var extension = contentType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            _ => ".jpg"
        };
        var folder = $"event-apparel/{race.Id:N}/{request.Kind.ToLowerInvariant()}";

        return await storage.UploadAsync(
            request.Content, "image" + extension, contentType, folder, cancellationToken);
    }
}
