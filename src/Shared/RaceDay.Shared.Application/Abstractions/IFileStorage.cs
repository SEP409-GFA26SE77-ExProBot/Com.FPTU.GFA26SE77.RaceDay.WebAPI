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
}

/// <summary>Kho riêng tư chỉ đọc và ghi qua API, không tạo được URL cho người ngoài.</summary>
public interface IPrivateByteStorage
{
    Task PutAsync(string key, byte[] data, string mime, CancellationToken ct);
    /// <summary>Null khi không có file.</summary>
    Task<byte[]?> ReadAsync(string key, CancellationToken ct);
    Task DeleteAsync(string key, CancellationToken ct);
}

public interface IPrivateFileStorage : IPrivateByteStorage
{
    Task<string?> DigestAsync(string key, CancellationToken ct);
    string SignGet(string key);
}

public sealed record StoredFile(string FileName, string FileUrl, string ContentType, long SizeBytes);
