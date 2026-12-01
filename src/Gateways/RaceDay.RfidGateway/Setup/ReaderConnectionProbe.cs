using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.Setup;

public readonly record struct ReaderProbeResult(bool Connected, string Message);

/// <summary>
/// Mở TCP bằng <see cref="Ypd202Reader.ConnectAsync"/> rồi đóng ngay.
/// Không gọi inventory, không đổi công suất RF, không gửi timing.
/// </summary>
public static class ReaderConnectionProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(4);

    public static Task<ReaderProbeResult> ProbeAsync(string host, int port, CancellationToken cancellationToken) =>
        ProbeAsync(host, port, cancellationToken, ConnectReader, DefaultTimeout);

    public static async Task<ReaderProbeResult> ProbeAsync(
        string host,
        int port,
        CancellationToken cancellationToken,
        Func<string, int, CancellationToken, Task<IDisposable>> connect,
        TimeSpan timeout)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            using var connection = await connect(host, port, timeoutSource.Token);
            return new ReaderProbeResult(true, $"Connected — đã kết nối TCP tới {host}:{port}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new ReaderProbeResult(
                false,
                $"Failed — không kết nối được {host}:{port}. Hết thời gian chờ ({FormatTimeout(timeout)}).");
        }
        catch (Exception ex)
        {
            return new ReaderProbeResult(false, $"Failed — không kết nối được {host}:{port}. {ex.Message}");
        }
    }

    private static async Task<IDisposable> ConnectReader(string host, int port, CancellationToken cancellationToken) =>
        await Ypd202Reader.ConnectAsync(host, port, cancellationToken);

    private static string FormatTimeout(TimeSpan timeout)
    {
        if (timeout.TotalSeconds >= 1)
        {
            return $"{timeout.TotalSeconds:0.#} giây";
        }

        return $"{timeout.TotalMilliseconds:0} ms";
    }
}
