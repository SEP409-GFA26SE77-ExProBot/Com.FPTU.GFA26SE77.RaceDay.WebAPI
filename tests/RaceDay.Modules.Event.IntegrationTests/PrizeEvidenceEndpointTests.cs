using System.Text.Json;
using RaceDay.Modules.Event.Domain.Prizes;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RaceDay.Modules.Event.Api;
using RaceDay.Modules.Event.Application.Prizes;
using Microsoft.AspNetCore.DataProtection;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Shared.Application.Abstractions;

namespace RaceDay.Modules.Event.IntegrationTests;

public class PrizeEvidenceEndpointTests
{
    private sealed class BodyFeature : IHttpRequestBodyDetectionFeature { public bool CanHaveBody => true; }

    private static WebApplication BuildApp(IMediator mediator) => RaceStatusEndpointTests.BuildApp(mediator, services =>
    {
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        services.AddScoped<PrizeEvidenceService>();
        var store = Substitute.For<IPrizeEvidenceStore>();
        store.FindByUrlsAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>())
            .Returns(new List<RaceDay.Modules.Event.Domain.Prizes.PrizeEvidence>());
        services.AddSingleton(store);
        services.AddSingleton(Substitute.For<IEventRegistrationRepository>());
        services.AddSingleton(Substitute.For<IEventPrizeAwardRepository>());
        services.AddSingleton(Substitute.For<ICurrentUserAccessor>());
        services.AddSingleton(TimeProvider.System);
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen();
    });

    [Theory]
    [InlineData("organizer/uploads", "banner", "event-banners")]
    [InlineData("organizer/uploads", "document", "event-docs")]
    [InlineData("organizer/uploads", "shirt", "event-apparel")]
    [InlineData("organizer/uploads", "bib", "event-apparel")]
    [InlineData("uploads", null, "health-certs")]
    public async Task Prize_changes_preserve_old_multipart_uploads(string path, string? purpose, string folder)
    {
        await using var app = BuildApp(Substitute.For<IMediator>());
        using var scope = app.Services.CreateScope();
        var endpoint = RaceStatusEndpointTests.Endpoint(app, "POST", "/api/v1/event/" + path);
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Response.Body = new MemoryStream();
        context.Request.Method = "POST";
        context.Request.ContentType = "multipart/form-data; boundary=test";
        context.Request.ContentLength = 1;
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyFeature());
        if (purpose != null) context.Request.QueryString = QueryString.Create("purpose", purpose);
        var file = new FormFile(new MemoryStream([1]), 0, 1, "file", "test.jpg")
            { Headers = new HeaderDictionary(), ContentType = "image/jpeg" };
        context.Request.Form = new FormCollection(new(), new FormFileCollection { file });
        await endpoint.RequestDelegate!(context);
        Assert.Equal(200, context.Response.StatusCode);
        await app.Services.GetRequiredService<IFileStorage>().Received(1)
            .UploadAsync(Arg.Any<Stream>(), "test.jpg", "image/jpeg", folder, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Expired_ticket_is_rejected_before_storage_access()
    {
        await using var app = BuildApp(Substitute.For<IMediator>());
        using var scope = app.Services.CreateScope();
        var endpoint = RaceStatusEndpointTests.Endpoint(app, "GET", "/api/v1/event/prize-evidence/{id:guid}");
        var id = Guid.NewGuid();
        var protector = app.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Event.PrizeEvidence.v1").ToTimeLimitedDataProtector();
        var ticket = protector.Protect(PrizeEvidenceService.Prefix + id, DateTimeOffset.UtcNow.AddMinutes(-1));
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = "GET";
        context.Request.RouteValues["id"] = id.ToString();
        context.Request.QueryString = QueryString.Create("ticket", ticket);
        context.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(context);
        Assert.Equal(403, context.Response.StatusCode);
        Assert.Empty(app.Services.GetRequiredService<IPrizeEvidenceStore>().ReceivedCalls());
    }

    [Fact]
    public async Task Prize_response_includes_protected_five_minute_ticket()
    {
        var mediator = Substitute.For<IMediator>();
        var now = DateTime.UtcNow;
        var prize = EventPrize.Create(Guid.NewGuid(), Guid.NewGuid(), PrizeGender.Male, 1, "Top", 50000, null, now);
        var award = EventPrizeAward.Create(prize, Guid.NewGuid(), Guid.NewGuid(), now);
        award.SubmitBankAccount("ACB", "123456789", "A", now);
        var owner = Guid.NewGuid();
        var file = PrizeEvidence.Upload(award, owner, PrizeEvidence.Payment, "image/png", "digest", now);
        var reference = PrizeEvidenceService.Prefix + file.Id;
        file.RegisterUpload(reference, "key");
        award.ConfirmPaid(owner, now, [file]);
        var link = PrizeEvidenceService.Prefix + Guid.NewGuid();
        mediator.Send(Arg.Any<ConfirmPrizeReceivedCommand>(), Arg.Any<CancellationToken>())
            .Returns(new RegistrationPrizeDto("received") { PaymentEvidenceLinks = [reference], ReceiptEvidenceLinks = [link, "https://cdn.example/prize-evidence/image.png"] });
        await using var app = BuildApp(mediator);
        var store = app.Services.GetRequiredService<IPrizeEvidenceStore>();
        store.FindByUrlsAsync(Arg.Any<string[]>(), Arg.Any<CancellationToken>()).Returns(new List<PrizeEvidence> { file });
        store.SignGet("key").Returns("https://storage.example/signed");
        var endpoint = RaceStatusEndpointTests.Endpoint(app, "POST", "/api/v1/event/registrations/{registrationId:guid}/prize/received");
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Method = "POST";
        context.Request.RouteValues["registrationId"] = Guid.NewGuid().ToString();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { evidenceLinks = new[] { link } });
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = bytes.Length;
        context.Request.Body = new MemoryStream(bytes);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyFeature());
        context.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(context);
        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("private, no-store", context.Response.Headers.CacheControl.ToString());
        Assert.Equal("https://storage.example/signed", json.RootElement.GetProperty("paymentEvidenceLinks")[0].GetString());
        var url = json.RootElement.GetProperty("receiptEvidenceLinks")[0].GetString()!;
        Assert.Equal("https://cdn.example/prize-evidence/image.png",
            json.RootElement.GetProperty("receiptEvidenceLinks")[1].GetString());
        var ticket = url.Split("?ticket=")[1];
        var protector = app.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("Event.PrizeEvidence.v1").ToTimeLimitedDataProtector();
        Assert.Equal(link, protector.Unprotect(ticket, out var expiration));
        Assert.InRange((expiration - DateTimeOffset.UtcNow).TotalSeconds, 290, 300);
    }

    [Fact]
    public async Task Prize_swagger_exposes_multipart_targets_and_required_confirmation_bodies()
    {
        await using var app = BuildApp(Substitute.For<IMediator>());
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        var swagger = app.Services.GetRequiredService<Swashbuckle.AspNetCore.Swagger.ISwaggerProvider>().GetSwagger("v1");
        var properties = swagger.Components!.Schemas!["ComplaintDetailDto"].Properties!;
        Assert.Contains("paymentEvidenceLinks", properties.Keys);
        Assert.Contains("disputeEvidenceLinks", properties.Keys);
        Assert.Contains("evidenceLinks", properties.Keys);
        Assert.DoesNotContain("receiptEvidenceLinks", properties.Keys);
        foreach (var (path, field) in new[] { ("organizer/uploads", "awardId"), ("uploads", "registrationId") })
        {
            var operation = swagger.Paths["/api/v1/event/" + path].Operations![HttpMethod.Post];
            var form = operation.RequestBody!.Content!["multipart/form-data"].Schema!.Properties!;
            Assert.Contains("file", form.Keys);
            Assert.Contains(field, form.Keys);
            Assert.Contains(operation.Parameters!, p => p.Name == "purpose");
        }
        foreach (var path in new[] { "organizer/{eventId}/prize-awards/{awardId}/confirm-paid", "registrations/{registrationId}/prize/received" })
            Assert.True(swagger.Paths["/api/v1/event/" + path].Operations![HttpMethod.Post].RequestBody!.Required);
    }

    [Theory]
    [InlineData("/api/v1/event/organizer/{eventId:guid}/prize-awards/{awardId:guid}/confirm-paid")]
    [InlineData("/api/v1/event/registrations/{registrationId:guid}/prize/received")]
    public async Task Prize_confirmation_requires_json_body(string route)
    {
        await using var app = BuildApp(Substitute.For<IMediator>());
        var endpoint = RaceStatusEndpointTests.Endpoint(app, "POST", route);
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Method = "POST";
        foreach (var parameter in endpoint.RoutePattern.Parameters)
            context.Request.RouteValues[parameter.Name] = Guid.NewGuid().ToString();
        await endpoint.RequestDelegate!(context);
        Assert.Equal(400, context.Response.StatusCode);
    }
}
