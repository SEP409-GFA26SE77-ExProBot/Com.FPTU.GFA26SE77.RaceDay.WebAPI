using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Shared.Infrastructure.Storage;

/// <summary>
/// Kho riêng tư cho máy dev (Storage:Provider = Local). Nằm ngoài wwwroot nên web server không phục vụ file này.
/// </summary>
public sealed class LocalPrivateStorage(IConfiguration configuration, IHostEnvironment environment) : IPrivateByteStorage
{
    private string Root => configuration["Storage:LocalPrivateRoot"] is { Length: > 0 } root
        ? root : Path.Combine(environment.ContentRootPath, "private-uploads");

    public async Task PutAsync(string key, byte[] data, string mime, CancellationToken ct)
    {
        var path = PathOf(key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, data, ct);
    }

    public async Task<byte[]?> ReadAsync(string key, CancellationToken ct)
    {
        var path = PathOf(key);
        return File.Exists(path) ? await File.ReadAllBytesAsync(path, ct) : null;
    }

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        var path = PathOf(key);
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private string PathOf(string key)
    {
        var parts = key.Split('/');
        if (parts.Any(part => part.Length == 0 || part.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '-')))
            throw new ArgumentException("Invalid storage key.", nameof(key));
        return Path.Combine([Root, .. parts]);
    }
}
