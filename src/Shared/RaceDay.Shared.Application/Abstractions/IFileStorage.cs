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

public interface IPrivateFileStorage
{
    Task PutAsync(string key, byte[] data, string mime, CancellationToken ct);
    Task<string?> DigestAsync(string key, CancellationToken ct);
    string SignGet(string key);
    Task DeleteAsync(string key, CancellationToken ct);
}

public sealed record StoredFile(string FileName, string FileUrl, string ContentType, long SizeBytes);
