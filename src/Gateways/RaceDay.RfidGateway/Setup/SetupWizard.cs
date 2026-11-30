using System.Text.Json.Nodes;

namespace RaceDay.RfidGateway.Setup;

public static class SetupWizard
{
    public static async Task<int> RunAsync(
        JsonObject draft,
        string targetPath,
        bool targetExisted,
        GatewayApplicationContext context,
        CancellationToken cancellationToken)
    {
        var output = context.Output;
        var input = context.Input;
        output.WriteLine("RaceDay RFID Gateway — Setup");
        output.WriteLine("Wizard lưu cấu hình local. Không chạy inventory và không đổi công suất RF.");
        output.WriteLine($"File: {targetPath}");

        while (!cancellationToken.IsCancellationRequested)
        {
            WriteMenu(output, draft);
            output.Write("Chọn (1-9): ");
            output.Flush();
            var choice = input.ReadLine();
            if (choice is null)
            {
                return Cancel(output, targetExisted);
            }

            switch (choice.Trim().ToLowerInvariant())
            {
                case "1":
                    if (!EditText(input, output, draft, "Reader", "Host", "Reader Host/IP", GatewayConfigRules.IsValidHost,
                            "Host không hợp lệ. Nhập địa chỉ IP hoặc tên máy."))
                    {
                        return Cancel(output, targetExisted);
                    }

                    break;
                case "2":
                    if (!EditPort(input, output, draft))
                    {
                        return Cancel(output, targetExisted);
                    }

                    break;
                case "3":
                    if (!EditText(input, output, draft, "Reader", "ReaderId", "ReaderId (ví dụ ypd-202-start)",
                            GatewayConfigRules.IsValidReaderId,
                            "ReaderId không hợp lệ. Dùng chữ, số, dấu chấm, gạch dưới hoặc gạch ngang."))
                    {
                        return Cancel(output, targetExisted);
                    }

                    break;
                case "4":
                    if (!EditText(input, output, draft, "Api", "BaseUrl", "API BaseUrl", GatewayConfigRules.IsValidBaseUrl,
                            "BaseUrl không hợp lệ. Nhập URL http hoặc https."))
                    {
                        return Cancel(output, targetExisted);
                    }

                    break;
                case "5":
                    if (!EditServiceKey(input, output, draft))
                    {
                        return Cancel(output, targetExisted);
                    }

                    break;
                case "6":
                    await ProbeAsync(draft, context, cancellationToken);
                    break;
                case "7":
                    var exitCode = TrySaveDraft(draft, targetPath, context);
                    if (exitCode is int code)
                    {
                        return code;
                    }

                    break;
                case "8":
                case "/huy":
                case "q":
                    return Cancel(output, targetExisted);
                case "9":
                    var redeemed = await RedeemPairingAsync(draft, targetPath, targetExisted, context, cancellationToken);
                    if (redeemed is int redeemCode)
                    {
                        return redeemCode;
                    }

                    break;
                default:
                    output.WriteLine("Chọn số từ 1 đến 9.");
                    break;
            }
        }

        return Cancel(output, targetExisted);
    }

    private static void WriteMenu(TextWriter output, JsonObject draft)
    {
        var port = GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "Port");
        output.WriteLine();
        output.WriteLine($"  1. Reader Host    : {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Reader", "Host"))}");
        output.WriteLine($"  2. Reader Port    : {port?.ToString() ?? GatewayConfigRules.DefaultPort.ToString()}");
        output.WriteLine($"  3. ReaderId       : {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId"))}");
        output.WriteLine($"  4. API BaseUrl    : {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Api", "BaseUrl"))}");
        output.WriteLine($"  5. API ServiceKey : {GatewayConfigRules.MaskServiceKey(GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey"))}");
        output.WriteLine("  6. Kiểm tra kết nối TCP");
        output.WriteLine("  7. Lưu cấu hình");
        output.WriteLine("  8. Hủy, không lưu");
        output.WriteLine("  9. Nhập mã ghép");
    }

    private static bool EditText(
        TextReader input,
        TextWriter output,
        JsonObject draft,
        string section,
        string name,
        string label,
        Func<string, bool> validate,
        string invalidMessage)
    {
        while (true)
        {
            var current = GatewayConfigLoader.ReadString(draft, section, name);
            if (!Prompt(input, output, label, GatewayConfigRules.ShowValue(current), secret: false, out var entered))
            {
                return false;
            }

            if (entered is null)
            {
                return true;
            }

            var value = entered.Trim();
            if (value.Length == 0)
            {
                return true;
            }

            if (!validate(value))
            {
                output.WriteLine(invalidMessage);
                continue;
            }

            GatewayConfigLoader.SetString(draft, section, name, value);
            return true;
        }
    }

    private static bool EditPort(TextReader input, TextWriter output, JsonObject draft)
    {
        while (true)
        {
            var current = GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "Port") ?? GatewayConfigRules.DefaultPort;
            if (!Prompt(input, output, "Reader Port", current.ToString(), secret: false, out var entered))
            {
                return false;
            }

            if (entered is null || entered.Trim().Length == 0)
            {
                GatewayConfigLoader.SetInt(draft, "Reader", "Port", current);
                return true;
            }

            if (!GatewayConfigRules.TryParsePort(entered, out var port))
            {
                output.WriteLine("Port phải từ 1 đến 65535.");
                continue;
            }

            GatewayConfigLoader.SetInt(draft, "Reader", "Port", port);
            return true;
        }
    }

    private static bool EditServiceKey(TextReader input, TextWriter output, JsonObject draft)
    {
        var current = GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey");
        var hasKey = !string.IsNullOrWhiteSpace(current);
        output.WriteLine($"ServiceKey: {GatewayConfigRules.MaskServiceKey(current)}");
        output.Write(hasKey
            ? "Enter để giữ nguyên, hoặc nhập ServiceKey mới. /huy để quay lại: "
            : "Nhập ServiceKey. /huy để quay lại: ");
        output.Flush();
        var entered = ReadInput(input, output, secret: true);
        if (entered is null)
        {
            return false;
        }

        if (string.Equals(entered.Trim(), "/huy", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(entered))
        {
            if (!hasKey)
            {
                output.WriteLine("Thiếu cấu hình Api:ServiceKey.");
            }

            return true;
        }

        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", entered.Trim());
        output.WriteLine($"ServiceKey: {GatewayConfigRules.MaskServiceKey("configured")}");
        return true;
    }

    private static async Task<int?> RedeemPairingAsync(
        JsonObject draft,
        string targetPath,
        bool targetExisted,
        GatewayApplicationContext context,
        CancellationToken cancellationToken)
    {
        var output = context.Output;
        var input = context.Input;
        var baseUrl = GatewayConfigLoader.ReadString(draft, "Api", "BaseUrl");
        if (!GatewayConfigRules.IsPairingBaseUrl(baseUrl))
        {
            output.WriteLine(
                "Cần Api:BaseUrl hợp lệ trước khi nhập mã ghép. https được chấp nhận. http chỉ dùng cho localhost.");
            return null;
        }

        var savePath = ResolveWritablePath(targetPath, context);
        if (savePath is null)
        {
            return null;
        }

        output.Write("Nhập mã ghép. /huy để quay lại: ");
        output.Flush();
        var entered = ReadInput(input, output, secret: true);
        if (entered is null)
        {
            return Cancel(output, targetExisted);
        }

        if (string.Equals(entered.Trim(), "/huy", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(entered))
        {
            output.WriteLine("Chưa nhập mã ghép.");
            return null;
        }

        var result = await context.RedeemPairing(baseUrl!, entered.Trim(), cancellationToken);
        if (!result.Succeeded
            || string.IsNullOrWhiteSpace(result.ReaderId)
            || string.IsNullOrWhiteSpace(result.ServiceKey)
            || !GatewayConfigRules.IsValidReaderId(result.ReaderId))
        {
            var message = result.Error;
            if (string.IsNullOrWhiteSpace(message) || message.Contains(entered.Trim(), StringComparison.Ordinal))
            {
                message = "Không đổi được mã ghép.";
            }

            output.WriteLine(message);
            return null;
        }

        var previousReader = GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId");
        var previousKey = GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey");
        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", result.ReaderId.Trim());
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", result.ServiceKey.Trim());
        var saved = TrySaveDraft(draft, savePath, context);
        if (saved == 0)
        {
            return 0;
        }

        GatewayConfigLoader.SetString(draft, "Reader", "ReaderId", previousReader ?? "");
        GatewayConfigLoader.SetString(draft, "Api", "ServiceKey", previousKey ?? "");
        output.WriteLine("Đã đổi mã nhưng không lưu được file cấu hình. File cũ được giữ nguyên.");
        output.WriteLine($"Khóa trước đó không còn dùng được. Hãy cấp lại mã ghép cho đầu đọc {result.ReaderId.Trim()}.");
        return 1;
    }

    private static string? ResolveWritablePath(string targetPath, GatewayApplicationContext context)
    {
        if (GatewayConfigStore.ProbeWritable(targetPath) is null)
        {
            return targetPath;
        }

        var output = context.Output;
        output.WriteLine(GatewayConfigStore.DescribeNotWritable(targetPath));
        output.Write("Lưu vào vị trí được đề xuất? (y/n): ");
        output.Flush();
        var answer = context.Input.ReadLine();
        if (answer is not null && answer.Trim().Equals("y", StringComparison.OrdinalIgnoreCase))
        {
            var suggested = GatewayConfigStore.SuggestedPath(Path.GetFileName(targetPath));
            if (GatewayConfigStore.ProbeWritable(suggested) is null)
            {
                return suggested;
            }

            output.WriteLine($"Không ghi được cấu hình vào '{suggested}'.");
        }

        output.WriteLine("Chưa đổi mã ghép vì không ghi được file cấu hình. File cũ được giữ nguyên.");
        return null;
    }

    private static async Task ProbeAsync(JsonObject draft, GatewayApplicationContext context, CancellationToken cancellationToken)
    {
        var host = GatewayConfigLoader.ReadString(draft, "Reader", "Host") ?? "";
        var port = GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "Port") ?? GatewayConfigRules.DefaultPort;
        if (!GatewayConfigRules.IsValidHost(host) || !GatewayConfigRules.IsValidPort(port))
        {
            context.Output.WriteLine("Cần Reader Host và Port hợp lệ trước khi kiểm tra kết nối.");
            return;
        }

        context.Output.WriteLine($"Đang kiểm tra TCP tới {host}:{port}. Không chạy inventory.");
        var result = await context.Probe(host, port, cancellationToken);
        context.Output.WriteLine(result.Message);
    }

    private static int? TrySaveDraft(JsonObject draft, string targetPath, GatewayApplicationContext context)
    {
        var output = context.Output;
        var errors = GatewayConfigLoader.Validate(draft);
        if (errors.Count > 0)
        {
            foreach (var error in errors)
            {
                output.WriteLine(error);
            }

            output.WriteLine("Chưa lưu.");
            return null;
        }

        var failure = context.TrySave(targetPath, draft);
        if (failure is null)
        {
            output.WriteLine($"Đã lưu: {targetPath}");
            WriteSafeSummary(output, draft);
            return 0;
        }

        output.WriteLine(GatewayConfigStore.DescribeNotWritable(targetPath));
        output.Write("Lưu vào vị trí được đề xuất? (y/n): ");
        output.Flush();
        var answer = context.Input.ReadLine();
        if (answer is null || !answer.Trim().Equals("y", StringComparison.OrdinalIgnoreCase))
        {
            output.WriteLine("Chưa lưu cấu hình.");
            return 1;
        }

        var suggested = GatewayConfigStore.SuggestedPath(Path.GetFileName(targetPath));
        var second = context.TrySave(suggested, draft);
        if (second is not null)
        {
            output.WriteLine($"Không ghi được cấu hình vào '{suggested}'.");
            return 1;
        }

        output.WriteLine($"Đã lưu: {suggested}");
        output.WriteLine($"Khởi động bằng: --config \"{suggested}\"");
        WriteSafeSummary(output, draft);
        return 0;
    }

    private static void WriteSafeSummary(TextWriter output, JsonObject draft)
    {
        var port = GatewayConfigLoader.ReadOptionalInt(draft, "Reader", "Port") ?? GatewayConfigRules.DefaultPort;
        output.WriteLine($"ReaderId: {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Reader", "ReaderId"))}");
        output.WriteLine($"Reader: {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Reader", "Host"))}:{port}");
        output.WriteLine($"API: {GatewayConfigRules.ShowValue(GatewayConfigLoader.ReadString(draft, "Api", "BaseUrl"))}");
        output.WriteLine($"ServiceKey: {GatewayConfigRules.MaskServiceKey(GatewayConfigLoader.ReadString(draft, "Api", "ServiceKey"))}");
    }

    private static bool Prompt(TextReader input, TextWriter output, string label, string shown, bool secret, out string? entered)
    {
        output.Write($"{label} [{shown}] (Enter giữ nguyên, /huy quay lại): ");
        output.Flush();
        var raw = ReadInput(input, output, secret);
        if (raw is null)
        {
            entered = null;
            return false;
        }

        if (string.Equals(raw.Trim(), "/huy", StringComparison.OrdinalIgnoreCase))
        {
            entered = null;
            return true;
        }

        entered = raw;
        return true;
    }

    private static string? ReadInput(TextReader input, TextWriter output, bool secret)
    {
        if (!secret || !ReferenceEquals(input, Console.In))
        {
            return input.ReadLine();
        }

        var buffer = new System.Text.StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                output.WriteLine();
                return buffer.ToString();
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0)
                {
                    buffer.Length--;
                    output.Write("\b \b");
                }

                continue;
            }

            if (key.Key == ConsoleKey.Escape)
            {
                output.WriteLine();
                return "/huy";
            }

            if (!char.IsControl(key.KeyChar))
            {
                buffer.Append(key.KeyChar);
                output.Write('*');
            }
        }
    }

    private static int Cancel(TextWriter output, bool targetExisted)
    {
        output.WriteLine(targetExisted
            ? "Đã hủy. Cấu hình trước đó được giữ nguyên."
            : "Đã hủy. Chưa tạo file cấu hình.");
        return 0;
    }
}
