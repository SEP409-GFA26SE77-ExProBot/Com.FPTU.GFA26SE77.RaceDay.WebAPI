using System.Net.Http.Json;
using System.Text.Json;

namespace RaceDay.RfidGateway.Setup;

public sealed record GatewayPairingRedeemResult(bool Succeeded, string? ReaderId, string? ServiceKey, string? Error);

public static class GatewayPairingClient
{
    public const string RedeemPath = "/api/v1/race-monitoring/rfid/readers/pairing-codes/redeem";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<GatewayPairingRedeemResult> RedeemAsync(
        string baseUrl,
        string code,
        CancellationToken cancellationToken)
    {
        try
        {
            var root = baseUrl.Trim().TrimEnd('/');
            using var response = await Http.PostAsJsonAsync(
                root + RedeemPath,
                new RedeemBody(code),
                Json,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Failed();
            }

            var body = await response.Content.ReadFromJsonAsync<RedeemBodyResponse>(Json, cancellationToken);
            if (body is null
                || string.IsNullOrWhiteSpace(body.ReaderId)
                || string.IsNullOrWhiteSpace(body.ServiceKey))
            {
                return Failed();
            }

            return new GatewayPairingRedeemResult(true, body.ReaderId.Trim(), body.ServiceKey.Trim(), null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            return Failed();
        }
    }

    private static GatewayPairingRedeemResult Failed() =>
        new(false, null, null, "Không đổi được mã ghép.");

    private sealed record RedeemBody(string Code);

    private sealed record RedeemBodyResponse(string? ReaderId, string? ServiceKey);
}
