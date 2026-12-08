using Microsoft.Extensions.Configuration;

namespace RaceDay.RfidGateway.Setup;

public sealed record GatewayRuntimeOptions(
    string BaseUrl,
    string ServiceKey,
    string TimingReadsPath,
    string ReadRequestsPath,
    string ReaderId,
    string Host,
    int Port,
    TimeSpan PollInterval,
    int RepeatSuppressSeconds)
{
    public static GatewayRuntimeOptions FromConfiguration(IConfiguration configuration)
    {
        var baseUrl = Required(configuration, "Api:BaseUrl");
        var serviceKey = Required(configuration, "Api:ServiceKey");
        var timingReadsPath = configuration["Api:TimingReadsPath"] ?? GatewayConfigLoader.DefaultTimingReadsPath;
        var readRequestsPath = configuration["Api:ReadRequestsPath"] ?? GatewayConfigLoader.DefaultReadRequestsPath;
        var readerId = Required(configuration, "Reader:ReaderId");
        var host = Required(configuration, "Reader:Host");
        var port = int.Parse(Required(configuration, "Reader:Port"));
        var pollInterval = TimeSpan.FromMilliseconds(int.Parse(configuration["Reader:PollIntervalMs"] ?? "1200"));
        var suppressSeconds = int.Parse(configuration["Reader:RepeatSuppressSeconds"] ?? "15");
        return new GatewayRuntimeOptions(
            baseUrl,
            serviceKey,
            timingReadsPath,
            readRequestsPath,
            readerId,
            host,
            port,
            pollInterval,
            suppressSeconds);
    }

    public static string Required(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Thiếu cấu hình {key}.");
        }

        return value.Trim();
    }
}
