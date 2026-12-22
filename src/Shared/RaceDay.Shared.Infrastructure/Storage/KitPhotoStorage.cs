using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Shared.Infrastructure.Storage;

internal sealed class R2KitPhotoStorage(IConfiguration configuration) : IKitPhotoStorage, IDisposable
{
    private readonly Lazy<IAmazonS3> _client = new(() => CloudflareR2FileStorage.CreateClient(configuration));

    private string Bucket
    {
        get
        {
            var bucket = configuration["Storage:R2:KitPhotosBucket"];
            if (string.IsNullOrWhiteSpace(bucket))
                bucket = configuration["Storage:R2:Bucket"];
            if (string.IsNullOrWhiteSpace(bucket))
                throw new InvalidOperationException("Storage:R2:KitPhotosBucket or Storage:R2:Bucket is required.");
            return bucket.Trim();
        }
    }

    private static string ObjectKey(Guid key) => $"kit-photos/{key:N}";

    public async Task SaveAsync(Guid key, byte[] photo, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(photo, writable: false);
        await _client.Value.PutObjectAsync(new PutObjectRequest
        {
            BucketName = Bucket, Key = ObjectKey(key), InputStream = stream,
            ContentType = "application/octet-stream", DisablePayloadSigning = true
        }, cancellationToken);
    }

    public async Task<byte[]?> ReadAsync(Guid key, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _client.Value.GetObjectAsync(Bucket, ObjectKey(key), cancellationToken);
            using var stream = new MemoryStream();
            await response.ResponseStream.CopyToAsync(stream, cancellationToken);
            return stream.ToArray();
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(Guid key, CancellationToken cancellationToken) =>
        _ = await _client.Value.DeleteObjectAsync(Bucket, ObjectKey(key), cancellationToken);

    public void Dispose()
    {
        if (_client.IsValueCreated) _client.Value.Dispose();
    }
}
