using System.Text.Json.Nodes;
using RaceDay.RfidGateway.Setup;

namespace RaceDay.RfidGateway.Organizer;

public sealed record PairingWorkflowResult(bool Saved, string? ReaderId, string Message, bool NeedsReissue);

/// <summary>
/// Đổi mã ghép rồi lưu JSON cùng dạng CLI. Không đưa mã hoặc khóa vào thông báo.
/// </summary>
public static class GatewayPairingWorkflow
{
    public static async Task<PairingWorkflowResult> CompleteAsync(
        JsonObject draft,
        string path,
        string code,
        Func<string, CancellationToken, Task<GatewayPairingRedeemResult>> redeem,
        Func<string, JsonObject, Exception?> trySave,
        CancellationToken cancellationToken)
    {
        var previousReader = GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId");
        var previousKey = GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey");
        GatewayPairingRedeemResult result;
        try
        {
            result = await redeem(code, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return new PairingWorkflowResult(false, null, "Đã hủy thao tác.", false);
        }
        catch (Exception)
        {
            return new PairingWorkflowResult(false, null, "Không đổi được mã ghép.", false);
        }

        if (!result.Succeeded
            || string.IsNullOrWhiteSpace(result.ReaderId)
            || string.IsNullOrWhiteSpace(result.ServiceKey)
            || !GatewayConfigRules.IsValidReaderId(result.ReaderId))
        {
            var message = result.Error;
            if (string.IsNullOrWhiteSpace(message) || message.Contains(code, StringComparison.Ordinal))
            {
                message = "Không đổi được mã ghép.";
            }

            return new PairingWorkflowResult(false, SafeReader(result.ReaderId), GatewayLog.Redact(message, code, result.ServiceKey), false);
        }

        var readerId = result.ReaderId.Trim();
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", readerId);
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", result.ServiceKey.Trim());
        EnsureTransportDefaults(draft);

        var errors = GatewayConfigLoader.Validate(draft);
        Exception? failure = null;
        if (errors.Count == 0)
        {
            try
            {
                failure = trySave(path, draft);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        }

        if (errors.Count == 0 && failure is null)
        {
            return new PairingWorkflowResult(true, readerId, $"Đã ghép và lưu cấu hình: {path}", false);
        }

        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", previousReader ?? "");
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", previousKey ?? "");
        var detail = errors.Count > 0
            ? string.Join(" ", errors)
            : GatewayLog.Redact(failure?.Message, code, result.ServiceKey);
        var messageText = string.Join(Environment.NewLine, new[]
        {
            "Đã đổi mã nhưng không lưu được file cấu hình. File cũ được giữ nguyên.",
            string.IsNullOrWhiteSpace(detail) ? null : detail,
            $"Khóa trước đó không còn dùng được. Hãy cấp lại mã ghép cho đầu đọc {readerId}."
        }.Where(line => !string.IsNullOrWhiteSpace(line)));
        return new PairingWorkflowResult(false, readerId, GatewayLog.Redact(messageText, code, result.ServiceKey), true);
    }

    public static void PrepareDraft(JsonObject draft, string baseUrl, string host, int port)
    {
        GatewayConfigLoader.SetString(draft, "Api", "BaseUrl", baseUrl.Trim());
        GatewayConfigLoader.SetString(draft, "Reader", "Host", host.Trim());
        GatewayConfigLoader.SetInt(draft, "Reader", "Port", port);
        EnsureTransportDefaults(draft);
    }

    public static JsonObject LoadOrCreate(string path)
    {
        if (File.Exists(path))
        {
            return GatewayConfigLoader.ReadObject(path);
        }

        return CreateUnpairedDraft();
    }

    /// <summary>
    /// Bản nháp chưa ghép. ReaderId và ServiceKey là chuỗi rỗng có mặt trong JSON,
    /// để merge với appsettings không kế thừa danh tính hoặc khóa demo.
    /// </summary>
    public static JsonObject CreateUnpairedDraft()
    {
        var draft = new JsonObject();
        GatewayConfigLoader.SetString(draft, "Api", "BaseUrl", "http://localhost:5080");
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", "");
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", "");
        GatewayConfigLoader.SetString(draft, "Reader", "Host", "");
        GatewayConfigLoader.SetInt(draft, "Reader", "Port", GatewayConfigRules.DefaultPort);
        EnsureTransportDefaults(draft);
        return draft;
    }

    private static void EnsureTransportDefaults(JsonObject draft)
    {
        if (string.IsNullOrWhiteSpace(GatewayConfigLoader.ReadString(draft, "Api", "TimingReadsPath")))
        {
            GatewayConfigLoader.SetString(draft, "Api", "TimingReadsPath", GatewayConfigLoader.DefaultTimingReadsPath);
        }

        if (string.IsNullOrWhiteSpace(GatewayConfigLoader.ReadString(draft, "Api", "ReadRequestsPath")))
        {
            GatewayConfigLoader.SetString(draft, "Api", "ReadRequestsPath", GatewayConfigLoader.DefaultReadRequestsPath);
        }

        if (GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "PollIntervalMs") is null)
        {
            GatewayConfigLoader.SetInt(draft, "Reader", "PollIntervalMs", GatewayConfigLoader.DefaultPollIntervalMs);
        }

        if (GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "RepeatSuppressSeconds") is null)
        {
            GatewayConfigLoader.SetInt(draft, "Reader", "RepeatSuppressSeconds", GatewayConfigLoader.DefaultRepeatSuppressSeconds);
        }
    }

    private static string? SafeReader(string? readerId) =>
        string.IsNullOrWhiteSpace(readerId) ? null : readerId.Trim();
}
