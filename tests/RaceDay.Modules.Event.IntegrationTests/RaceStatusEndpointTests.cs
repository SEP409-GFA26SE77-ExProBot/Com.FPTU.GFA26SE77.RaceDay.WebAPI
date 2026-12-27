using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RaceDay.Modules.Event.Api;
using RaceDay.Modules.Event.Application.Abstractions;
using RaceDay.Modules.Event.Infrastructure.Events;
using RaceDay.Modules.Event.Infrastructure.Persistence;
using RaceDay.Modules.Event.Application.Registrations;
using RaceDay.Shared.Application.Abstractions;
using RaceDay.Shared.Web;
using RaceDay.Shared.Web.Auth;
using RaceDay.Shared.Web.Middleware;

namespace RaceDay.Modules.Event.IntegrationTests;

public class RaceStatusEndpointTests
{
    internal static WebApplication BuildApp(IMediator mediator, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Jwt:SigningKey"] = "race-status-test-only-signing-key-1234567890";
        builder.Services.AddSharedWeb(builder.Configuration);
        builder.Services.AddSingleton(mediator);
        builder.Services.AddSingleton(Substitute.For<IFileStorage>());
        // Other event endpoints take these as services; without them minimal APIs infer a body and refuse to build.
        builder.Services.AddDbContext<EventDbContext>();
        builder.Services.AddSingleton(Substitute.For<IKitPhotoStorage>());
        builder.Services.AddSingleton(Substitute.For<IRaceEventRepository>());
        builder.Services.AddSingleton(Substitute.For<ILeaderboardPdfService>());
        configure?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapEventEndpoints();
        return app;
    }

    internal static RouteEndpoint Endpoint(WebApplication app, string method, string route) =>
        ((IEndpointRouteBuilder)app).DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>()
            .Single(x => x.RoutePattern.RawText == route
                && x.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));

    [Fact]
    public async Task OldRegistrationIdRoute_IsGone()
    {
        await using var app = BuildApp(Substitute.For<IMediator>());
        Assert.DoesNotContain(((IEndpointRouteBuilder)app).DataSources.SelectMany(x => x.Endpoints).OfType<RouteEndpoint>(),
            x => x.RoutePattern.RawText!.Contains("registrations/{registrationId:guid}/race-status"));
    }

    [Fact]
    public async Task Post_BindsBibBody_AndRequiresHumanAuthentication()
    {
        var mediator = Substitute.For<IMediator>();
        await using var app = BuildApp(mediator);
        var endpoint = Endpoint(app, "POST", "/api/v1/event/race-status");
        var policies = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
        Assert.Contains(policies, x => x.Policy == AuthPolicies.HumanUser);
        Assert.Contains(policies, x => x.Policy == AuthPolicies.PublicUser);
        foreach (var (method, route) in new[] { ("GET", "/api/v1/event/race-status"), ("GET", "/api/v1/event/race-status/lookup") })
            Assert.Contains(Endpoint(app, method, route).Metadata.GetOrderedMetadata<IAuthorizeData>(),
                x => x.Policy == AuthPolicies.HumanUser);

        var auth = app.Services.GetRequiredService<IAuthorizationService>();
        var human = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
        var wear = new ClaimsPrincipal(new ClaimsIdentity([new Claim("token_use", "wear")], "test"));
        Assert.True((await auth.AuthorizeAsync(human, null, AuthPolicies.HumanUser)).Succeeded);
        Assert.False((await auth.AuthorizeAsync(wear, null, AuthPolicies.HumanUser)).Succeeded);
        Assert.False((await auth.AuthorizeAsync(new ClaimsPrincipal(), null, AuthPolicies.HumanUser)).Succeeded);

        var eventId = Guid.NewGuid();
        var result = new RaceStatusEntryDto("1001", "Nguyen Van A", "1001-Nguyen Van A", "running", "dnf",
            "Stopped at CP2", DateTime.UtcNow, "manual", null, true);
        mediator.Send(Arg.Any<RecordRaceStatusByBibCommand>(), Arg.Any<CancellationToken>()).Returns(result);
        var context = new DefaultHttpContext { RequestServices = app.Services, User = human };
        context.Request.Method = "POST";
        var body = Encoding.UTF8.GetBytes($$"""{"eventId":"{{eventId}}","bib":"1001","status":"dnf","reason":"Stopped at CP2"}""");
        context.Request.ContentType = "application/json";
        context.Request.ContentLength = body.Length;
        context.Request.Body = new MemoryStream(body);
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyFeature());
        context.Response.Body = new MemoryStream();

        await endpoint.RequestDelegate!(context);
        Assert.Equal(200, context.Response.StatusCode);
        await mediator.Received(1).Send(Arg.Is<RecordRaceStatusByBibCommand>(x => x.EventId == eventId
            && x.Bib == "1001" && x.Status == "dnf" && x.Reason == "Stopped at CP2"), Arg.Any<CancellationToken>());
        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Equal("dnf", json.RootElement.GetProperty("raceStatus").GetString());
        Assert.Equal("1001-Nguyen Van A", json.RootElement.GetProperty("label").GetString());
    }

    [Fact]
    public async Task ConcurrentWrite_Returns409WithReloadInstruction()
    {
        var environment = Substitute.For<IHostEnvironment>();
        var middleware = new ExceptionHandlingMiddleware(_ => throw new DbUpdateConcurrencyException(),
            NullLogger<ExceptionHandlingMiddleware>.Instance, environment);
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        await middleware.InvokeAsync(context);
        Assert.Equal(409, context.Response.StatusCode);
        context.Response.Body.Position = 0;
        using var json = await JsonDocument.ParseAsync(context.Response.Body);
        Assert.Contains("tải lại", json.RootElement.GetProperty("error").GetString());
    }

    private sealed class BodyFeature : IHttpRequestBodyDetectionFeature { public bool CanHaveBody => true; }
}
