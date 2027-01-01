using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Extensions.Options;

namespace Nethra.ScannerAgent;

public interface INetworkScanner
{
    /// <summary>Finds the current network, or throws <see cref="NoUsableNetworkException"/>.</summary>
    LocalNetwork Detect();

    /// <param name="sources">What a full scan uses besides ARP and the hostname lookup. Null means everything.</param>
    Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(
        LocalNetwork network, ScanType type, IReadOnlyCollection<DiscoverySource>? sources, CancellationToken cancellationToken);

    /// <summary>Returns the open TCP ports of one device, or throws when the address is not, or no longer, that device.</summary>
    Task<IReadOnlyList<int>> InspectAsync(LocalNetwork network, ScanTarget target, CancellationToken cancellationToken);

    /// <summary>Measures the internet connection of this PC.</summary>
    Task<SpeedResult> MeasureSpeedAsync(CancellationToken cancellationToken);

    /// <summary>Takes one sample of the connection, which takes up to about 5 seconds.</summary>
    Task<ConnectionSample> MeasureConnectionAsync(LocalNetwork network, CancellationToken cancellationToken);

    /// <summary>Runs one tool, or throws with a message for the user.</summary>
    Task<ToolResult> RunToolAsync(LocalNetwork network, ToolRequest request, CancellationToken cancellationToken);
}

public sealed class NetworkScanner : INetworkScanner, IDisposable
{
    // Each absent host blocks a thread for about 3 seconds, so a /24 needs two rounds and a /22 needs eight.
    private const int ArpThreads = 128;
    private const int PingConcurrency = 64;
    private static readonly TimeSpan PingTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HostnameTimeout = TimeSpan.FromSeconds(3);

    private readonly string? _adapterName;
    private readonly ILogger<NetworkScanner> _logger;
    // A Wi-Fi scan leaves the channel for moments, which would look like a bad connection in a measurement.
    private readonly SemaphoreSlim _line = new(1, 1);
    private readonly WifiReader _wifi;
    private volatile LocalNetwork? _known;

    public NetworkScanner(IOptions<AgentOptions> options, ILogger<NetworkScanner> logger)
    {
        _adapterName = options.Value.AdapterName;
        _logger = logger;
        _wifi = new WifiReader(() => new Wlan(), _line);
        NetworkChange.NetworkAddressChanged += ForgetGateway;
    }

    public void Dispose() => NetworkChange.NetworkAddressChanged -= ForgetGateway;

    public LocalNetwork Detect()
    {
        var known = _known;
        var network = NetworkSelection.Select(WindowsNetwork.GetAdapterAddresses(), WindowsNetwork.GetDefaultRouteInterface(), _adapterName);
        if (known is not null && known with { GatewayMac = null } == network)
            return known;

        network = network with { GatewayMac = WindowsNetwork.ResolveMac(network.Gateway, network.Address) };
        if (network.GatewayMac is not null)
            _known = network;
        return network;
    }

    public async Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(
        LocalNetwork network, ScanType type, IReadOnlyCollection<DiscoverySource>? sources, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var hosts = NetworkSelection.Hosts(network.Subnet);

        var macs = await ArpSweepAsync(hosts, network.Address, cancellationToken);
        _logger.LogInformation("ARP found {Count} devices on {Subnet} after {Elapsed:F1} s", macs.Count, network.Subnet, clock.Elapsed.TotalSeconds);

        // This PC always answers for its own address, so an empty sweep means that the adapter went away.
        if (macs.IsEmpty)
            throw new InvalidOperationException("The ARP sweep got no answer, not even from this PC.");

        if (type == ScanType.Quick)
            return Merge(macs, [], new Dictionary<IPAddress, string>(), new Dictionary<IPAddress, MdnsDevice>(), new Dictionary<IPAddress, Advertised?>());

        bool Uses(DiscoverySource source) => sources?.Contains(source) ?? true;
        var pings = PingSweepAsync(Uses(DiscoverySource.Icmp) ? hosts : [], cancellationToken);
        var names = LookUpHostnamesAsync([.. macs.Keys], cancellationToken);
        var mdnsAnswers = OptionalAsync("mDNS", !Uses(DiscoverySource.Mdns) ? Nothing<MdnsDevice>() : MdnsDiscovery.RunAsync(network, MdnsDiscovery.Group, cancellationToken), cancellationToken);
        var ssdpAnswers = OptionalAsync("SSDP", !Uses(DiscoverySource.Ssdp) ? Nothing<Advertised?>() : SsdpDiscovery.RunAsync(network, SsdpDiscovery.Group, cancellationToken), cancellationToken);
        await Task.WhenAll(pings, names, mdnsAnswers, ssdpAnswers);
        var (responders, hostnames, mdns, ssdp) = (await pings, await names, await mdnsAnswers, await ssdpAnswers);

        // A sleeping device can miss the sweep and still announce itself, so it gets one more chance to show its MAC address.
        var missed = mdns.Keys.Union(ssdp.Keys).Where(address => !macs.ContainsKey(address)).Take(ArpThreads).ToArray();
        foreach (var (address, mac) in await ArpSweepAsync(missed, network.Address, cancellationToken))
            macs[address] = mac;

        foreach (var address in responders.Where(address => !macs.ContainsKey(address)))
            _logger.LogDebug("{Address} answered ping but not ARP, so it is dropped", address);
        _logger.LogInformation("Answers after {Elapsed:F1} s: {Pings} ping, {Hostnames} hostname, {Mdns} mDNS, {Ssdp} SSDP",
            clock.Elapsed.TotalSeconds, responders.Count, hostnames.Count, mdns.Count, ssdp.Count);

        return Merge(macs, responders, hostnames, mdns, ssdp);
    }

    public Task<IReadOnlyList<int>> InspectAsync(LocalNetwork network, ScanTarget target, CancellationToken cancellationToken) =>
        ServiceInspection.RunAsync(network, target, address => WindowsNetwork.ResolveMac(address, network.Address),
            (endpoint, token) => ServiceInspection.IsOpenAsync(network.Address, endpoint, token), cancellationToken);

    public async Task<SpeedResult> MeasureSpeedAsync(CancellationToken cancellationToken)
    {
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) };
        return await WithLineAsync(() => SpeedTest.RunAsync(handler, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), cancellationToken), cancellationToken);
    }

    public Task<ConnectionSample> MeasureConnectionAsync(LocalNetwork network, CancellationToken cancellationToken) =>
        WithLineAsync(() => ConnectionProbe.MeasureAsync(network, cancellationToken), cancellationToken);

    public async Task<ToolResult> RunToolAsync(LocalNetwork network, ToolRequest request, CancellationToken cancellationToken) =>
        request.Type == "Wifi"
            ? new ToolResult(Wifi: await _wifi.ReadAsync(network.Name, cancellationToken))
            : await NetworkTools.RunAsync(network, request, cancellationToken);

    private async Task<T> WithLineAsync<T>(Func<Task<T>> measure, CancellationToken cancellationToken)
    {
        await _line.WaitAsync(cancellationToken);
        try
        {
            return await measure();
        }
        finally
        {
            _line.Release();
        }
    }

    private static Task<IReadOnlyDictionary<IPAddress, T>> Nothing<T>() =>
        Task.FromResult<IReadOnlyDictionary<IPAddress, T>>(new Dictionary<IPAddress, T>());

    internal static IReadOnlyList<DiscoveredDevice> Merge(
        IReadOnlyDictionary<IPAddress, string> macs, IReadOnlyCollection<IPAddress> pingResponders, IReadOnlyDictionary<IPAddress, string> hostnames,
        IReadOnlyDictionary<IPAddress, MdnsDevice> mdns, IReadOnlyDictionary<IPAddress, Advertised?> ssdp) =>
        [.. macs
            .OrderBy(pair => BitConverter.ToUInt32([.. pair.Key.GetAddressBytes().Reverse()]))
            .Select(pair => new DiscoveredDevice(pair.Value, pair.Key.ToString(),
                hostnames.GetValueOrDefault(pair.Key) ?? mdns.GetValueOrDefault(pair.Key)?.Hostname,
                [
                    DiscoverySource.Arp,
                    .. pingResponders.Contains(pair.Key) ? [DiscoverySource.Icmp] : Array.Empty<DiscoverySource>(),
                    .. mdns.ContainsKey(pair.Key) ? [DiscoverySource.Mdns] : Array.Empty<DiscoverySource>(),
                    .. ssdp.ContainsKey(pair.Key) ? [DiscoverySource.Ssdp] : Array.Empty<DiscoverySource>(),
                ],
                Advertised.Combine(mdns.GetValueOrDefault(pair.Key)?.Advertised, ssdp.GetValueOrDefault(pair.Key))))];

    internal static string? CleanHostname(string? hostname, IPAddress address)
    {
        var name = hostname?.Trim().TrimEnd('.');
        if (string.IsNullOrEmpty(name) || name == address.ToString())
            return null;
        return name.Length <= 253 ? name : name[..253];
    }

    private void ForgetGateway(object? sender, EventArgs e) => _known = null;

    /// <summary>Turns a failure into an empty result, because these answers only add detail to a scan.</summary>
    private async Task<IReadOnlyDictionary<IPAddress, T>> OptionalAsync<T>(string protocol, Task<IReadOnlyDictionary<IPAddress, T>> discovery, CancellationToken cancellationToken)
    {
        try
        {
            return await discovery;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning("{Protocol} discovery failed and is left out of this scan: {Message}", protocol, ex.Message);
            return new Dictionary<IPAddress, T>();
        }
    }

    private static async Task<ConcurrentDictionary<IPAddress, string>> ArpSweepAsync(IPAddress[] hosts, IPAddress source, CancellationToken cancellationToken)
    {
        var macs = new ConcurrentDictionary<IPAddress, string>();
        var queue = new ConcurrentQueue<IPAddress>(hosts);

        void Work()
        {
            while (!cancellationToken.IsCancellationRequested && queue.TryDequeue(out var host))
                if (WindowsNetwork.ResolveMac(host, source) is { } mac)
                    macs[host] = mac;
        }

        // Dedicated threads, because blocking the thread pool would also delay the heartbeats.
        await Task.WhenAll(Enumerable.Range(0, Math.Min(ArpThreads, hosts.Length))
            .Select(_ => Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));
        cancellationToken.ThrowIfCancellationRequested();
        return macs;
    }

    private static async Task<IReadOnlyCollection<IPAddress>> PingSweepAsync(IPAddress[] hosts, CancellationToken cancellationToken)
    {
        var responders = new ConcurrentDictionary<IPAddress, bool>();
        await Parallel.ForEachAsync(hosts, new ParallelOptions { MaxDegreeOfParallelism = PingConcurrency, CancellationToken = cancellationToken }, async (host, token) =>
        {
            using var ping = new Ping();
            try
            {
                var reply = await ping.SendPingAsync(host, PingTimeout, cancellationToken: token);
                if (reply.Status == IPStatus.Success)
                    responders[host] = true;
            }
            catch (PingException)
            {
                // One host that cannot be pinged must not end the scan.
            }
        });
        return [.. responders.Keys];
    }

    private static async Task<IReadOnlyDictionary<IPAddress, string>> LookUpHostnamesAsync(IEnumerable<IPAddress> addresses, CancellationToken cancellationToken)
    {
        var hostnames = new ConcurrentDictionary<IPAddress, string>();
        await Parallel.ForEachAsync(addresses, new ParallelOptions { MaxDegreeOfParallelism = PingConcurrency, CancellationToken = cancellationToken }, async (address, token) =>
        {
            try
            {
                // Reverse lookup blocks its thread even in the async overload, so it gets its own thread and the timeout abandons it.
                var entry = await Task.Factory.StartNew(() => Dns.GetHostEntry(address), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
                    .WaitAsync(HostnameTimeout, token);
                if (CleanHostname(entry.HostName, address) is { } hostname)
                    hostnames[address] = hostname;
            }
            catch (Exception ex) when (ex is SocketException or TimeoutException or ArgumentException)
            {
                // Most home devices have no reverse record.
            }
        });
        return hostnames;
    }
}
