using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Nethra.ScannerAgent;

/// <summary>Finds the open TCP ports of one device that the user asked about.</summary>
internal static class ServiceInspection
{
    private const int Concurrency = 8;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(1.5);

    // Fixed on purpose. The API cannot ask for other ports, so a compromised API cannot turn the agent into a general port scanner.
    // The API alerts on a port that the previous inspection did not find, so a new entry here needs more than this list. See docs/scanner-design.md.
    internal static readonly int[] Ports =
    [
        21, 22, 23, 53, 80, 139, 443, 445, 515, 548, 554, 631, 1400, 1883, 2049, 3306, 3389, 5000, 5432,
        5900, 6379, 7000, 8008, 8009, 8080, 8123, 8443, 8883, 9100, 27017, 32400, 49152, 62078,
    ];

    /// <summary>Throws <see cref="InvalidOperationException"/> when the target is not, or no longer, the expected device.</summary>
    public static async Task<IReadOnlyList<int>> RunAsync(
        LocalNetwork network, ScanTarget target, Func<IPAddress, string?> resolveMac, Func<IPEndPoint, CancellationToken, Task<bool>> isOpen, CancellationToken cancellationToken)
    {
        // The text must be the normal form, because "192.168.257" and "0300.0250.1.1" are also valid addresses for .NET.
        if (!IPAddress.TryParse(target.IpAddress, out var address) || address.ToString() != target.IpAddress || !NetworkSelection.Hosts(network.Subnet).Contains(address))
            throw new InvalidOperationException($"The target {target.IpAddress} is not a device address in {network.Subnet}.");

        await CheckMacAsync("before");
        var open = new ConcurrentBag<int>();
        await Parallel.ForEachAsync(Ports, new ParallelOptions { MaxDegreeOfParallelism = Concurrency, CancellationToken = cancellationToken }, async (port, token) =>
        {
            if (await isOpen(new IPEndPoint(address, port), token))
                open.Add(port);
        });
        await CheckMacAsync("after");
        return [.. open.Order()];

        async Task CheckMacAsync(string moment)
        {
            // ARP blocks its thread, so it gets its own thread and a cancel abandons it.
            var mac = await Task.Factory.StartNew(() => resolveMac(address), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(cancellationToken);
            if (mac is null)
                throw new InvalidOperationException($"{address} did not answer ARP {moment} the port check.");
            if (!mac.Equals(target.MacAddress, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{address} belonged to {mac} instead of {target.MacAddress} {moment} the port check.");
        }
    }

    /// <summary>Opens a connection from the given local address and closes it again without sending anything.</summary>
    public static async Task<bool> IsOpenAsync(IPAddress source, IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ConnectTimeout);
        try
        {
            socket.Bind(new IPEndPoint(source, 0));
            await socket.ConnectAsync(endpoint, limit.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        // Any other error is a problem of this PC, and calling the port closed would be wrong.
        catch (SocketException ex) when (ex.SocketErrorCode is SocketError.ConnectionRefused or SocketError.ConnectionReset or SocketError.TimedOut or SocketError.HostUnreachable)
        {
            return false;
        }
    }
}
