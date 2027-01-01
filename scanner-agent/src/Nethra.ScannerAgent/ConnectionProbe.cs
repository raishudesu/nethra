using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Nethra.ScannerAgent;

/// <summary>One measurement. Each time is in milliseconds, and null when there was no answer.</summary>
public sealed record ConnectionSample(DateTime MeasuredAt, bool GatewaySeen, double? GatewayMs, double? InternetMs, double? DnsMs);

/// <summary>Measures whether the router, the internet and DNS answer, and how fast.</summary>
internal static class ConnectionProbe
{
    private const int MaxDnsServers = 2;
    private static readonly IPAddress Internet = IPAddress.Parse("1.1.1.1");
    private static readonly string[] DnsQuestion = ["cloudflare", "com"];
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public static async Task<ConnectionSample> MeasureAsync(LocalNetwork network, CancellationToken cancellationToken)
    {
        var measuredAt = DateTime.UtcNow;
        var gateway = PingAsync(network.Gateway, cancellationToken);
        var internet = PingAsync(Internet, cancellationToken);
        var dns = AskDnsAsync(GetDnsServers(network.Name), cancellationToken);
        await Task.WhenAll(gateway, internet, dns);

        var gatewaySeen = await gateway is not null;
        // Some routers ignore pings. Only worth a question when the internet does not prove that the router works.
        if (!gatewaySeen && await internet is null)
        {
            // A thread of its own, because this blocks for about 3 seconds without an answer.
            gatewaySeen = await Task.Factory.StartNew(() => WindowsNetwork.ResolveMac(network.Gateway, network.Address) is not null,
                CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default).WaitAsync(cancellationToken);
        }

        return new ConnectionSample(measuredAt, gatewaySeen, await gateway, await internet, await dns);
    }

    internal static async Task<double?> PingAsync(IPAddress address, CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        try
        {
            // The reply itself only has whole milliseconds, which is too coarse for a router.
            var start = Stopwatch.GetTimestamp();
            var reply = await ping.SendPingAsync(address, Timeout, cancellationToken: cancellationToken);
            return reply.Status == IPStatus.Success ? Stopwatch.GetElapsedTime(start).TotalMilliseconds : null;
        }
        catch (PingException)
        {
            return null;
        }
    }

    /// <summary>Asks the servers one after the other, as Windows does, but without the DNS cache of Windows.</summary>
    internal static async Task<double?> AskDnsAsync(IEnumerable<IPEndPoint> servers, CancellationToken cancellationToken)
    {
        var start = Stopwatch.GetTimestamp();
        foreach (var server in servers)
            if (await ExchangeAsync(server, DnsQuestion, DnsMessage.A, cancellationToken) is { } answer
                && (answer[3] & 0x0F) == 0 && BinaryPrimitives.ReadUInt16BigEndian(answer.AsSpan(6)) > 0)
                return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return null;
    }

    internal static (byte[] Query, ushort Id) CreateQuery(string[] labels, int type)
    {
        var query = DnsMessage.Query(type, labels, unicastAnswer: false) ?? throw new InvalidOperationException("This is not a valid name.");
        var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
        BinaryPrimitives.WriteUInt16BigEndian(query, id);
        query[2] = 1; // Recursion desired.
        return (query, id);
    }

    // A late answer to an older question has another id.
    internal static bool IsAnswer(ReadOnlySpan<byte> message, ushort id) =>
        message.Length >= 12 && BinaryPrimitives.ReadUInt16BigEndian(message) == id && (message[2] & 0x80) != 0;

    /// <summary>Returns the answer of the server, whatever it says, or null when none came.</summary>
    internal static async Task<byte[]?> ExchangeAsync(IPEndPoint server, string[] labels, int type, CancellationToken cancellationToken)
    {
        var (query, id) = CreateQuery(labels, type);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Timeout);
        try
        {
            using var socket = new Socket(server.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            await socket.ConnectAsync(server, limit.Token);
            await socket.SendAsync(query, limit.Token);
            var answer = new byte[4096];
            while (true)
            {
                var length = await socket.ReceiveAsync(answer, limit.Token);
                if (IsAnswer(answer.AsSpan(0, length), id))
                    return answer[..length];
            }
        }
        catch (Exception ex) when (ex is SocketException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    internal static IEnumerable<IPEndPoint> GetDnsServers(string adapterName)
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.Name == adapterName)
                .SelectMany(adapter => adapter.GetIPProperties().DnsAddresses)
                // Windows lists site-local placeholders when there is no IPv6 server.
                .Where(address => !address.IsIPv6SiteLocal)
                .Take(MaxDnsServers)
                .Select(address => new IPEndPoint(address, 53))];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}
