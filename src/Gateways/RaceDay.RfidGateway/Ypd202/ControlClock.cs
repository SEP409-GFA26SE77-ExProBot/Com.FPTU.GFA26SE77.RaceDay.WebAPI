namespace RaceDay.RfidGateway.Ypd202;

/// <summary>
/// Đồng hồ của vòng đọc: mốc thời gian đơn điệu và khoảng nghỉ ngắt được bằng token.
/// Kiểm thử thay bằng đồng hồ giả để không chờ thật.
/// </summary>
public interface IControlClock
{
    TimeSpan Elapsed { get; }

    Task Delay(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class StopwatchControlClock : IControlClock
{
    private readonly System.Diagnostics.Stopwatch _watch = System.Diagnostics.Stopwatch.StartNew();

    public TimeSpan Elapsed => _watch.Elapsed;

    public Task Delay(TimeSpan delay, CancellationToken cancellationToken)
    {
        if (delay <= TimeSpan.Zero)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }

        return Task.Delay(delay, cancellationToken);
    }
}
