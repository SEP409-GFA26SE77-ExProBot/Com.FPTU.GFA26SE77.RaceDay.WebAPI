using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RaceDay.RfidGateway.Setup;

public sealed record Ipv4Unicast(IPAddress Address, int PrefixLength);

public sealed record NetworkAdapterSnapshot(
    string Id,
    string Name,
    string Description,
    bool IsUp,
    bool IsLoopback,
    IReadOnlyList<Ipv4Unicast> Unicasts,
    IReadOnlyList<IPAddress> Ipv4Gateways);

public enum ApCandidateKind
{
    Ready,
    NeedManual
}

public sealed record ApCandidate(ApCandidateKind Kind, IPAddress? Gateway, IPAddress? LocalAddress, string Message);

public readonly record struct ReaderApProbeResult(bool TcpOpen, bool Cancelled, string Message)
{
    public bool DeviceIdentified => false;
}

public readonly record struct HostDecision(bool UpdateHost, string Host);

public sealed record ReaderApAttempt(bool Probed, ReaderApProbeResult Result, ApCandidate Candidate)
{
    public bool NeedsManual => !Probed;
}

public static class ReaderDiscoveryGate
{
    public const string TcpOpenMessage = "TCP kết nối được, chưa xác minh thiết bị";

    public static bool OffersSearch(bool accessPointMode) => accessPointMode;

    public static bool CanStart(bool gatewayRunning, bool probeInProgress) =>
        !gatewayRunning && !probeInProgress;

    public static bool ShouldApply(int startedGeneration, int currentGeneration, bool closed) =>
        !closed && startedGeneration == currentGeneration;

    public static HostDecision Decide(
        string currentHost,
        string candidateHost,
        bool tcpOpen,
        bool cancelled,
        bool confirmed,
        bool apply)
    {
        if (apply && tcpOpen && confirmed && !cancelled && !string.IsNullOrWhiteSpace(candidateHost))
        {
            return new HostDecision(true, candidateHost);
        }

        return new HostDecision(false, currentHost);
    }
}

public static class ReaderApPort
{
    public static bool TryResolve(string? raw, out int port, out string? error)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            port = GatewayConfigRules.DefaultPort;
            error = null;
            return true;
        }

        if (!GatewayConfigRules.TryParsePort(raw, out port))
        {
            error = "Cổng không hợp lệ. Hãy nhập từ 1 đến 65535, hoặc để trống để dùng 8899.";
            return false;
        }

        error = null;
        return true;
    }
}

public static class NetworkAdapterCatalog
{
    public static IReadOnlyList<NetworkAdapterSnapshot> ListActive()
    {
        var result = new List<NetworkAdapterSnapshot>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up
                || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            IPInterfaceProperties properties;
            try
            {
                properties = nic.GetIPProperties();
            }
            catch (NetworkInformationException)
            {
                continue;
            }

            var unicasts = new List<Ipv4Unicast>();
            foreach (var unicast in properties.UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork
                    || IPAddress.IsLoopback(unicast.Address))
                {
                    continue;
                }

                unicasts.Add(new Ipv4Unicast(unicast.Address, unicast.PrefixLength));
            }

            var gateways = new List<IPAddress>();
            foreach (var gateway in properties.GatewayAddresses)
            {
                if (gateway.Address.AddressFamily == AddressFamily.InterNetwork)
                {
                    gateways.Add(gateway.Address);
                }
            }

            if (unicasts.Count == 0)
            {
                continue;
            }

            result.Add(new NetworkAdapterSnapshot(
                nic.Id,
                nic.Name,
                nic.Description,
                IsUp: true,
                IsLoopback: false,
                unicasts,
                gateways));
        }

        return result;
    }

    public static string Describe(NetworkAdapterSnapshot adapter)
    {
        var addresses = adapter.Unicasts.Count == 0
            ? "không có IPv4"
            : string.Join(", ", adapter.Unicasts.Select(item => $"{item.Address}/{item.PrefixLength}"));
        var gateways = adapter.Ipv4Gateways.Count == 0
            ? "không có gateway IPv4"
            : string.Join(", ", adapter.Ipv4Gateways.Select(address => address.ToString()));
        var label = string.IsNullOrWhiteSpace(adapter.Description)
            || string.Equals(adapter.Description, adapter.Name, StringComparison.Ordinal)
            ? adapter.Name
            : $"{adapter.Name} ({adapter.Description})";
        return $"{label} — {addresses} — gateway {gateways}";
    }
}

public static class ReaderApCandidate
{
    public static ApCandidate Resolve(NetworkAdapterSnapshot? adapter)
    {
        if (adapter is null)
        {
            return Manual("Chưa chọn adapter. Hãy chọn adapter Wi-Fi của đầu đọc, hoặc nhập IP thủ công.");
        }

        if (!adapter.IsUp || adapter.IsLoopback)
        {
            return Manual("Adapter không đang hoạt động. Hãy nhập IP thủ công.");
        }

        var unicasts = adapter.Unicasts
            .Where(item => item.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(item.Address))
            .ToList();
        if (unicasts.Count == 0)
        {
            return Manual("Adapter không có địa chỉ IPv4. Hãy nhập IP thủ công.");
        }

        var gateways = adapter.Ipv4Gateways.Where(IsUsableGateway).Distinct().ToList();
        if (gateways.Count == 0)
        {
            return Manual("Adapter không có gateway IPv4 phù hợp. Hãy nhập IP thủ công.");
        }

        if (gateways.Count > 1)
        {
            return Manual("Adapter có nhiều gateway IPv4. Hãy nhập IP thủ công.");
        }

        var gateway = gateways[0];
        var locals = unicasts.Where(item => SharesSubnet(item, gateway)).ToList();
        if (locals.Count != 1)
        {
            return Manual("Không xác định được một địa chỉ nguồn IPv4 trên adapter đã chọn. Hãy nhập IP thủ công.");
        }

        return new ApCandidate(
            ApCandidateKind.Ready,
            gateway,
            locals[0].Address,
            $"Sẽ thử một kết nối TCP tới {gateway} từ {locals[0].Address}.");
    }

    private static ApCandidate Manual(string message) =>
        new(ApCandidateKind.NeedManual, null, null, message);

    private static bool IsUsableGateway(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork
            || IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && !(bytes[0] == 169 && bytes[1] == 254);
    }

    private static bool SharesSubnet(Ipv4Unicast local, IPAddress gateway)
    {
        if (local.PrefixLength is < 1 or > 32)
        {
            return false;
        }

        var localBytes = local.Address.GetAddressBytes();
        var gatewayBytes = gateway.GetAddressBytes();
        if (localBytes.Length != 4 || gatewayBytes.Length != 4)
        {
            return false;
        }

        var fullBytes = local.PrefixLength / 8;
        var remainder = local.PrefixLength % 8;
        for (var index = 0; index < fullBytes; index++)
        {
            if (localBytes[index] != gatewayBytes[index])
            {
                return false;
            }
        }

        if (remainder == 0)
        {
            return true;
        }

        var mask = (byte)(0xFF << (8 - remainder));
        return (localBytes[fullBytes] & mask) == (gatewayBytes[fullBytes] & mask);
    }
}

public static class ReaderApProbe
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);

    public static Task<ReaderApProbeResult> ProbeAsync(
        IPAddress localAddress,
        IPAddress gateway,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        ProbeAsync(localAddress, gateway, port, timeout, cancellationToken, connect: null);

    internal static async Task<ReaderApProbeResult> ProbeAsync(
        IPAddress localAddress,
        IPAddress gateway,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Func<Socket, IPEndPoint, CancellationToken, Task>? connect)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            socket.Bind(new IPEndPoint(localAddress, 0));
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            var remote = new IPEndPoint(gateway, port);
            if (connect is null)
            {
                await socket.ConnectAsync(remote, timeoutSource.Token);
            }
            else
            {
                await connect(socket, remote, timeoutSource.Token);
            }

            return new ReaderApProbeResult(true, false, ReaderDiscoveryGate.TcpOpenMessage);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new ReaderApProbeResult(false, true, "Đã hủy tìm đầu đọc.");
        }
        catch (OperationCanceledException)
        {
            return new ReaderApProbeResult(
                false,
                false,
                $"Hết thời gian chờ khi thử {gateway}:{port}. Hãy nhập IP thủ công.");
        }
        catch (Exception ex)
        {
            return new ReaderApProbeResult(
                false,
                false,
                $"Không mở được TCP tới {gateway}:{port}. Hãy nhập IP thủ công. {ex.Message}");
        }
        finally
        {
            try
            {
                socket.Close();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}

public static class ReaderApDiscovery
{
    public static Task<ReaderApAttempt> ProbeSelectedAsync(
        NetworkAdapterSnapshot? selected,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken) =>
        ProbeSelectedAsync(selected, port, timeout, cancellationToken, probe: null);

    public static async Task<ReaderApAttempt> ProbeSelectedAsync(
        NetworkAdapterSnapshot? selected,
        int port,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Func<IPAddress, IPAddress, int, TimeSpan, CancellationToken, Task<ReaderApProbeResult>>? probe)
    {
        var candidate = ReaderApCandidate.Resolve(selected);
        if (candidate.Kind != ApCandidateKind.Ready || candidate.LocalAddress is null || candidate.Gateway is null)
        {
            return new ReaderApAttempt(false, default, candidate);
        }

        probe ??= (local, gateway, probePort, probeTimeout, token) =>
            ReaderApProbe.ProbeAsync(local, gateway, probePort, probeTimeout, token);
        var result = await probe(candidate.LocalAddress, candidate.Gateway, port, timeout, cancellationToken);
        return new ReaderApAttempt(true, result, candidate);
    }
}
