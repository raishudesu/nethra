using System.Net;
using System.Text.RegularExpressions;

namespace Nethra.Domain;

/// <summary>What the ping, traceroute and DNS tools accept from a user. The agent has the same rules and applies them again after it resolved a name.</summary>
public static partial class ToolTarget
{
    // Everything that IANA does not list as globally reachable.
    private static readonly IPNetwork[] NotPublic =
    [
        .. new[]
        {
            "0.0.0.0/8", "10.0.0.0/8", "100.64.0.0/10", "127.0.0.0/8", "169.254.0.0/16", "172.16.0.0/12", "192.0.0.0/24", "192.0.2.0/24",
            "192.88.99.0/24", "192.168.0.0/16", "198.18.0.0/15", "198.51.100.0/24", "203.0.113.0/24", "224.0.0.0/4", "240.0.0.0/4",
        }.Select(range => IPNetwork.Parse(range)),
    ];

    // The last label starts with a letter, so short and hexadecimal forms of an address, such as 127.1 and 0x7f.1, are no names.
    public static bool IsName(string name) => name.Length <= 253 && NamePattern().IsMatch(name);

    /// <summary>The home subnet without its network and broadcast address, and public addresses, each written in the usual form.</summary>
    public static bool IsAllowedAddress(string subnet, string ipAddress)
    {
        if (Subnet.Contains(subnet, ipAddress))
        {
            var network = IPNetwork.Parse(subnet);
            var address = ToNumber(IPAddress.Parse(ipAddress));
            var first = ToNumber(network.BaseAddress);
            return address != first && address != (first | uint.MaxValue >> network.PrefixLength);
        }

        return Subnet.Contains("0.0.0.0/0", ipAddress) && !NotPublic.Any(range => range.Contains(IPAddress.Parse(ipAddress)));
    }

    private static uint ToNumber(IPAddress address) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(address.GetAddressBytes());

    [GeneratedRegex(@"\A([A-Za-z0-9_]([A-Za-z0-9_-]{0,62})\.)*[A-Za-z][A-Za-z0-9-]{0,62}\.?\z")]
    private static partial Regex NamePattern();
}
