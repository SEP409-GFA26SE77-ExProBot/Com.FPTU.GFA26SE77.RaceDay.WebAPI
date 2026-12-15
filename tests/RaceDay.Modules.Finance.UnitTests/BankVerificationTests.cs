using System.Net;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using RaceDay.Modules.Finance.Application.Wallet;
using RaceDay.Modules.Finance.Infrastructure;
using RaceDay.Modules.Finance.Domain.Settings;
using RaceDay.Modules.Finance.Domain.Payouts;
using RaceDay.Shared.Domain.Exceptions;

namespace RaceDay.Modules.Finance.UnitTests;
public class BankVerificationTests
{
    private sealed class Provider : HttpMessageHandler, IHttpClientFactory
    {
        public int Lookups;
        public string Code = "00";
        public HttpClient CreateClient(string name) => new(this, false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var path = request.RequestUri!.AbsolutePath;
            string json;
            if (path.EndsWith("banks")) json = """{"data":[{"bin":"970422","shortName":"MB"}]}""";
            else if (path.EndsWith("token")) json = """{"access_token":"test-token","expires_in":900}""";
            else { Lookups++; json = System.Text.Json.JsonSerializer.Serialize(new { code=Code, data=new { accountName="NGUYEN VAN A" } }); }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
    private static BankVerification Service(Provider provider, bool configured = true) => new(provider,
        new MemoryCache(new MemoryCacheOptions()), new ConfigurationBuilder().AddInMemoryCollection(configured
            ? new Dictionary<string,string?> { ["Casso:AppId"]="test", ["Casso:AppSecret"]="test" } : []).Build());
    internal static BankVerification CreateService() => Service(new Provider());

    [Fact]
    public async Task RepeatedAndConcurrentLookupsReuseProofAndPreserveLeadingZero()
    {
        using var provider = new Provider(); var service = Service(provider); var user = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => service.VerifyAsync(user,new("970422","0012345678"),default)));
        Assert.Equal(1, provider.Lookups);
        Assert.Single(results.Select(x => x.VerificationToken).Distinct());
        Assert.Equal("0012345678", results[0].AccountNumber);
        var result = service.Resolve(user,new("forged bank","0012345678","forged name",Bin:"970422",VerificationToken:results[0].VerificationToken));
        Assert.Equal("NGUYEN VAN A",result.AccountHolderName);
        Assert.Equal("MB",result.BankName);
        Assert.Throws<DomainException>(() => service.Resolve(Guid.NewGuid(),new("MB","0012345678","A",Bin:"970422",VerificationToken:result.VerificationToken)));
        Assert.Throws<DomainException>(() => service.Resolve(user,new("MB","0012345679","A",Bin:"970422",VerificationToken:result.VerificationToken)));
        Assert.Throws<DomainException>(() => service.Resolve(user,new("MB","0012345678","A",Bin:"970415",VerificationToken:result.VerificationToken)));
    }
    [Fact]
    public async Task MissingCredentialsAndBusinessFailureNeverVerify()
    {
        using var provider = new Provider();
        await Assert.ThrowsAsync<DomainException>(() => Service(provider,false).VerifyAsync(Guid.NewGuid(),new("970422","0012345678"),default));
        Assert.Equal(0,provider.Lookups);
        provider.Code="42";
        await Assert.ThrowsAsync<DomainException>(() => Service(provider).VerifyAsync(Guid.NewGuid(),new("970422","0012345678"),default));
    }
    [Fact]
    public async Task LimitsDistinctRequestsPerUser()
    {
        using var provider = new Provider(); var service=Service(provider); var user=Guid.NewGuid();
        for(var n=0;n<5;n++) await service.VerifyAsync(user,new("970422","001234567"+n),default);
        await Assert.ThrowsAsync<DomainException>(() => service.VerifyAsync(user,new("970422","0012345679"),default));
        Assert.Equal(5,provider.Lookups);
    }
    [Fact]
    public void ChangingBankInvalidatesVerificationButCannotChangePayoutSnapshot()
    {
        var bank=OrganizerBankAccount.Create(Guid.NewGuid(),"MB","0012345678","A",null,null,"970422");
        bank.MarkVerified(DateTime.UtcNow);
        var payout=PayoutRequest.Create(Guid.NewGuid(),bank.OrganizerUserId,"Race",570000,null,bank.BankName,bank.AccountNumber,bank.AccountHolderName,null,null,bank.Bin);
        bank.Replace("VCB","9988776655","B",null,null,"970436");
        Assert.Null(bank.VerifiedAtUtc);
        Assert.Equal("970422",payout.Bin);
        Assert.Equal("0012345678",payout.AccountNumber);
        Assert.Equal(PayoutRequestStatus.Pending,payout.Status);
    }
}
