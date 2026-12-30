using System.Net;
using System.Net.Sockets;

namespace Nethra.Domain;

public static class Subnet
{
    private static readonly IPNetwork[] PrivateRanges =
        [IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16")];

    /// <summary>Accepts only a canonical RFC 1918 network from /22 to /30.</summary>
    public static bool IsValid(string subnet) =>
        IPNetwork.TryParse(subnet, out var network)
        && network.ToString() == subnet
        && network.PrefixLength is >= 22 and <= 30
        && PrivateRanges.Any(range => range.Contains(network.BaseAddress));

    public static bool Contains(string subnet, string ipAddress) =>
        IPAddress.TryParse(ipAddress, out var ip)
        && ip.AddressFamily == AddressFamily.InterNetwork
        && ip.ToString() == ipAddress
        && IPNetwork.Parse(subnet).Contains(ip);
}
