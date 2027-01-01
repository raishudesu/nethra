using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace Nethra.ScannerAgent;

/// <summary>Type and RecordType stay text, so that a request from a newer API can still be read and refused.</summary>
/// <param name="Target">A host name or IPv4 address, or the MAC address for Wake-on-LAN. Only a label for Wifi.</param>
public sealed record ToolRequest(Guid Id, string Type, string Subnet, string Target, string? RecordType = null);

/// <summary>One router on the way. Both values are null when it did not answer.</summary>
public sealed record ToolHop(string? Address, double? Ms);

/// <summary>Outcome is Answered, NotFound, Truncated, Failed or NoAnswer.</summary>
public sealed record DnsAnswer(string? Server, string Outcome, double? Ms, IReadOnlyList<string> Records);

/// <summary>Address is the one that was contacted. A null ping was lost.</summary>
public sealed record ToolResult(
    string? Error = null, string? Address = null, IReadOnlyList<double?>? Pings = null, IReadOnlyList<ToolHop>? Hops = null,
    bool Reached = false, IReadOnlyList<DnsAnswer>? Dns = null, WifiReport? Wifi = null);

/// <summary>The tools a user can start. Every count, limit and port is fixed here, and no process is started.</summary>
internal static partial class NetworkTools
{
    internal const int MaxHops = 30;
    private const int Pings = 4;
    private const int TraceRounds = 2;
    private const int MaxRecords = 20;
    private const int WakePackets = 3;
    private const int WakePort = 9;
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan ResolveTimeout = TimeSpan.FromSeconds(5);
    private static readonly IPEndPoint PublicResolver = new(IPAddress.Parse("1.1.1.1"), 53);

    private static readonly Dictionary<string, int> RecordTypes = new()
    {
        ["A"] = DnsMessage.A, ["AAAA"] = DnsMessage.Aaaa, ["CNAME"] = DnsMessage.Cname,
        ["MX"] = DnsMessage.Mx, ["NS"] = DnsMessage.Ns, ["TXT"] = DnsMessage.Txt,
    };

    // Everything that IANA does not list as globally reachable.
    private static readonly IPNetwork[] NotPublic =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
            "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
        }.Select(range => IPNetwork.Parse(range)),
    ];

    /// <summary>Throws with a message for the user when the request is refused.</summary>
    public static async Task<ToolResult> RunAsync(LocalNetwork network, ToolRequest request, CancellationToken cancellationToken)
    {
        if (request.Subnet != network.Subnet.ToString())
            throw new InvalidOperationException($"The request is for {request.Subnet}, but this agent is on {network.Subnet}.");

        switch (request.Type)
        {
            case "Ping":
            {
                var address = await ResolveAsync(network.Subnet, request.Target, LookUpAsync, cancellationToken);
                var pings = new List<double?>();
                for (var i = 0; i < Pings; i++)
                    pings.Add(await ConnectionProbe.PingAsync(address, cancellationToken));
                return new ToolResult(Address: address.ToString(), Pings: pings);
            }
            case "Traceroute":
            {
                var address = await ResolveAsync(network.Subnet, request.Target, LookUpAsync, cancellationToken);
                var (hops, reached) = await TraceAsync(ttl => ProbeHopAsync(address, ttl, cancellationToken));
                return new ToolResult(Address: address.ToString(), Hops: hops, Reached: reached);
            }
            case "DnsLookup" when RecordTypes.TryGetValue(request.RecordType ?? "", out var type):
            {
                if (!IsName(request.Target))
                    throw new InvalidOperationException("This is not a valid name.");
                var labels = request.Target.TrimEnd('.').Split('.');
                return new ToolResult(Dns: await Task.WhenAll(
                    AskAsync(ConnectionProbe.GetDnsServers(network.Name), labels, type, cancellationToken),
                    AskAsync([PublicResolver], labels, type, cancellationToken)));
            }
            case "WakeOnLan":
                await WakeAsync(network, MagicPacket(request.Target), cancellationToken);
                return new ToolResult();
            default:
                throw new InvalidOperationException("The scanner agent does not know this tool. It may be older than the API.");
        }
    }

    /// <summary>The own subnet without its network and broadcast address, and public addresses.</summary>
    internal static bool IsAllowed(IPNetwork subnet, IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork
        && (NetworkSelection.Hosts(subnet).Contains(address) || !NotPublic.Any(range => range.Contains(address)));

    // The last label starts with a letter, so short and hexadecimal forms of an address, such as 127.1 and 0x7f.1, are no names.
    internal static bool IsName(string name) => name.Length <= 253 && NamePattern().IsMatch(name);

    /// <summary>Returns the address to contact. The caller uses only this one, so a second DNS answer cannot lead somewhere else.</summary>
    internal static async Task<IPAddress> ResolveAsync(
        IPNetwork subnet, string target, Func<string, CancellationToken, Task<IPAddress[]>> lookUp, CancellationToken cancellationToken)
    {
        IPAddress[] addresses;
        if (IsName(target))
            addresses = await lookUp(target, cancellationToken);
        else if (IPAddress.TryParse(target, out var literal) && literal.ToString() == target)
            addresses = [literal];
        else
            throw new InvalidOperationException("This is not a valid host name or IPv4 address.");

        return addresses.FirstOrDefault(address => IsAllowed(subnet, address))
            ?? throw new InvalidOperationException(addresses.Length == 0
                ? "The name has no IPv4 address."
                : $"{addresses[0]} is refused. Only public addresses and {subnet} are allowed.");
    }

    /// <summary>
    /// Probes all distances at once, which takes seconds instead of minutes, then the silent ones again. Every router still gets one
    /// packet for each round.
    /// </summary>
    internal static async Task<(IReadOnlyList<ToolHop> Hops, bool Reached)> TraceAsync(Func<int, Task<HopReply?>> probe)
    {
        var replies = new HopReply?[MaxHops];
        var end = MaxHops;
        for (var round = 0; round < TraceRounds; round++)
        {
            await Task.WhenAll(Enumerable.Range(0, end).Where(i => replies[i] is null).Select(async i => replies[i] = await probe(i + 1)));
            var last = Array.FindIndex(replies, reply => reply is { IsLast: true });
            if (last >= 0)
                end = last + 1;
        }

        var answered = Array.FindLastIndex(replies, end - 1, reply => reply is not null) + 1;
        return ([.. replies.Take(answered).Select(reply => new ToolHop(reply?.Address.ToString(), reply?.Ms))],
            answered > 0 && replies[answered - 1]!.Status == IPStatus.Success);
    }

    internal sealed record HopReply(IPStatus Status, IPAddress Address, double Ms)
    {
        public bool IsLast => Status is not (IPStatus.TtlExpired or IPStatus.TimeExceeded);
    }

    internal static byte[] MagicPacket(string macAddress)
    {
        if (!MacPattern().IsMatch(macAddress))
            throw new InvalidOperationException("This is not a valid MAC address.");
        var mac = Convert.FromHexString(macAddress.Replace(":", ""));
        return [.. Enumerable.Repeat((byte)0xFF, 6), .. Enumerable.Repeat(mac, 16).SelectMany(bytes => bytes)];
    }

    /// <summary>Asks the servers one after the other until one answers.</summary>
    internal static async Task<DnsAnswer> AskAsync(IEnumerable<IPEndPoint> servers, string[] labels, int type, CancellationToken cancellationToken)
    {
        IPEndPoint? asked = null;
        foreach (var server in servers)
        {
            asked = server;
            var start = Stopwatch.GetTimestamp();
            if (await ConnectionProbe.ExchangeAsync(server, labels, type, cancellationToken) is not { } answer)
                continue;
            if (IsTruncated(answer))
                answer = await ExchangeTcpAsync(server, labels, type, cancellationToken) ?? answer;

            var outcome = (answer[3] & 0x0F) switch { 0 => IsTruncated(answer) ? "Truncated" : "Answered", 3 => "NotFound", _ => "Failed" };
            return new DnsAnswer(server.Address.ToString(), outcome, Stopwatch.GetElapsedTime(start).TotalMilliseconds, DnsMessage.Values(answer, type, MaxRecords));
        }
        return new DnsAnswer(asked?.Address.ToString(), "NoAnswer", null, []);
    }

    private static bool IsTruncated(byte[] answer) => (answer[2] & 2) != 0;

    /// <summary>The same question over TCP, which has room for long answers. Null when that does not work.</summary>
    private static async Task<byte[]?> ExchangeTcpAsync(IPEndPoint server, string[] labels, int type, CancellationToken cancellationToken)
    {
        var (query, id) = ConnectionProbe.CreateQuery(labels, type);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(ProbeTimeout);
        try
        {
            using var client = new TcpClient(server.AddressFamily);
            await client.ConnectAsync(server, limit.Token);
            var stream = client.GetStream();
            await stream.WriteAsync((byte[])[(byte)(query.Length >> 8), (byte)query.Length, .. query], limit.Token);
            var length = new byte[2];
            await stream.ReadExactlyAsync(length, limit.Token);
            var answer = new byte[BinaryPrimitives.ReadUInt16BigEndian(length)];
            await stream.ReadExactlyAsync(answer, limit.Token);
            return ConnectionProbe.IsAnswer(answer, id) ? answer : null;
        }
        catch (Exception ex) when (ex is SocketException or IOException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private static async Task<IPAddress[]> LookUpAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return await Dns.GetHostAddressesAsync(name, AddressFamily.InterNetwork, cancellationToken).WaitAsync(ResolveTimeout, cancellationToken);
        }
        catch (Exception ex) when (ex is SocketException or TimeoutException)
        {
            throw new InvalidOperationException("The name was not found.", ex);
        }
    }

    private static async Task<HopReply?> ProbeHopAsync(IPAddress address, int ttl, CancellationToken cancellationToken)
    {
        using var ping = new Ping();
        try
        {
            // The reply has no time when a router on the way sent it.
            var start = Stopwatch.GetTimestamp();
            var reply = await ping.SendPingAsync(address, ProbeTimeout, new byte[32], new PingOptions(ttl, dontFragment: true), cancellationToken);
            return reply.Status == IPStatus.TimedOut ? null : new HopReply(reply.Status, reply.Address, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        catch (PingException)
        {
            return null;
        }
    }

    private static async Task WakeAsync(LocalNetwork network, byte[] packet, CancellationToken cancellationToken)
    {
        var last = BinaryPrimitives.ReadUInt32BigEndian(network.Subnet.BaseAddress.GetAddressBytes()) | (uint.MaxValue >> network.Subnet.PrefixLength);
        var broadcast = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(broadcast, last);

        using var client = new UdpClient(new IPEndPoint(network.Address, 0)) { EnableBroadcast = true };
        // Wi-Fi does not repeat a lost broadcast.
        for (var i = 0; i < WakePackets; i++)
            await client.SendAsync(packet, new IPEndPoint(new IPAddress(broadcast), WakePort), cancellationToken);
    }

    [GeneratedRegex(@"\A([A-Za-z0-9_]([A-Za-z0-9_-]{0,62})\.)*[A-Za-z][A-Za-z0-9-]{0,62}\.?\z")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"\A[0-9A-F]{2}(:[0-9A-F]{2}){5}\z")]
    private static partial Regex MacPattern();
}
