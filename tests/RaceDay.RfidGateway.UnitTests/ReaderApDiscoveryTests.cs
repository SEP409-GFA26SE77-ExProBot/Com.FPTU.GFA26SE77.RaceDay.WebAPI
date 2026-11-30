using System.Net;
using System.Net.Sockets;
using RaceDay.RfidGateway.Setup;
using RaceDay.RfidGateway.Ypd202;
using Xunit.Abstractions;

namespace RaceDay.RfidGateway.UnitTests;

public sealed class ReaderApDiscoveryTests
{
    private readonly ITestOutputHelper _output;

    public ReaderApDiscoveryTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public async Task Selected_adapter_is_the_only_address_probed()
    {
        var wifi = Adapter("wifi", "Wi-Fi", "192.168.4.20", 24, "192.168.4.1");
        var ethernet = Adapter("eth", "Ethernet", "10.0.0.8", 24, "10.0.0.1");
        var calls = new List<string>();

        var attempt = await ReaderApDiscovery.ProbeSelectedAsync(
            wifi,
            8899,
            TimeSpan.FromSeconds(1),
            CancellationToken.None,
            (local, gateway, port, _, _) =>
            {
                calls.Add($"{local}->{gateway}:{port}");
                return Task.FromResult(new ReaderApProbeResult(true, false, ReaderDiscoveryGate.TcpOpenMessage));
            });

        Assert.Equal(["192.168.4.20->192.168.4.1:8899"], calls);
        Assert.True(attempt.Probed);
        Assert.True(attempt.Result.TcpOpen);
        Assert.False(attempt.Result.DeviceIdentified);
        Assert.Equal(ReaderDiscoveryGate.TcpOpenMessage, attempt.Result.Message);
        Assert.DoesNotContain("Đang kết nối", attempt.Result.Message);
        Assert.DoesNotContain("đã nhận diện", attempt.Result.Message);
        Assert.NotEqual(ethernet.Ipv4Gateways[0], attempt.Candidate.Gateway);
    }

    [Fact]
    public async Task Adapter_without_an_ipv4_gateway_asks_for_a_manual_address_and_opens_no_socket()
    {
        var adapter = Adapter("wifi", "Wi-Fi", "169.254.10.5", 16);
        var called = false;

        var attempt = await ReaderApDiscovery.ProbeSelectedAsync(
            adapter,
            8899,
            TimeSpan.FromSeconds(1),
            CancellationToken.None,
            (_, _, _, _, _) =>
            {
                called = true;
                return Task.FromResult(new ReaderApProbeResult(true, false, "không được gọi"));
            });

        Assert.False(called);
        Assert.True(attempt.NeedsManual);
        Assert.Null(attempt.Candidate.Gateway);
        Assert.Contains("thủ công", attempt.Candidate.Message);
    }

    [Fact]
    public void Several_ipv4_addresses_stay_visible_and_the_source_matches_the_gateway_subnet()
    {
        var adapter = new NetworkAdapterSnapshot(
            "wifi",
            "Wi-Fi",
            "Wireless",
            IsUp: true,
            IsLoopback: false,
            [
                new Ipv4Unicast(IPAddress.Parse("192.168.4.20"), 24),
                new Ipv4Unicast(IPAddress.Parse("172.16.0.5"), 16)
            ],
            [IPAddress.Parse("192.168.4.1")]);

        var text = NetworkAdapterCatalog.Describe(adapter);
        var candidate = ReaderApCandidate.Resolve(adapter);

        Assert.Contains("192.168.4.20/24", text);
        Assert.Contains("172.16.0.5/16", text);
        Assert.Contains("192.168.4.1", text);
        Assert.Equal(ApCandidateKind.Ready, candidate.Kind);
        Assert.Equal(IPAddress.Parse("192.168.4.1"), candidate.Gateway);
        Assert.Equal(IPAddress.Parse("192.168.4.20"), candidate.LocalAddress);
    }

    [Fact]
    public void More_than_one_ipv4_gateway_is_not_guessed()
    {
        var adapter = new NetworkAdapterSnapshot(
            "wifi",
            "Wi-Fi",
            "Wireless",
            true,
            false,
            [new Ipv4Unicast(IPAddress.Parse("192.168.4.20"), 24)],
            [IPAddress.Parse("192.168.4.1"), IPAddress.Parse("192.168.4.2")]);

        var candidate = ReaderApCandidate.Resolve(adapter);

        Assert.Equal(ApCandidateKind.NeedManual, candidate.Kind);
        Assert.Null(candidate.Gateway);
        Assert.Contains("thủ công", candidate.Message);
    }

    [Fact]
    public void No_adapter_asks_for_a_manual_address()
    {
        var candidate = ReaderApCandidate.Resolve(null);

        Assert.Equal(ApCandidateKind.NeedManual, candidate.Kind);
        Assert.Contains("thủ công", candidate.Message);
    }

    [Fact]
    public async Task Open_tcp_port_is_not_reported_as_an_identified_reader_and_sends_no_bytes()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var accept = listener.AcceptTcpClientAsync();

        var result = await ReaderApProbe.ProbeAsync(
            IPAddress.Loopback,
            IPAddress.Loopback,
            port,
            TimeSpan.FromSeconds(2),
            CancellationToken.None);

        Assert.True(result.TcpOpen);
        Assert.False(result.DeviceIdentified);
        Assert.Equal(ReaderDiscoveryGate.TcpOpenMessage, result.Message);
        using var server = await accept;
        var remote = (IPEndPoint)server.Client.RemoteEndPoint!;
        Assert.Equal(IPAddress.Loopback, remote.Address);
        using var stream = server.GetStream();
        var buffer = new byte[32];
        var received = 0;
        try
        {
            using var readLimit = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            received = await stream.ReadAsync(buffer, readLimit.Token);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException)
        {
            received = 0;
        }

        Assert.Equal(0, received);
        Assert.DoesNotContain(Ypd202Protocol.Header, buffer);
        Assert.DoesNotContain(Ypd202Protocol.InventoryCommand, buffer.Take(received));
    }

    [Fact]
    public async Task Probe_times_out_without_opening_the_host_as_connected()
    {
        var result = await ReaderApProbe.ProbeAsync(
            IPAddress.Loopback,
            IPAddress.Parse("203.0.113.1"),
            8899,
            TimeSpan.FromMilliseconds(40),
            CancellationToken.None,
            async (_, _, token) => await Task.Delay(Timeout.Infinite, token));

        Assert.False(result.TcpOpen);
        Assert.False(result.Cancelled);
        Assert.False(result.DeviceIdentified);
        Assert.Contains("Hết thời gian chờ", result.Message);
        Assert.Contains("thủ công", result.Message);
    }

    [Fact]
    public async Task Changing_the_selection_discards_the_probe_and_keeps_the_typed_host()
    {
        using var cts = new CancellationTokenSource();
        var started = 4;
        var probe = ReaderApProbe.ProbeAsync(
            IPAddress.Loopback,
            IPAddress.Loopback,
            9,
            TimeSpan.FromSeconds(5),
            cts.Token,
            async (_, _, token) => await Task.Delay(Timeout.Infinite, token));
        cts.Cancel();
        var result = await probe;
        var decision = ReaderDiscoveryGate.Decide(
            "10.9.9.9",
            "192.168.4.1",
            result.TcpOpen,
            result.Cancelled,
            confirmed: true,
            apply: ReaderDiscoveryGate.ShouldApply(started, started + 1, closed: false));

        Assert.True(result.Cancelled);
        Assert.False(decision.UpdateHost);
        Assert.Equal("10.9.9.9", decision.Host);
    }

    [Fact]
    public void Gateway_running_or_another_probe_blocks_a_new_search()
    {
        Assert.False(ReaderDiscoveryGate.CanStart(gatewayRunning: true, probeInProgress: false));
        Assert.False(ReaderDiscoveryGate.CanStart(gatewayRunning: false, probeInProgress: true));
        Assert.True(ReaderDiscoveryGate.CanStart(gatewayRunning: false, probeInProgress: false));
        Assert.False(ReaderDiscoveryGate.OffersSearch(accessPointMode: false));
        Assert.True(ReaderDiscoveryGate.OffersSearch(accessPointMode: true));
    }

    [Fact]
    public void Closed_form_or_declined_confirmation_does_not_replace_the_typed_host()
    {
        var declined = ReaderDiscoveryGate.Decide("10.1.1.1", "192.168.4.1", true, false, confirmed: false, apply: true);
        var closed = ReaderDiscoveryGate.Decide(
            "10.1.1.1",
            "192.168.4.1",
            true,
            false,
            confirmed: true,
            apply: ReaderDiscoveryGate.ShouldApply(2, 2, closed: true));
        var accepted = ReaderDiscoveryGate.Decide("10.1.1.1", "192.168.4.1", true, false, confirmed: true, apply: true);

        Assert.False(declined.UpdateHost);
        Assert.Equal("10.1.1.1", declined.Host);
        Assert.False(closed.UpdateHost);
        Assert.True(accepted.UpdateHost);
        Assert.Equal("192.168.4.1", accepted.Host);
    }

    [Theory]
    [InlineData("", 8899)]
    [InlineData("   ", 8899)]
    [InlineData("8899", 8899)]
    [InlineData("9000", 9000)]
    public void Port_defaults_to_8899_when_blank(string raw, int expected)
    {
        Assert.True(ReaderApPort.TryResolve(raw, out var port, out var error));
        Assert.Null(error);
        Assert.Equal(expected, port);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("65536")]
    public void Invalid_port_is_rejected(string raw)
    {
        Assert.False(ReaderApPort.TryResolve(raw, out _, out var error));
        Assert.Contains("8899", error);
    }

    [Fact]
    public void Live_adapters_are_active_and_each_ipv4_address_is_shown()
    {
        var adapters = NetworkAdapterCatalog.ListActive();
        _output.WriteLine($"active-adapters={adapters.Count}");
        foreach (var adapter in adapters)
        {
            Assert.True(adapter.IsUp);
            Assert.False(adapter.IsLoopback);
            var text = NetworkAdapterCatalog.Describe(adapter);
            _output.WriteLine(text);
            foreach (var unicast in adapter.Unicasts)
            {
                Assert.Contains(unicast.Address.ToString(), text);
            }

            foreach (var gateway in adapter.Ipv4Gateways)
            {
                Assert.Contains(gateway.ToString(), text);
            }
        }
    }

    private static NetworkAdapterSnapshot Adapter(string id, string name, string address, int prefix, string? gateway = null)
    {
        var gateways = gateway is null ? Array.Empty<IPAddress>() : new[] { IPAddress.Parse(gateway) };
        return new NetworkAdapterSnapshot(
            id,
            name,
            name + " adapter",
            IsUp: true,
            IsLoopback: false,
            [new Ipv4Unicast(IPAddress.Parse(address), prefix)],
            gateways);
    }
}
