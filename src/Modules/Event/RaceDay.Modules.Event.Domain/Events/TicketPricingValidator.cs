using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Event.Domain.Events;

/// <summary>
/// Ràng buộc khoảng ngày các đợt giá vé (ticketPricing JSON) theo lịch mở/đóng đăng ký của giải (theo ngày lịch Việt Nam).
/// Dùng chung cho RaceEvent.SetRegistrationWindow, UpdateDraftRaceEventCommand và ReplaceEventDistancesCommand.
/// </summary>
public static class TicketPricingValidator
{
    public static (DateOnly OpenDate, DateOnly CloseDate)? GetRegistrationDateWindow(
        DateTime? registrationOpensAtUtc,
        DateTime? registrationClosesAtUtc)
    {
        if (!registrationOpensAtUtc.HasValue || !registrationClosesAtUtc.HasValue)
            return null;

        var openDate = DateOnly.FromDateTime(ToVietnamLocal(registrationOpensAtUtc.Value));
        var closeDate = DateOnly.FromDateTime(ToVietnamLocal(registrationClosesAtUtc.Value));
        return (openDate, closeDate);
    }

    public static bool HasConfiguredPricingDates(string? ticketPricingJson)
    {
        if (string.IsNullOrWhiteSpace(ticketPricingJson) || ticketPricingJson.Trim() == "{}")
            return false;

        try
        {
            using var doc = JsonDocument.Parse(ticketPricingJson);
            var groups = ExtractDistancePricingGroups(doc.RootElement);
            return groups.Any(g => g.Types.Any(t =>
                !string.IsNullOrWhiteSpace(t.RawFrom)
                || !string.IsNullOrWhiteSpace(t.RawTo)
                || !t.IsRegular));
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// Xóa dateFrom/dateTo của mọi loại giá vé (giữ key, tên, giá). Dùng khi BTC chọn lại ngày mở đăng ký:
    /// khoảng ngày cũ không còn khớp lịch mới nên BTC phải nhập lại ở trang Cự ly &amp; giá vé.
    /// Trả về null khi không có ngày nào để xóa.
    /// </summary>
    public static string? ClearPricingDates(string? ticketPricingJson)
    {
        if (!HasConfiguredPricingDates(ticketPricingJson))
            return null;

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(ticketPricingJson!);
        }
        catch (JsonException)
        {
            return null;
        }

        if (root is not JsonObject rootObj)
            return null;

        var cleared = false;

        void ClearTypes(JsonObject owner)
        {
            foreach (var name in new[] { "types", "phases" })
            {
                if (owner[name] is not JsonArray arr) continue;
                foreach (var item in arr)
                {
                    if (item is not JsonObject type) continue;
                    cleared |= type.Remove("dateFrom");
                    cleared |= type.Remove("dateTo");
                }
            }
        }

        if (rootObj["byDistanceName"] is JsonObject byName)
        {
            foreach (var (_, group) in byName)
            {
                if (group is JsonObject groupObj)
                    ClearTypes(groupObj);
            }
        }
        else
        {
            ClearTypes(rootObj);
        }

        return cleared ? rootObj.ToJsonString() : null;
    }

    public static void Validate(
        string? ticketPricingJson,
        DateTime? registrationOpensAtUtc,
        DateTime? registrationClosesAtUtc,
        bool requireRegistrationWindow)
    {
        var window = GetRegistrationDateWindow(registrationOpensAtUtc, registrationClosesAtUtc);

        if (requireRegistrationWindow && window is null)
        {
            throw new DomainException(
                "Vui lòng thiết lập đầy đủ thời điểm mở và đóng đăng ký ở mục Thông tin cơ bản trước khi cấu hình cự ly và giá vé.");
        }

        if (string.IsNullOrWhiteSpace(ticketPricingJson) || ticketPricingJson.Trim() == "{}")
            return;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(ticketPricingJson);
        }
        catch (JsonException)
        {
            throw new DomainException("Cấu hình giá vé (ticketPricing) không đúng định dạng JSON.");
        }

        using (doc)
        {
            var groups = ExtractDistancePricingGroups(doc.RootElement);
            if (groups.Count == 0)
                return;

            var hasAnyDatedOrSpecialType = groups.Any(g => g.Types.Any(t =>
                !string.IsNullOrWhiteSpace(t.RawFrom)
                || !string.IsNullOrWhiteSpace(t.RawTo)
                || !t.IsRegular));

            if (window is null)
            {
                if (hasAnyDatedOrSpecialType)
                {
                    throw new DomainException(
                        "Giải đã có đợt giá vé áp dụng theo ngày — không thể xóa thời điểm mở/đóng đăng ký.");
                }

                return;
            }

            var (regOpen, regClose) = window.Value;
            var windowLabel = $"{regOpen:dd/MM/yyyy} – {regClose:dd/MM/yyyy}";

            foreach (var group in groups)
            {
                var prefix = string.IsNullOrWhiteSpace(group.DistanceLabel) ? string.Empty : $"{group.DistanceLabel}: ";
                var regular = group.Types.FirstOrDefault(t => t.IsRegular);
                var requiresRegularDates = group.Types.Any(t => !t.IsRegular && (t.IsEarly || t.IsLate));
                var seenKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                DateOnly? regularFrom = null;
                DateOnly? regularTo = null;
                decimal regularPrice = regular?.Price ?? group.BasePrice;

                if (regular is not null)
                {
                    var (rf, rt) = ParseAndValidateDates(
                        regular,
                        prefix,
                        isRequired: requiresRegularDates,
                        regOpen,
                        regClose,
                        windowLabel);
                    regularFrom = rf;
                    regularTo = rt;
                }

                foreach (var type in group.Types)
                {
                    var normalizedKey = type.Key.Trim();
                    if (string.IsNullOrWhiteSpace(normalizedKey) || string.IsNullOrWhiteSpace(type.Name))
                    {
                        throw new DomainException($"{prefix}Nhập đầy đủ tên và key cho loại giá vé.");
                    }

                    if (!seenKeys.Add(normalizedKey))
                    {
                        throw new DomainException($"{prefix}Key các loại giá vé không được trùng nhau ({normalizedKey}).");
                    }

                    if (type.Price < 0 || type.Price > 100_000_000m)
                    {
                        throw new DomainException($"{prefix}{type.Name}: Giá vé phải từ 0 đến 100.000.000 VND.");
                    }

                    if (type.IsRegular)
                        continue;

                    var (from, to) = ParseAndValidateDates(
                        type,
                        prefix,
                        isRequired: true,
                        regOpen,
                        regClose,
                        windowLabel);

                    if (type.IsEarly)
                    {
                        if (type.Price >= regularPrice)
                        {
                            throw new DomainException($"{prefix}{type.Name}: Key chứa early phải có giá thấp hơn Regular.");
                        }

                        if (!regularFrom.HasValue || !regularTo.HasValue)
                        {
                            throw new DomainException($"{prefix}Cần nhập khoảng ngày Regular hợp lệ trước khi thiết lập đợt early.");
                        }

                        if (to!.Value >= regularFrom.Value)
                        {
                            throw new DomainException($"{prefix}{type.Name}: Đợt early phải kết thúc trước ngày bắt đầu Regular.");
                        }
                    }

                    if (type.IsLate)
                    {
                        if (type.Price <= regularPrice)
                        {
                            throw new DomainException($"{prefix}{type.Name}: Key chứa late phải có giá cao hơn Regular.");
                        }

                        if (!regularFrom.HasValue || !regularTo.HasValue)
                        {
                            throw new DomainException($"{prefix}Cần nhập khoảng ngày Regular hợp lệ trước khi thiết lập đợt late.");
                        }

                        if (from!.Value <= regularTo.Value)
                        {
                            throw new DomainException($"{prefix}{type.Name}: Đợt late phải bắt đầu sau ngày kết thúc Regular.");
                        }
                    }
                }
            }
        }
    }

    private static (DateOnly? From, DateOnly? To) ParseAndValidateDates(
        ParsedPriceType type,
        string prefix,
        bool isRequired,
        DateOnly regOpen,
        DateOnly regClose,
        string windowLabel)
    {
        var hasFrom = !string.IsNullOrWhiteSpace(type.RawFrom);
        var hasTo = !string.IsNullOrWhiteSpace(type.RawTo);

        if (!hasFrom && !hasTo)
        {
            if (isRequired)
            {
                throw new DomainException(
                    type.IsRegular
                        ? $"{prefix}Nhập khoảng ngày Regular (trong {windowLabel}) để thiết lập thứ tự Early → Regular → Late."
                        : $"{prefix}{type.Name}: Nhập đầy đủ ngày bắt đầu và ngày kết thúc (trong {windowLabel}).");
            }

            return (null, null);
        }

        if (hasFrom != hasTo)
        {
            throw new DomainException($"{prefix}{type.Name}: Cần nhập đầy đủ cả ngày bắt đầu và ngày kết thúc.");
        }

        if (!TryParseDate(type.RawFrom!, out var from) || !TryParseDate(type.RawTo!, out var to))
        {
            throw new DomainException($"{prefix}{type.Name}: Ngày áp dụng không hợp lệ (định dạng YYYY-MM-DD).");
        }

        if (from > to)
        {
            throw new DomainException($"{prefix}{type.Name}: Ngày kết thúc phải từ ngày bắt đầu trở đi.");
        }

        if (from < regOpen || to > regClose)
        {
            throw new DomainException(
                $"{prefix}{type.Name} ({from:dd/MM/yyyy} – {to:dd/MM/yyyy}) nằm ngoài thời gian mở bán vé của giải ({windowLabel}).");
        }

        return (from, to);
    }

    private static List<ParsedDistancePricing> ExtractDistancePricingGroups(JsonElement root)
    {
        var groups = new List<ParsedDistancePricing>();

        if (root.ValueKind != JsonValueKind.Object)
            return groups;

        if (root.TryGetProperty("byDistanceName", out var byName) && byName.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in byName.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object) continue;
                var basePrice = ReadDecimal(prop.Value, "basePrice") ?? 0m;
                var types = new List<ParsedPriceType>();
                if (TryGetArray(prop.Value, "types", out var arr) || TryGetArray(prop.Value, "phases", out arr))
                {
                    foreach (var item in arr.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object) continue;
                        var key = ReadString(item, "key") ?? string.Empty;
                        var name = ReadString(item, "name") ?? string.Empty;
                        types.Add(new ParsedPriceType(
                            key,
                            name,
                            ReadString(item, "dateFrom"),
                            ReadString(item, "dateTo"),
                            ReadDecimal(item, "price") ?? 0m));
                    }
                }

                groups.Add(new ParsedDistancePricing(prop.Name, basePrice, types));
            }

            return groups;
        }

        if (TryGetArray(root, "types", out var legacyArr) || TryGetArray(root, "phases", out legacyArr))
        {
            var types = new List<ParsedPriceType>();
            decimal basePrice = 0m;
            foreach (var item in legacyArr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var key = ReadString(item, "key") ?? string.Empty;
                var name = ReadString(item, "name") ?? key;
                decimal price = 0m;
                if (item.TryGetProperty("pricesByDistanceName", out var map) && map.ValueKind == JsonValueKind.Object)
                {
                    foreach (var cell in map.EnumerateObject())
                    {
                        if (cell.Value.ValueKind == JsonValueKind.Number)
                        {
                            price = cell.Value.GetDecimal();
                            break;
                        }
                    }
                }
                else
                {
                    price = ReadDecimal(item, "price") ?? 0m;
                }

                var parsed = new ParsedPriceType(
                    key,
                    name,
                    ReadString(item, "dateFrom"),
                    ReadString(item, "dateTo"),
                    price);
                if (parsed.IsRegular && price > 0) basePrice = price;
                types.Add(parsed);
            }

            if (types.Count > 0)
                groups.Add(new ParsedDistancePricing(string.Empty, basePrice, types));
        }

        return groups;
    }

    private static bool TryGetArray(JsonElement el, string name, out JsonElement arr)
    {
        if (el.TryGetProperty(name, out arr) && arr.ValueKind == JsonValueKind.Array)
            return true;

        arr = default;
        return false;
    }

    private static string? ReadString(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var p) || p.ValueKind != JsonValueKind.String)
            return null;
        return p.GetString();
    }

    private static decimal? ReadDecimal(JsonElement el, string name)
    {
        if (!el.TryGetProperty(name, out var p)) return null;
        if (p.ValueKind == JsonValueKind.Number) return p.GetDecimal();
        if (p.ValueKind == JsonValueKind.String && decimal.TryParse(p.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d))
            return d;
        return null;
    }

    private static bool TryParseDate(string value, out DateOnly date)
    {
        var trimmed = value.Trim();
        if (trimmed.Length < 10)
        {
            date = default;
            return false;
        }

        return DateOnly.TryParseExact(
            trimmed.AsSpan(0, 10),
            "yyyy-MM-dd",
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out date);
    }

    internal static DateTime ToVietnamLocal(DateTime utcOrUnspecified)
    {
        var utc = utcOrUnspecified.Kind switch
        {
            DateTimeKind.Utc => utcOrUnspecified,
            DateTimeKind.Local => utcOrUnspecified.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utcOrUnspecified, DateTimeKind.Utc)
        };

        try
        {
            var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh");
            return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
                return TimeZoneInfo.ConvertTimeFromUtc(utc, tz);
            }
            catch (TimeZoneNotFoundException)
            {
                return utc.AddHours(7);
            }
        }
    }

    private sealed record ParsedDistancePricing(
        string DistanceLabel,
        decimal BasePrice,
        IReadOnlyList<ParsedPriceType> Types);

    private sealed record ParsedPriceType(
        string Key,
        string Name,
        string? RawFrom,
        string? RawTo,
        decimal Price)
    {
        public bool IsRegular =>
            Key.Trim().Equals("regular", StringComparison.OrdinalIgnoreCase)
            || Key.Trim().Equals("standard", StringComparison.OrdinalIgnoreCase)
            || Key.Trim().Equals("base", StringComparison.OrdinalIgnoreCase);

        public bool IsEarly => Key.Contains("early", StringComparison.OrdinalIgnoreCase);
        public bool IsLate => Key.Contains("late", StringComparison.OrdinalIgnoreCase);
    }
}
