using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.Setup;

public sealed record GatewaySessionResult(int ExitCode, string? Message);

/// <summary>
/// Vòng YPD và client API dùng chung cho CLI và ứng dụng Organizer.
/// Hủy token thì vòng đọc thoát và đóng TCP trong finally của control loop.
/// </summary>
public static class GatewaySession
{
    public static async Task<GatewaySessionResult> RunAsync(
        GatewayRuntimeOptions options,
        CancellationToken cancellationToken,
        Action<string>? log = null,
        int? maxPolls = null,
        Func<CancellationToken, Task<IYpd202Session>>? connect = null,
        IRfidCommandClient? commands = null,
        ITimingReadSender? timing = null,
        Action<bool>? readerConnected = null)
    {
        var ownsCommands = commands is null;
        var ownsTiming = timing is null;
        try
        {
            commands ??= new RfidCommandClient(options.BaseUrl, options.ReadRequestsPath, options.ServiceKey);
            timing ??= new TimingReadSender(options.BaseUrl, options.TimingReadsPath, options.ServiceKey);
            connect ??= token => Connect(options.Host, options.Port, token);
            await Ypd202ReaderControlLoop.RunAsync(
                connect,
                commands,
                timing,
                options.ReaderId,
                TimeSpan.FromSeconds(options.RepeatSuppressSeconds),
                options.PollInterval,
                maxPolls,
                cancellationToken,
                log,
                readerConnected);
            return new GatewaySessionResult(0, null);
        }
        catch (OperationCanceledException)
        {
            return new GatewaySessionResult(0, "Đã dừng RFID Gateway.");
        }
        catch (Exception ex)
        {
            return new GatewaySessionResult(1, GatewayLog.Redact(ex.Message, options.ServiceKey));
        }
        finally
        {
            if (ownsCommands && commands is IDisposable commandsDisposable)
            {
                commandsDisposable.Dispose();
            }

            if (ownsTiming && timing is IDisposable timingDisposable)
            {
                timingDisposable.Dispose();
            }
        }
    }

    private static async Task<IYpd202Session> Connect(string host, int port, CancellationToken cancellationToken) =>
        await Ypd202Reader.ConnectAsync(host, port, cancellationToken);
}
