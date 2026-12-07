namespace RaceDay.RfidGateway.Organizer;

/// <summary>
/// Cùng điều kiện với dropdown BIB của WinForms: Confirmed, có số BIB, đúng cự ly khi đã chọn.
/// So khớp trạng thái không phân biệt hoa thường vì API trả "confirmed".
/// </summary>
public static class BibRosterRules
{
    public const string SelectableStatus = "confirmed";

    public static bool IsSelectable(RegistrationItem? row, Guid distanceId)
    {
        if (row is null)
        {
            return false;
        }

        if (!string.Equals(row.Status?.Trim(), SelectableStatus, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(row.BibNumber))
        {
            return false;
        }

        return distanceId == Guid.Empty || row.DistanceId == distanceId;
    }

    public static IReadOnlyList<OfflineBibRegistration> Select(IEnumerable<RegistrationItem>? rows, Guid distanceId)
    {
        var byRegistration = new Dictionary<Guid, OfflineBibRegistration>();
        foreach (var row in rows ?? [])
        {
            if (!IsSelectable(row, distanceId) || row.Id == Guid.Empty)
            {
                continue;
            }

            byRegistration[row.Id] = new OfflineBibRegistration
            {
                RegistrationId = row.Id,
                BibNumber = row.BibNumber!.Trim(),
                FullName = (row.FullName ?? "").Trim(),
                Status = row.Status!.Trim()
            };
        }

        return byRegistration.Values
            .OrderBy(item => item.BibNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.RegistrationId)
            .ToList();
    }
}
