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

    Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(LocalNetwork network, ScanType type, CancellationToken cancellationToken);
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
    private volatile LocalNetwork? _known;

    public NetworkScanner(IOptions<AgentOptions> options, ILogger<NetworkScanner> logger)
    {
        _adapterName = options.Value.AdapterName;
        _logger = logger;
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

    public async Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(LocalNetwork network, ScanType type, CancellationToken cancellationToken)
    {
        var clock = Stopwatch.StartNew();
        var hosts = NetworkSelection.Hosts(network.Subnet);

        var macs = await ArpSweepAsync(hosts, network.Address, cancellationToken);
        _logger.LogInformation("ARP found {Count} devices on {Subnet} after {Elapsed:F1} s", macs.Count, network.Subnet, clock.Elapsed.TotalSeconds);

        // This PC always answers for its own address, so an empty sweep means that the adapter went away.
        if (macs.IsEmpty)
            throw new InvalidOperationException("The ARP sweep got no answer, not even from this PC.");

        if (type == ScanType.Quick)
            return Merge(macs, [], new Dictionary<IPAddress, string>());

        var responders = await PingSweepAsync(hosts, cancellationToken);
        foreach (var address in responders.Where(address => !macs.ContainsKey(address)))
            _logger.LogDebug("{Address} answered ping but not ARP, so it is dropped", address);
        _logger.LogInformation("Ping got {Count} answers after {Elapsed:F1} s", responders.Count, clock.Elapsed.TotalSeconds);

        var hostnames = await LookUpHostnamesAsync(macs.Keys, cancellationToken);
        _logger.LogInformation("Found {Count} hostnames after {Elapsed:F1} s", hostnames.Count, clock.Elapsed.TotalSeconds);

        return Merge(macs, responders, hostnames);
    }

    internal static IReadOnlyList<DiscoveredDevice> Merge(
        IReadOnlyDictionary<IPAddress, string> macs, IReadOnlyCollection<IPAddress> pingResponders, IReadOnlyDictionary<IPAddress, string> hostnames) =>
        [.. macs
            .OrderBy(pair => BitConverter.ToUInt32([.. pair.Key.GetAddressBytes().Reverse()]))
            .Select(pair => new DiscoveredDevice(pair.Value, pair.Key.ToString(), hostnames.GetValueOrDefault(pair.Key),
                pingResponders.Contains(pair.Key) ? [DiscoverySource.Arp, DiscoverySource.Icmp] : [DiscoverySource.Arp]))];

    internal static string? CleanHostname(string? hostname, IPAddress address)
    {
        var name = hostname?.Trim().TrimEnd('.');
        if (string.IsNullOrEmpty(name) || name == address.ToString())
            return null;
        return name.Length <= 253 ? name : name[..253];
    }

    private void ForgetGateway(object? sender, EventArgs e) => _known = null;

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
