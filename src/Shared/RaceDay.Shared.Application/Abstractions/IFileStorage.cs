namespace RaceDay.Shared.Application.Abstractions;

public interface IFileStorage
{
    /// <summary>Stores a file and returns a public/relative URL plus the stored file name.</summary>
    Task<StoredFile> UploadAsync(
        Stream content,
        string fileName,
        string contentType,
        string folder,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Cấp URL ký sẵn (presigned PUT) để trình duyệt tải file thẳng lên storage (Cloudflare R2),
    /// không đi qua API. Storage không hỗ trợ (Local) ném <see cref="NotSupportedException"/>.
    /// </summary>
    Task<PresignedUpload> CreatePresignedUploadAsync(
        string fileName,
        string contentType,
        string folder,
        TimeSpan expiresIn,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Storage hiện tại không hỗ trợ tải trực tiếp (presigned URL).");
}

public sealed record StoredFile(string FileName, string FileUrl, string ContentType, long SizeBytes);

/// <summary>uploadUrl: PUT file với header Content-Type = contentType; fileUrl: URL công khai lưu vào DB.</summary>
public sealed record PresignedUpload(
    string UploadUrl,
    string FileUrl,
    string Key,
    string ContentType,
    DateTimeOffset ExpiresAtUtc);
