using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.Infrastructure;

public sealed class BankVerification(IHttpClientFactory clients, IMemoryCache cache, IConfiguration config) : IBankVerification
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private sealed record Proof(Guid UserId, VerifiedBank Bank);
    public async Task<IReadOnlyList<SupportedBank>> BanksAsync(CancellationToken ct)
    {
        if (cache.TryGetValue("payout-banks", out SupportedBank[]? cached)) return cached!;
        try
        {
            using var client = clients.CreateClient("bank-verification");
            using var response = await client.GetAsync("https://api.vietqr.io/v3/banks", ct);
            using var json = await ReadAsync(response, ct);
            var banks = json.RootElement.GetProperty("data").EnumerateArray()
                .Select(b => new SupportedBank(b.GetProperty("bin").GetString()!, b.GetProperty("shortName").GetString()!))
                .Where(b => Regex.IsMatch(b.Bin, "^[0-9]{6}$")).DistinctBy(b => b.Bin).ToArray();
            cache.Set("payout-banks", banks, TimeSpan.FromDays(1));
            return banks;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException)
        { throw new DomainException("Chưa tải được danh sách ngân hàng. Vui lòng thử lại."); }
    }
    public VerifiedBank Resolve(Guid userId, BankAccountDto account)
    {
        if (account.VerificationToken is null || !cache.TryGetValue("payout-proof:" + account.VerificationToken, out Proof? proof)
            || proof!.UserId != userId || proof.Bank.Bin != account.Bin
            || proof.Bank.AccountNumber != account.AccountNumber.Trim())
            throw new DomainException("Kết quả kiểm tra không hợp lệ hoặc đã hết hạn. Vui lòng kiểm tra tài khoản lại.");
        return proof.Bank;
    }
    public async Task<VerifiedBank> VerifyAsync(Guid userId, VerifyBankRequest request, CancellationToken ct)
    {
        var number = request.AccountNumber?.Trim() ?? "";
        if (!Regex.IsMatch(request.Bin ?? "", "^[0-9]{6}$") || !Regex.IsMatch(number, "^[0-9]{6,19}$"))
            throw new DomainException("Chọn ngân hàng và nhập số tài khoản từ 6 đến 19 chữ số.");
        var appId = config["Casso:AppId"];
        var secret = config["Casso:AppSecret"];
        if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(secret))
            throw new DomainException("Chức năng kiểm tra tài khoản chưa được cấu hình. Vui lòng liên hệ quản trị viên.");
        var key = "payout-lookup:" + userId + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Bin + ":" + number)));
        await gate.WaitAsync(ct);
        try
        {
            if (cache.TryGetValue(key, out VerifiedBank? prior)) return prior!;
            var limitKey = "payout-lookup-limit:" + userId;
            var used = cache.Get<int>(limitKey);
            if (used >= 5) throw new DomainException("Bạn đã kiểm tra nhiều lần. Vui lòng thử lại sau một phút.");
            cache.Set(limitKey, used + 1, TimeSpan.FromMinutes(1));
            var bank = (await BanksAsync(ct)).FirstOrDefault(b => b.Bin == request.Bin)
                ?? throw new DomainException("Ngân hàng chưa được hỗ trợ.");
            using var client = clients.CreateClient("bank-verification");
            if (!cache.TryGetValue("payout-casso-token", out string? token))
            {
                using var auth = await client.PostAsJsonAsync("https://openapi.casso.vn/oauth/token", new { app_id = appId, app_secret = secret }, ct);
                using var json = await ReadAsync(auth, ct);
                token = json.RootElement.GetProperty("access_token").GetString();
                if (string.IsNullOrWhiteSpace(token)) throw new DomainException("Không xác thực được dịch vụ kiểm tra tài khoản.");
                var seconds = json.RootElement.TryGetProperty("expires_in", out var expires) && expires.TryGetInt32(out var ttl) ? ttl : 900;
                cache.Set("payout-casso-token", token, TimeSpan.FromSeconds(Math.Clamp(seconds - 60, 1, 840)));
            }
            using var message = new HttpRequestMessage(HttpMethod.Post, "https://openapi.casso.vn/paykit/v1/lookup");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            message.Content = JsonContent.Create(new { bin = int.Parse(request.Bin!), accountNumber = number });
            using var result = await client.SendAsync(message, ct);
            if (result.StatusCode == System.Net.HttpStatusCode.Unauthorized) cache.Remove("payout-casso-token");
            using var payload = await ReadAsync(result, ct);
            var code = payload.RootElement.GetProperty("code").GetString();
            if (code != "00") throw new DomainException(code switch {
                "41" => "Ngân hàng chưa hỗ trợ tra cứu tài khoản.",
                "42" => "Số tài khoản không hợp lệ hoặc không tồn tại.",
                _ => "Dịch vụ chưa xác minh được tài khoản. Vui lòng thử lại sau." });
            var holder = payload.RootElement.GetProperty("data").GetProperty("accountName").GetString()?.Trim();
            if (string.IsNullOrWhiteSpace(holder) || holder.Contains('*') || holder.Length > 120)
                throw new DomainException("Dịch vụ chưa trả về tên chủ tài khoản đầy đủ. Vui lòng kiểm tra quyền truy cập dịch vụ.");
            var verified = new VerifiedBank(bank.Bin, bank.Name, number, holder, DateTime.UtcNow, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
            cache.Set("payout-proof:" + verified.VerificationToken, new Proof(userId, verified), TimeSpan.FromMinutes(15));
            cache.Set(key, verified, TimeSpan.FromMinutes(14));
            return verified;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or KeyNotFoundException)
        { throw new DomainException("Dịch vụ kiểm tra tài khoản đang bận. Vui lòng thử lại."); }
        finally { gate.Release(); }
    }
    private static async Task<JsonDocument> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (!response.IsSuccessStatusCode) throw new DomainException((int)response.StatusCode switch {
            429 => "Dịch vụ đã hết hạn mức hoặc vượt giới hạn tra cứu. Vui lòng liên hệ quản trị viên.",
            401 or 403 => "Dịch vụ tra cứu chưa được cấp quyền hoặc cấu hình xác thực chưa đúng.",
            _ => "Dịch vụ tra cứu tạm thời không khả dụng." });
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
    }
}
