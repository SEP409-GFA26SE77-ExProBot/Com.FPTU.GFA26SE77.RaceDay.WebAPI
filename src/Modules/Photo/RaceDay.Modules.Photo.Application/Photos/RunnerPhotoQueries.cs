using MediatR;
using RaceDay.Modules.Photo.Application.Abstractions;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Photo.Application.Photos;

/// <summary>Công khai: chỉ trả ảnh đã publish (IsSearchable). Hỗ trợ tìm 1 BIB hoặc nhiều BIB (nhóm đăng ký chung giải).</summary>
public sealed record SearchPhotosQuery(
    Guid EventId,
    string? Bib,
    int Page = 1,
    int PageSize = 50,
    IReadOnlyList<string>? Bibs = null) : IRequest<PagedPhotosDto>;

public sealed class SearchPhotosQueryHandler(
    IPhotoAssetRepository photos) : IRequestHandler<SearchPhotosQuery, PagedPhotosDto>
{
    private const int MaxGroupBibs = 25;

    public async Task<PagedPhotosDto> Handle(
        SearchPhotosQuery request,
        CancellationToken cancellationToken)
    {
        var rawTokens = new List<string>();
        if (!string.IsNullOrWhiteSpace(request.Bib))
        {
            rawTokens.AddRange(
                request.Bib.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        if (request.Bibs is { Count: > 0 })
        {
            foreach (var item in request.Bibs)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    rawTokens.AddRange(
                        item.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                }
            }
        }

        var normalizedBibs = rawTokens
            .Select(b => b.Trim().ToUpperInvariant())
            .Where(b => b.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (normalizedBibs.Count == 0)
        {
            throw new DomainException("Thiếu số BIB.");
        }

        if (normalizedBibs.Count > MaxGroupBibs)
        {
            throw new DomainException($"Tối đa {MaxGroupBibs} số BIB mỗi lần tra cứu nhóm.");
        }

        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var skip = (page - 1) * pageSize;

        int total;
        IReadOnlyList<Domain.PhotoAsset> items;
        if (normalizedBibs.Count == 1)
        {
            var bib = normalizedBibs[0];
            total = await photos.CountSearchByEventAndBibAsync(
                request.EventId, bib, cancellationToken);
            items = await photos.SearchByEventAndBibAsync(
                request.EventId, bib, skip, pageSize, cancellationToken);
        }
        else
        {
            total = await photos.CountSearchByEventAndBibsAsync(
                request.EventId, normalizedBibs, cancellationToken);
            items = await photos.SearchByEventAndBibsAsync(
                request.EventId, normalizedBibs, skip, pageSize, cancellationToken);
        }

        return new PagedPhotosDto(
            items.Select(PhotoDtoMapper.ToListItem).ToList(),
            page,
            pageSize,
            total);
    }
}

public sealed record GetPhotoDetailQuery(Guid PhotoId) : IRequest<PhotoDetailDto>;

public sealed class GetPhotoDetailQueryHandler(
    IPhotoAssetRepository photos) : IRequestHandler<GetPhotoDetailQuery, PhotoDetailDto>
{
    public async Task<PhotoDetailDto> Handle(
        GetPhotoDetailQuery request,
        CancellationToken cancellationToken)
    {
        var photo = await photos.GetByIdWithTagsAsync(request.PhotoId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy ảnh.");

        if (!photo.IsSearchable)
        {
            throw new DomainException("Ảnh chưa sẵn sàng để xem.");
        }

        return PhotoDtoMapper.ToDetail(photo);
    }
}

public sealed record GetPublicPhotoShareQuery(Guid PhotoId) : IRequest<PublicPhotoShareDto?>;

public sealed class GetPublicPhotoShareQueryHandler(
    IPhotoAssetRepository photos) : IRequestHandler<GetPublicPhotoShareQuery, PublicPhotoShareDto?>
{
    public async Task<PublicPhotoShareDto?> Handle(
        GetPublicPhotoShareQuery request,
        CancellationToken cancellationToken)
    {
        var photo = await photos.GetByIdWithTagsAsync(request.PhotoId, cancellationToken);
        if (photo is null || !photo.IsSearchable)
        {
            return null;
        }

        var bibs = photo.Tags
            .Select(t => t.BibNormalized)
            .Where(b => !string.IsNullOrWhiteSpace(b))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new PublicPhotoShareDto(photo.Id, photo.EventId, photo.Url, bibs);
    }
}

public sealed record GetPublicPhotoEventIdsQuery : IRequest<IReadOnlyList<Guid>>;

public sealed class GetPublicPhotoEventIdsQueryHandler(
    IPhotoAssetRepository photos) : IRequestHandler<GetPublicPhotoEventIdsQuery, IReadOnlyList<Guid>>
{
    public Task<IReadOnlyList<Guid>> Handle(
        GetPublicPhotoEventIdsQuery request,
        CancellationToken cancellationToken)
        => photos.ListSearchableEventIdsAsync(cancellationToken);
}

public sealed record DownloadPhotoQuery(Guid PhotoId) : IRequest<PhotoDownloadDto>;

public sealed record PhotoDownloadDto(
    byte[] Content,
    string ContentType,
    string FileName);

public sealed class DownloadPhotoQueryHandler(
    IPhotoAssetRepository photos,
    IPhotoContentFetcher contentFetcher) : IRequestHandler<DownloadPhotoQuery, PhotoDownloadDto>
{
    public async Task<PhotoDownloadDto> Handle(
        DownloadPhotoQuery request,
        CancellationToken cancellationToken)
    {
        var photo = await photos.GetByIdWithTagsAsync(request.PhotoId, cancellationToken)
            ?? throw new DomainException("Không tìm thấy ảnh.");

        if (!photo.IsSearchable)
        {
            throw new DomainException("Ảnh chưa sẵn sàng để tải.");
        }

        var fetched = await contentFetcher.FetchAsync(photo.Url, cancellationToken);
        var ext = Path.GetExtension(photo.OriginalFileName ?? "");
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = GuessExtension(fetched.ContentType);
        }

        var bib = photo.Tags
            .Select(t => t.BibNormalized)
            .FirstOrDefault(b => !string.IsNullOrWhiteSpace(b));
        var fileName = string.IsNullOrWhiteSpace(bib)
            ? $"raceday-photo-{photo.Id:N}{ext}"
            : $"raceday-bib-{bib}{ext}";

        var contentType = string.IsNullOrWhiteSpace(fetched.ContentType)
            ? (photo.ContentType ?? "application/octet-stream")
            : fetched.ContentType;

        return new PhotoDownloadDto(fetched.Content, contentType, fileName);
    }

    private static string GuessExtension(string contentType) =>
        contentType.ToLowerInvariant() switch
        {
            "image/jpeg" or "image/jpg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg"
        };
}
