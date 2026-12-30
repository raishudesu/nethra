using System.Buffers.Binary;
using System.Net;

namespace Nethra.ScannerAgent;

/// <summary>The network this agent scans. Two equal values mean that the agent is still on the same network.</summary>
public sealed record LocalNetwork(string Name, IPAddress Address, IPNetwork Subnet, IPAddress Gateway, string? GatewayMac);

/// <summary>One IPv4 address of a Windows adapter, as plain data.</summary>
public sealed record AdapterAddress(string AdapterName, int InterfaceIndex, bool IsUp, IPAddress Address, int PrefixLength, IReadOnlyList<IPAddress> Gateways);

public sealed class NoUsableNetworkException(string message) : Exception(message);

public static class NetworkSelection
{
    private static readonly IPNetwork[] PrivateRanges =
        [IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16")];

    /// <summary>Prefers the adapter that Windows uses for its default route, which is the one with the lowest metric.</summary>
    public static LocalNetwork Select(IEnumerable<AdapterAddress> addresses, int defaultRouteInterface, string? adapterName)
    {
        var chosen = addresses
            .Where(a => string.IsNullOrWhiteSpace(adapterName) || a.AdapterName.Equals(adapterName, StringComparison.OrdinalIgnoreCase))
            .Where(a => a.IsUp && PrivateRanges.Any(range => range.Contains(a.Address)))
            .Select(a => (Adapter: a, Subnet: SubnetOf(a.Address, a.PrefixLength)))
            .Select(x => (x.Adapter, x.Subnet, Gateway: x.Adapter.Gateways.FirstOrDefault(x.Subnet.Contains)))
            .Where(x => x.Gateway is not null)
            .OrderByDescending(x => x.Adapter.InterfaceIndex == defaultRouteInterface)
            .FirstOrDefault();

        if (chosen.Gateway is null)
            throw new NoUsableNetworkException(string.IsNullOrWhiteSpace(adapterName)
                ? "No connected adapter has a private IPv4 address and a default gateway."
                : $"Adapter '{adapterName}' is not connected, or it has no private IPv4 address with a default gateway.");

        if (chosen.Subnet.PrefixLength is < 22 or > 30)
            throw new NoUsableNetworkException($"Subnet {chosen.Subnet} on adapter '{chosen.Adapter.AdapterName}' is refused. Only prefixes from /22 to /30 are scanned.");

        return new LocalNetwork(chosen.Adapter.AdapterName, chosen.Adapter.Address, chosen.Subnet, chosen.Gateway, GatewayMac: null);
    }

    public static IPNetwork SubnetOf(IPAddress address, int prefixLength)
    {
        var mask = prefixLength == 0 ? 0 : uint.MaxValue << (32 - prefixLength);
        return new IPNetwork(ToAddress(ToNumber(address) & mask), prefixLength);
    }

    /// <summary>Every address except the network and broadcast addresses.</summary>
    public static IPAddress[] Hosts(IPNetwork subnet)
    {
        var first = ToNumber(subnet.BaseAddress) + 1;
        var count = (1 << (32 - subnet.PrefixLength)) - 2;
        return [.. Enumerable.Range(0, count).Select(i => ToAddress(first + (uint)i))];
    }

    private static uint ToNumber(IPAddress address) => BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    private static IPAddress ToAddress(uint number)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, number);
        return new IPAddress(bytes);
    }
}
