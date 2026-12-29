using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using NSubstitute;
using RaceDay.Modules.Event.Application.Registrations;

namespace RaceDay.Modules.Event.IntegrationTests;

public sealed class KitSupportEndpointTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Resolution_binds_multipart_with_or_without_a_photo(bool withPhoto)
    {
        var mediator = Substitute.For<IMediator>();
        await using var app = RaceStatusEndpointTests.BuildApp(mediator);
        var endpoint = RaceStatusEndpointTests.Endpoint(app, "POST", "/api/v1/event/kit-support/{registrationId:guid}/resolve");
        var registrationId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var result = new KitSupportDto(registrationId, "0001", "Runner", "10K", "resolved", DateTime.UtcNow,
            "Thiếu áo", DateTime.UtcNow, false, DateTime.UtcNow, Guid.NewGuid(), "verified", "Đã đối chiếu", false, "Staff A");
        mediator.Send(Arg.Any<ResolveKitSupportCommand>(), Arg.Any<CancellationToken>()).Returns(result);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(withPhoto ? "supplemented" : "verified"), "outcome");
        form.Add(new StringContent("Đã đối chiếu"), "note");
        if (withPhoto) form.Add(new ByteArrayContent([1, 2, 3]), "file", "kit.jpg");
        var body = await form.ReadAsByteArrayAsync();
        var context = new DefaultHttpContext { RequestServices = app.Services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test")) };
        context.Request.Method = "POST";
        context.Request.RouteValues["registrationId"] = registrationId.ToString();
        context.Request.QueryString = new QueryString($"?eventId={eventId}");
        context.Request.ContentType = form.Headers.ContentType!.ToString();
        context.Request.ContentLength = body.Length;
        context.Request.Body = new MemoryStream(body);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyFeature());
        context.Response.Body = new MemoryStream();
        await endpoint.RequestDelegate!(context);
        Assert.Equal(200, context.Response.StatusCode);
        await mediator.Received(1).Send(Arg.Is<ResolveKitSupportCommand>(c => c.EventId == eventId
            && c.RegistrationId == registrationId && c.Note == "Đã đối chiếu"
            && (c.Photo != null) == withPhoto), Arg.Any<CancellationToken>());
    }
    private sealed class BodyFeature : IHttpRequestBodyDetectionFeature { public bool CanHaveBody => true; }
}
