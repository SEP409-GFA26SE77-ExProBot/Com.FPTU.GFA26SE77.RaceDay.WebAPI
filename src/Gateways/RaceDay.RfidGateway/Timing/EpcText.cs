namespace RaceDay.RfidGateway.Timing;

public static class EpcText
{
    public static bool TryNormalize(string? epc, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(epc))
        {
            return false;
        }

        var hex = epc.Trim().Replace(" ", "", StringComparison.Ordinal).Replace(":", "", StringComparison.Ordinal);
        if (hex.Length < 4 || hex.Length % 2 != 0 || hex.Any(character => !Uri.IsHexDigit(character)))
        {
            return false;
        }

        normalized = hex.ToUpperInvariant();
        return true;
    }
}
