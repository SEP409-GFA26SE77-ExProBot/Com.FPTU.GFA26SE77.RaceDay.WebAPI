using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using RaceDay.Shared.Web;

namespace RaceDay.Shared.UnitTests;

public class RateLimitPartitionTests
{
    [Fact]
    public void ResolveRateLimitPartitionKey_Uses_UserId_When_Authenticated()
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "user-123")],
            authenticationType: "Bearer"));
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.0.0.1");

        var key = DependencyInjection.ResolveRateLimitPartitionKey(context);

        Assert.Equal("user:user-123", key);
    }

    [Fact]
    public void ResolveRateLimitPartitionKey_Prefers_Verified_RealIp_Over_Spoofed_ForwardedFor()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.99, 203.0.113.10";
        context.Request.Headers["X-Real-IP"] = "203.0.113.10";
        context.Connection.RemoteIpAddress = IPAddress.Parse("127.0.0.1");

        var key = DependencyInjection.ResolveRateLimitPartitionKey(context);

        Assert.Equal("ip:203.0.113.10", key);
    }

    [Fact]
    public void ResolveRateLimitPartitionKey_Uses_Rightmost_ProxyAppended_ForwardedIp_When_RealIp_Missing()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Forwarded-For"] = "198.51.100.99, 203.0.113.10";
        context.Connection.RemoteIpAddress = IPAddress.Parse("172.17.0.1");

        var key = DependencyInjection.ResolveRateLimitPartitionKey(context);

        Assert.Equal("ip:203.0.113.10", key);
    }

    [Fact]
    public void ResolveRateLimitPartitionKey_Falls_Back_To_RemoteIp()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("172.17.0.2");

        var key = DependencyInjection.ResolveRateLimitPartitionKey(context);

        Assert.Equal("ip:172.17.0.2", key);
    }

    [Fact]
    public void ResolveAccountPartitionKey_Separates_Web_Users_Behind_One_Address()
    {
        static string Key(string authorization)
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = IPAddress.Parse("172.17.0.2");
            context.Request.Headers.Authorization = authorization;
            return DependencyInjection.ResolveAccountPartitionKey(context);
        }

        static string Token(string subject) => "Bearer " + new Microsoft.IdentityModel.JsonWebTokens.JsonWebTokenHandler()
            .CreateToken($"{{\"sub\":\"{subject}\"}}");

        Assert.Equal("user:runner-1", Key(Token("runner-1")));
        Assert.Equal("user:runner-2", Key(Token("runner-2")));
        Assert.Equal("ip:172.17.0.2", Key("Bearer not-a-token"));
        Assert.Equal("ip:172.17.0.2", Key("Basic abc"));
        Assert.Equal("ip:172.17.0.2", Key(""));
    }
}
