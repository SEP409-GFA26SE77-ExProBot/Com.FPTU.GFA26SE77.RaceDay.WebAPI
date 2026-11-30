namespace RaceDay.RfidGateway.Setup;

public static class ReaderIdentityWarnings
{
    public static IReadOnlyList<string> Find(string loadedPath, GatewayRuntimeOptions options)
    {
        var directory = Path.GetDirectoryName(loadedPath);
        if (string.IsNullOrEmpty(directory))
        {
            return [];
        }

        var warnings = new List<string>();
        foreach (var name in new[] { "start.json", "finish.json", "checkpoint1.json" })
        {
            var candidate = Path.Combine(directory, name);
            if (!File.Exists(candidate) || SamePath(candidate, loadedPath))
            {
                continue;
            }

            if (!GatewayConfigLoader.TryReadIdentity(candidate, out var readerId, out var host, out var port))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(readerId)
                && string.Equals(readerId, options.ReaderId, StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(
                    $"Cảnh báo: ReaderId '{options.ReaderId}' cũng nằm trong {name}. Hai process Gateway nên dùng ReaderId khác nhau.");
            }

            if (!string.IsNullOrWhiteSpace(host)
                && string.Equals(host, options.Host, StringComparison.OrdinalIgnoreCase)
                && port == options.Port)
            {
                warnings.Add($"Cảnh báo: {name} đang dùng cùng đầu đọc {options.Host}:{options.Port}.");
            }
        }

        return warnings;
    }

    private static bool SamePath(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);
}
