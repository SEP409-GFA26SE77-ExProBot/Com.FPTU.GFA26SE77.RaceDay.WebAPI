using System.Net.Sockets;

namespace RaceDay.RfidGateway.Ypd202;

public interface IYpd202Session : IDisposable
{
    Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken);

    Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken, TimeSpan budget)
        => InventoryOnceAsync(cancellationToken);

    /// <summary>
    /// <paramref name="holdFirstValidEpc"/> chỉ dùng cho phiên gán.
    /// Checkpoint gọi overload không cờ và vẫn đọc hết lượt.
    /// </summary>
    Task<Ypd202InventoryResult> InventoryOnceAsync(
        CancellationToken cancellationToken,
        TimeSpan budget,
        bool holdFirstValidEpc)
        => InventoryOnceAsync(cancellationToken, budget);
}

/// <summary>
/// TCP client của YPD-202/R200. Chỉ inventory.
/// Không triển khai <see cref="IRfPowerSession"/>: mã lệnh và đơn vị công suất chưa được xác minh trên đầu đọc demo.
/// </summary>
public sealed class Ypd202Reader : IYpd202Session
{
    /// <summary>Thời gian chờ nối TCP. Không phụ thuộc nhịp đọc.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(4);

    private readonly TcpClient? _tcp;
    private readonly Stream _stream;
    private readonly Func<bool> _dataAvailable;
    private readonly List<byte> _pending = [];
    private bool _faulted;
    private int _commandPending;

    private Ypd202Reader(TcpClient tcp)
    {
        _tcp = tcp;
        var stream = tcp.GetStream();
        _stream = stream;
        _dataAvailable = () => stream.DataAvailable;
    }

    internal Ypd202Reader(Stream stream, Func<bool> dataAvailable)
    {
        _stream = stream;
        _dataAvailable = dataAvailable;
    }

    public static async Task<Ypd202Reader> ConnectAsync(
        string host,
        int port,
        CancellationToken cancellationToken)
    {
        var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ConnectTimeout);
        try
        {
            await client.ConnectAsync(host, port, timeout.Token);
            return new Ypd202Reader(client);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Hết giờ nối không phải lệnh dừng. Báo thành lỗi để vòng lặp thử lại thay vì thoát.
            client.Dispose();
            throw new TimeoutException(
                $"Không nối được TCP tới đầu đọc trong {ConnectTimeout.TotalSeconds:0} giây.");
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public Task<Ypd202InventoryResult> InventoryOnceAsync(CancellationToken cancellationToken) =>
        InventoryOnceAsync(cancellationToken, Ypd202InventoryExchange.DefaultBudget, holdFirstValidEpc: false);

    public Task<Ypd202InventoryResult> InventoryOnceAsync(
        CancellationToken cancellationToken,
        TimeSpan budget) =>
        InventoryOnceAsync(cancellationToken, budget, holdFirstValidEpc: false);

    public async Task<Ypd202InventoryResult> InventoryOnceAsync(
        CancellationToken cancellationToken,
        TimeSpan budget,
        bool holdFirstValidEpc)
    {
        EnsureReady();
        if (Interlocked.CompareExchange(ref _commandPending, 1, 0) != 0)
        {
            // Một kết nối chỉ có một lệnh inventory chờ phản hồi.
            throw new InvalidOperationException("Đầu đọc đang có một lệnh inventory chờ phản hồi.");
        }

        try
        {
            return await Ypd202InventoryExchange.ReadAsync(
                _stream,
                _pending,
                budget,
                _dataAvailable,
                cancellationToken,
                holdFirstValidEpc);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            _faulted = true;
            throw;
        }
        finally
        {
            Volatile.Write(ref _commandPending, 0);
        }
    }

    public void Dispose()
    {
        _stream.Dispose();
        _tcp?.Dispose();
    }

    private void EnsureReady()
    {
        if (_faulted)
        {
            throw new IOException("Đầu đọc đang ở trạng thái Faulted.");
        }
    }
}
