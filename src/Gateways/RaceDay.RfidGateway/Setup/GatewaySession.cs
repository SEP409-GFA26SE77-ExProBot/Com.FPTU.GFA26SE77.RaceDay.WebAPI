using RaceDay.RfidGateway.Timing;
using RaceDay.RfidGateway.Ypd202;

namespace RaceDay.RfidGateway.Setup;

public sealed record GatewaySessionResult(int ExitCode, string? Message);

/// <summary>
/// Vòng YPD và client API dùng chung cho CLI và ứng dụng Organizer.
/// Hủy token thì vòng đọc thoát và đóng TCP trong finally của control loop.
/// Đầu đọc thật luôn chạy nhịp <see cref="Ypd202ReaderControlLoop.PollCadence"/>;
/// Reader:PollIntervalMs trong file cấu hình không đổi được nhịp này.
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
        Action<bool>? readerConnected = null,
        Func<bool>? allowCheckpointTiming = null,
        Action<AssignmentReadReport>? assignmentReport = null,
        IControlClock? clock = null,
        Action<CheckpointPowerReport>? powerReport = null,
        IOfflineTimingCapture? offlineTiming = null,
        TimeSpan? pollBudget = null,
        Func<LocalAssignmentOrder?>? localAssignment = null,
        HttpMessageHandler? httpHandler = null)
    {
        var ownsCommands = commands is null;
        var ownsTiming = timing is null;
        try
        {
            commands ??= new RfidCommandClient(options.BaseUrl, options.ReadRequestsPath, options.ServiceKey, httpHandler);
            timing ??= new TimingReadSender(options.BaseUrl, options.TimingReadsPath, options.ServiceKey, httpHandler);
            connect ??= token => Connect(options.Host, options.Port, token);
            var cadence = Ypd202ReaderControlLoop.PollCadence;
            var write = log ?? Console.WriteLine;
            write($"Nhịp đọc: nghỉ {cadence.TotalMilliseconds:0} ms sau mỗi chu kỳ.");
            if (options.PollInterval != cadence)
            {
                write(
                    $"Reader:PollIntervalMs = {options.PollInterval.TotalMilliseconds:0} trong cấu hình " +
                    "không áp dụng cho đầu đọc thật.");
            }

            await Ypd202ReaderControlLoop.RunAsync(
                connect,
                commands,
                timing,
                options.ReaderId,
                TimeSpan.FromSeconds(options.RepeatSuppressSeconds),
                cadence,
                maxPolls,
                cancellationToken,
                log,
                readerConnected,
                allowCheckpointTiming,
                clock,
                assignmentReport: assignmentReport,
                powerReport: powerReport,
                offlineTiming: offlineTiming,
                pollBudget: pollBudget,
                localAssignment: localAssignment);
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
