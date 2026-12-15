using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Infrastructure.Notifications;

namespace RaceDay.Shared.UnitTests.Notifications;

public class FcmPushNotificationSenderTests
{
    [Fact]
    public void BuildDataPayload_Includes_Title_Body_And_Url()
    {
        var msg = new PushMessage(
            Title: "Giải đã duyệt",
            Body: "Bạn đã được cấp BIB 101",
            ClickUrl: "/my-registrations",
            Data: new Dictionary<string, string> { ["type"] = "ticket_confirmed" });

        var payload = FcmPushNotificationSender.BuildDataPayload(msg);

        Assert.Equal("ticket_confirmed", payload["type"]);
        Assert.Equal("/my-registrations", payload["url"]);
        Assert.Equal("Giải đã duyệt", payload["title"]);
        Assert.Equal("Bạn đã được cấp BIB 101", payload["body"]);
    }

    [Theory]
    [InlineData("/my-registrations", false)]
    [InlineData("http://localhost:3000/events", false)]
    [InlineData("https://raceday.site/my-registrations", true)]
    public void TryGetHttpsUrl_Accepts_Only_Https_Absolute_Links(string url, bool expected)
    {
        var ok = FcmPushNotificationSender.TryGetHttpsUrl(url, out _);
        Assert.Equal(expected, ok);
    }

    [Fact]
    public async Task FcmPushSender_Without_Credentials_Returns_ZeroSent_Gracefully()
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection([]).Build();
        var sender = new FcmPushNotificationSender(cfg, NullLogger<FcmPushNotificationSender>.Instance);

        Assert.False(sender.IsConfigured);

        var result = await sender.SendToTokensAsync(
            ["token-1", "token-1", "  "],
            new PushMessage("Title", "Body"));

        Assert.Equal(0, result.SentCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Empty(result.InvalidTokens);
    }

    [Fact]
    public async Task LoggingPushSender_Returns_Empty_Result()
    {
        var sender = new LoggingPushNotificationSender(NullLogger<LoggingPushNotificationSender>.Instance);

        Assert.False(sender.IsConfigured);

        var res = await sender.SendToTokensAsync(["tok-a"], new PushMessage("Hi", "Body"));
        Assert.Equal(0, res.SentCount);
        Assert.Equal(0, res.FailedCount);
    }
}
