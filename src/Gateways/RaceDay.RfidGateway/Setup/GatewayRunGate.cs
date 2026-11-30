namespace RaceDay.RfidGateway.Setup;

/// <summary>Chặn hai vòng Gateway cùng một file cấu hình hoặc cùng ReaderId trong một process.</summary>
public sealed class GatewayRunGate
{
    private readonly object _sync = new();
    private readonly List<Entry> _running = [];

    public bool TryEnter(string configPath, string readerId, out string reason)
    {
        var path = Path.GetFullPath(configPath);
        var reader = readerId.Trim();
        lock (_sync)
        {
            foreach (var entry in _running)
            {
                if (string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase))
                {
                    reason = "Cấu hình này đang chạy. Hãy dừng Gateway trước khi chạy lại.";
                    return false;
                }

                if (reader.Length > 0
                    && string.Equals(entry.ReaderId, reader, StringComparison.OrdinalIgnoreCase))
                {
                    reason = $"ReaderId {reader} đang chạy trong ứng dụng. Hãy dừng Gateway trước.";
                    return false;
                }
            }

            _running.Add(new Entry(path, reader));
            reason = "";
            return true;
        }
    }

    public void Exit(string configPath)
    {
        var path = Path.GetFullPath(configPath);
        lock (_sync)
        {
            _running.RemoveAll(entry => string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed record Entry(string Path, string ReaderId);
}
