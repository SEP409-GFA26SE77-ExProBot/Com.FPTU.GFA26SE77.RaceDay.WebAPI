using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Staff;
using RaceDay.RfidGateway.Timing;

namespace RaceDay.RfidGateway;

public sealed class GatewayApplicationContext
{
    public TextReader Input { get; init; } = Console.In;
    public TextWriter Output { get; init; } = Console.Out;
    public TextWriter Error { get; init; } = Console.Error;
    public string BaseDirectory { get; init; } = AppContext.BaseDirectory;
    public string WorkingDirectory { get; init; } = Directory.GetCurrentDirectory();
    public Func<IConfiguration>? DefaultConfiguration { get; init; }

    public Func<string, int, CancellationToken, Task<ReaderProbeResult>> Probe { get; init; } =
        (host, port, cancellationToken) => ReaderConnectionProbe.ProbeAsync(host, port, cancellationToken);

    public Func<string, JsonObject, Exception?> TrySave { get; init; } = GatewayConfigStore.TrySave;

    public Func<string, string, CancellationToken, Task<GatewayPairingRedeemResult>> RedeemPairing { get; init; } =
        GatewayPairingClient.RedeemAsync;

    internal Func<GatewayRuntimeOptions, GatewayArguments, CancellationToken, Task<int>>? RunOverride { get; init; }

    public IConfiguration CreateDefaultConfiguration()
    {
        if (DefaultConfiguration is not null)
        {
            return DefaultConfiguration();
        }

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = [],
            ContentRootPath = BaseDirectory
        });
        return builder.Configuration;
    }
}

public static class GatewayApplication
{
    public static async Task<int> RunAsync(
        string[] args,
        GatewayApplicationContext? context = null,
        CancellationToken cancellationToken = default)
    {
        context ??= new GatewayApplicationContext();
        GatewayArguments arguments;
        try
        {
            arguments = GatewayArguments.Parse(args);
        }
        catch (ArgumentException ex)
        {
            context.Error.WriteLine(ex.Message);
            context.Error.WriteLine(GatewayArguments.Usage);
            return 2;
        }

        if (arguments.Help)
        {
            context.Output.WriteLine(GatewayArguments.Usage);
            return 0;
        }

        if (TryRejectStaffProfile(arguments.ConfigPath, context, out var staffCode))
        {
            return staffCode;
        }

        if (arguments.Setup)
        {
            return await RunSetupAsync(arguments, context, cancellationToken);
        }

        GatewayRuntimeOptions options;
        if (arguments.ConfigPath is null)
        {
            options = GatewayRuntimeOptions.FromConfiguration(context.CreateDefaultConfiguration());
        }
        else
        {
            try
            {
                var loaded = GatewayConfigLoader.Load(
                    arguments.ConfigPath,
                    context.BaseDirectory,
                    context.WorkingDirectory);
                foreach (var line in loaded.DescribeStartup())
                {
                    context.Output.WriteLine(line);
                }

                foreach (var warning in ReaderIdentityWarnings.Find(loaded.Path, loaded.Options))
                {
                    context.Error.WriteLine(warning);
                }

                context.Output.Flush();
                context.Error.Flush();

                options = loaded.Options;
            }
            catch (InvalidOperationException ex)
            {
                context.Error.WriteLine(ex.Message);
                return 2;
            }
        }

        if (context.RunOverride is not null)
        {
            return await context.RunOverride(options, arguments, cancellationToken);
        }

        return await RunGatewayAsync(arguments, options, context, cancellationToken);
    }

    private static bool TryRejectStaffProfile(string? configPath, GatewayApplicationContext context, out int code)
    {
        code = 0;
        if (string.IsNullOrWhiteSpace(configPath))
        {
            return false;
        }

        string path;
        try
        {
            path = GatewayConfigLoader.Resolve(
                configPath,
                context.BaseDirectory,
                context.WorkingDirectory,
                requireExists: true);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        JsonObject document;
        try
        {
            document = GatewayConfigLoader.ReadObject(path);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        if (!StaffProfileDocument.IsStaff(document))
        {
            return false;
        }

        context.Error.WriteLine("CLI không chạy hồ sơ Staff. Hãy dùng ứng dụng Race-staff.");
        code = 2;
        return true;
    }

    private static async Task<int> RunSetupAsync(
        GatewayArguments arguments,
        GatewayApplicationContext context,
        CancellationToken cancellationToken)
    {
        string targetPath;
        if (arguments.ConfigPath is not null)
        {
            try
            {
                targetPath = GatewayConfigLoader.Resolve(
                    arguments.ConfigPath,
                    context.BaseDirectory,
                    context.WorkingDirectory,
                    requireExists: false);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                context.Error.WriteLine(ex.Message);
                return 2;
            }
        }
        else
        {
            var selected = SelectTarget(context);
            if (selected is null)
            {
                return 0;
            }

            targetPath = selected;
        }

        JsonObject draft;
        var existed = File.Exists(targetPath);
        try
        {
            draft = existed
                ? GatewayConfigLoader.ReadObject(targetPath)
                : GatewayConfigLoader.CreateNewDraft(targetPath, context.BaseDirectory);
        }
        catch (InvalidOperationException ex)
        {
            context.Error.WriteLine(ex.Message);
            if (existed)
            {
                context.Error.WriteLine("Không ghi đè file cấu hình này.");
            }

            return 2;
        }

        return await SetupWizard.RunAsync(draft, targetPath, existed, context, cancellationToken);
    }

    private static string? SelectTarget(GatewayApplicationContext context)
    {
        var output = context.Output;
        var input = context.Input;
        output.WriteLine("Chọn cấu hình Gateway:");
        output.WriteLine("  1. START (start.json)");
        output.WriteLine("  2. FINISH (finish.json)");
        output.WriteLine("  3. Checkpoint 1 (checkpoint1.json)");
        output.WriteLine("  4. Đường dẫn khác");
        output.WriteLine("  5. Hủy");
        output.Write("Chọn (1-5): ");
        output.Flush();
        var choice = input.ReadLine();
        if (choice is null || choice.Trim() is "5" or "q" or "/huy")
        {
            output.WriteLine("Đã hủy. Chưa tạo file cấu hình.");
            return null;
        }

        switch (choice.Trim())
        {
            case "1":
                return Path.Combine(context.BaseDirectory, "start.json");
            case "2":
                return Path.Combine(context.BaseDirectory, "finish.json");
            case "3":
                return Path.Combine(context.BaseDirectory, "checkpoint1.json");
            case "4":
                output.Write("Đường dẫn file cấu hình: ");
                output.Flush();
                var path = input.ReadLine();
                if (string.IsNullOrWhiteSpace(path))
                {
                    output.WriteLine("Đã hủy. Chưa tạo file cấu hình.");
                    return null;
                }

                try
                {
                    return GatewayConfigLoader.Resolve(
                        path.Trim(),
                        context.BaseDirectory,
                        context.WorkingDirectory,
                        requireExists: false);
                }
                catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
                {
                    context.Error.WriteLine(ex.Message);
                    output.WriteLine("Đã hủy. Chưa tạo file cấu hình.");
                    return null;
                }
            default:
                output.WriteLine("Chọn số từ 1 đến 5.");
                output.WriteLine("Đã hủy. Chưa tạo file cấu hình.");
                return null;
        }
    }

    private static async Task<int> RunGatewayAsync(
        GatewayArguments arguments,
        GatewayRuntimeOptions options,
        GatewayApplicationContext context,
        CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cts.Cancel();
        };

        using var sender = new TimingReadSender(options.BaseUrl, options.TimingReadsPath, options.ServiceKey);
        try
        {
            if (arguments.Source == GatewayArguments.Test)
            {
                var scripted = await TimingGatewayLoop.RunAsync(
                    new ScriptedTimingSource(arguments.BuildTestReads(options.ReaderId)),
                    sender,
                    TimeSpan.Zero,
                    stopOnRejection: true,
                    cts.Token);
                return scripted.Rejected > 0 ? 1 : 0;
            }

            var session = await GatewaySession.RunAsync(
                options,
                cts.Token,
                log: null,
                maxPolls: arguments.Polls,
                timing: sender);
            if (session.Message is not null)
            {
                (session.ExitCode == 0 ? context.Output : context.Error).WriteLine(session.Message);
            }

            return session.ExitCode;
        }
        catch (OperationCanceledException)
        {
            context.Output.WriteLine("Đã dừng RFID Gateway.");
            return 0;
        }
        catch (Exception ex)
        {
            context.Error.WriteLine(GatewayLog.Redact(ex.Message, options.ServiceKey));
            return 1;
        }
    }
}
