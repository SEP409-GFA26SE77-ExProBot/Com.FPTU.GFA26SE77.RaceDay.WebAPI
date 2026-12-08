using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using RaceDay.Modules.RaceMonitoring.Api;
using RaceDay.Modules.RaceMonitoring.UnitTests.Application;
using RaceDay.Modules.RaceMonitoring.Application.Abstractions;
using RaceDay.Modules.RaceMonitoring.Application.Rfid;
using RaceDay.Modules.RaceMonitoring.Application.TimingReads;
using RaceDay.Modules.RaceMonitoring.Domain;

namespace RaceDay.Modules.RaceMonitoring.UnitTests.Api;

public class RfidGatewayAuthTests
{
    private const string DemoKey = "dev-rfid-gateway-key";
    private const string DemoReaderId = "ypd-202-192.168.1.1";
    private static readonly Guid EventId = Guid.Parse("b8fdd6c9-c6a6-44d9-9958-a98c8094fba8");
    private static readonly Guid CheckpointId = Guid.Parse("f1d10000-0000-4000-8000-000000000001");
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Wrong_key_is_401_on_poll_observations_and_timing_reads()
    {
        var store = new MemoryRfidReaders();
        var readerA = await Pair(store, "reader-a-secret");
        var readerB = await Pair(store, "reader-b-secret");
        var revoked = await Pair(store, "revoked-reader-secret");
        (await store.FindByReaderIdAsync(revoked.ReaderId))!.Revoke();
        var mediator = new RecordingMediator();
        await using var host = await Host.StartAsync(store, mediator);
        using var client = new HttpClient();

        await AssertUnauthorized(client, host.BaseUrl, mediator, DemoReaderId, "x");
        await AssertUnauthorized(client, host.BaseUrl, mediator, readerA.ReaderId, "x");
        await AssertUnauthorized(client, host.BaseUrl, mediator, readerA.ReaderId, readerB.ServiceKey);
        await AssertUnauthorized(client, host.BaseUrl, mediator, readerA.ReaderId, DemoKey);
        await AssertUnauthorized(client, host.BaseUrl, mediator, revoked.ReaderId, revoked.ServiceKey);
        await AssertUnauthorized(client, host.BaseUrl, mediator, revoked.ReaderId, DemoKey);
        await AssertUnauthorized(client, host.BaseUrl, mediator, readerA.ReaderId, null);

        var poll = await SendAsync(client, host.BaseUrl, "poll", readerA.ReaderId, readerA.ServiceKey);
        var observations = await SendAsync(client, host.BaseUrl, "observations", readerB.ReaderId, readerB.ServiceKey);
        var timing = await SendAsync(client, host.BaseUrl, "timing", DemoReaderId, DemoKey);
        Assert.Equal(HttpStatusCode.OK, poll.Status);
        Assert.Equal(HttpStatusCode.OK, observations.Status);
        Assert.Equal(HttpStatusCode.OK, timing.Status);
        Assert.Equal(readerA.ReaderId, mediator.ReaderIds[0]);
        Assert.Equal(readerB.ReaderId, mediator.ReaderIds[1]);
        Assert.Equal(DemoReaderId, mediator.ReaderIds[2]);
        Assert.Equal(3, mediator.Calls);
    }

    [Fact]
    public async Task Service_key_cannot_put_an_assignment()
    {
        var mediator = new RecordingMediator();
        await using var host = await Host.StartAsync(new MemoryRfidReaders(), mediator);
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Put,
            $"{host.BaseUrl}/api/v1/race-monitoring/rfid/assignments");
        request.Headers.TryAddWithoutValidation(RfidGatewayAuthenticator.HeaderName, DemoKey);
        request.Content = JsonContent.Create(new
        {
            eventId = EventId,
            registrationId = Guid.NewGuid(),
            tagId = "E20011112222333344445555"
        });

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, mediator.Calls);
    }

    private static async Task AssertUnauthorized(
        HttpClient client,
        string baseUrl,
        RecordingMediator mediator,
        string readerId,
        string? key)
    {
        var before = mediator.Calls;
        foreach (var route in new[] { "poll", "observations", "timing" })
        {
            var response = await SendAsync(client, baseUrl, route, readerId, key);
            Assert.Equal(HttpStatusCode.Unauthorized, response.Status);
            Assert.NotEqual(HttpStatusCode.InternalServerError, response.Status);
        }

        Assert.Equal(before, mediator.Calls);
    }

    private static async Task<(HttpStatusCode Status, string Body)> SendAsync(
        HttpClient client,
        string baseUrl,
        string route,
        string readerId,
        string? key)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, baseUrl);
        if (route == "poll")
        {
            request.Method = HttpMethod.Get;
            request.RequestUri = new Uri(
                $"{baseUrl}/api/v1/race-monitoring/rfid/read-requests/next?readerId={Uri.EscapeDataString(readerId)}");
        }
        else if (route == "observations")
        {
            request.RequestUri = new Uri(
                $"{baseUrl}/api/v1/race-monitoring/rfid/read-requests/{Guid.NewGuid():D}/observations");
            request.Content = JsonContent.Create(new
            {
                readerId,
                epcs = new[] { new { tagId = "AABBCCDD", observedAtUtc = Now } }
            });
        }
        else
        {
            request.RequestUri = new Uri($"{baseUrl}/api/v1/race-monitoring/timing-reads");
            request.Content = JsonContent.Create(new
            {
                readId = Guid.NewGuid(),
                readerId,
                tagScheme = "EPC",
                tagId = "AABBCCDD",
                observedAtUtc = Now,
                timestampSource = "TestClock"
            });
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation(RfidGatewayAuthenticator.HeaderName, key);
        }

        using var response = await client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<Paired> Pair(MemoryRfidReaders store, string key)
    {
        var code = "code-" + Guid.NewGuid().ToString("N");
        var reader = RfidReader.Issue(
            RfidReaderSecrets.NewReaderId(),
            EventId,
            Guid.Parse("3b89c7a3-7345-47b4-b7c9-50f1bbc28fa1"),
            CheckpointId,
            RfidReaderSecrets.HashToken(code),
            Now,
            Now.AddMinutes(10));
        store.Add(reader);
        await store.SaveChangesAsync();
        var redeemed = await store.RedeemAsync(RfidReaderSecrets.HashToken(code), RfidReaderSecrets.HashToken(key), Now);
        return new Paired(redeemed!.ReaderId, key);
    }

    private sealed record Paired(string ReaderId, string ServiceKey);

    private sealed class Host : IAsyncDisposable
    {
        private readonly WebApplication _app;
        public string BaseUrl { get; }

        private Host(WebApplication app, string baseUrl)
        {
            _app = app;
            BaseUrl = baseUrl;
        }

        public static async Task<Host> StartAsync(MemoryRfidReaders store, RecordingMediator mediator)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = ["--urls", "http://127.0.0.1:0"],
                ContentRootPath = Path.GetTempPath()
            });
            var options = new RfidGatewayOptions
            {
                ServiceKey = DemoKey,
                Readers =
                [
                    new RfidReaderBinding
                    {
                        ReaderId = DemoReaderId,
                        EventId = EventId,
                        CheckpointId = CheckpointId
                    }
                ]
            };
            builder.Services.AddSingleton(options);
            builder.Services.AddSingleton<IRfidReaderRepository>(store);
            builder.Services.AddSingleton(new RfidGatewayAccess(options, store));
            builder.Services.AddSingleton<IMediator>(mediator);
            var app = builder.Build();
            var api = app.MapGroup("/api/v1/race-monitoring");
            api.MapRfidGatewayEndpoints();
            api.MapTimingReadEndpoint();
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.Single()
                .TrimEnd('/');
            return new Host(app, address);
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }

    private sealed class RecordingMediator : IMediator
    {
        public int Calls { get; private set; }
        public List<string> ReaderIds { get; } = [];

        public Task<TResponse> Send<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            Calls++;
            ReaderIds.Add(ReaderOf(request));
            return Task.FromResult(Create<TResponse>(request));
        }

        public Task Send<TRequest>(TRequest request, CancellationToken cancellationToken = default)
            where TRequest : IRequest
        {
            Calls++;
            return Task.CompletedTask;
        }

        public Task<object?> Send(object request, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<object?>(null);
        }

        public IAsyncEnumerable<TResponse> CreateStream<TResponse>(
            IStreamRequest<TResponse> request,
            CancellationToken cancellationToken = default)
            => Empty<TResponse>();

        public IAsyncEnumerable<object?> CreateStream(object request, CancellationToken cancellationToken = default)
            => Empty<object?>();

        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification
            => Task.CompletedTask;

        private static async IAsyncEnumerable<T> Empty<T>()
        {
            await Task.CompletedTask;
            yield break;
        }

        private static string ReaderOf(object request) => request switch
        {
            ClaimNextRfidReadRequestQuery query => query.ReaderId!,
            SubmitRfidObservationsCommand command => command.ReaderId!,
            IngestTimingReadCommand timing => timing.Body.ReaderId!,
            _ => ""
        };

        private static TResponse Create<TResponse>(object request)
        {
            object value = request switch
            {
                ClaimNextRfidReadRequestQuery query => new RfidGatewayPollDto(
                    "checkpoint", null, null, null, null, query.ReaderId, []),
                SubmitRfidObservationsCommand command => new RfidReadRequestDto(
                    command.RequestId, EventId, Guid.Empty, command.ReaderId!, "Observed", [], Now, Guid.Empty),
                IngestTimingReadCommand timing => new IngestTimingReadResult(
                    "Accepted", timing.Body.ReadId, timing.Body.ReadId, null, null, EventId, CheckpointId, Guid.Empty),
                _ => throw new InvalidOperationException(request.GetType().Name)
            };
            return (TResponse)value;
        }
    }
}
