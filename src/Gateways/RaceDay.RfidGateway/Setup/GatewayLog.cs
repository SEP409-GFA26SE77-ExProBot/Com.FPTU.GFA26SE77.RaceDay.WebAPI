namespace RaceDay.RfidGateway.Setup;

public static class GatewayLog
{
    public static string Redact(string? message, params string?[] secrets)
    {
        if (string.IsNullOrEmpty(message))
        {
            return "";
        }

        var text = message;
        foreach (var secret in secrets)
        {
            if (string.IsNullOrWhiteSpace(secret) || secret.Trim().Length < 8)
            {
                continue;
            }

            text = text.Replace(secret.Trim(), "(đã ẩn)", StringComparison.Ordinal);
        }

        return text;
    }
}
