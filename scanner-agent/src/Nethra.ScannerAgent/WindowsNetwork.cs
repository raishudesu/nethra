using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Nethra.ScannerAgent;

/// <summary>The Windows calls that .NET does not wrap, and the adapter list.</summary>
internal static class WindowsNetwork
{
    public static IEnumerable<AdapterAddress> GetAdapterAddresses() =>
        from adapter in NetworkInterface.GetAllNetworkInterfaces()
        where adapter.Supports(NetworkInterfaceComponent.IPv4)
        let properties = adapter.GetIPProperties()
        let gateways = properties.GatewayAddresses.Select(g => g.Address).Where(IsIPv4).ToArray()
        from unicast in properties.UnicastAddresses
        where IsIPv4(unicast.Address)
        select new AdapterAddress(adapter.Name, properties.GetIPv4Properties().Index,
            adapter.OperationalStatus == OperationalStatus.Up, unicast.Address, unicast.PrefixLength, gateways);

    /// <summary>Asks the routing table which interface leads to the internet. No packet is sent. Returns -1 when there is no route.</summary>
    public static int GetDefaultRouteInterface() =>
        GetBestInterface(ToNative(IPAddress.Parse("1.1.1.1")), out var index) == 0 ? (int)index : -1;

    /// <summary>
    /// Returns the MAC address, or null when nobody answers. Blocks for about 3 seconds in that case and cannot be cancelled.
    /// </summary>
    // SendARP asks on the wire even when the ARP cache has an entry (measured on Windows 11), so a device that left is not reported.
    public static string? ResolveMac(IPAddress target, IPAddress source)
    {
        var mac = new byte[8];
        var length = (uint)mac.Length;
        if (SendARP(ToNative(target), ToNative(source), mac, ref length) != 0 || length != 6)
            return null;

        var isMulticast = (mac[0] & 1) == 1;
        return isMulticast || mac.All(b => b == 0) ? null : BitConverter.ToString(mac, 0, 6).Replace('-', ':');
    }

    private static bool IsIPv4(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork;

    private static uint ToNative(IPAddress address) => BitConverter.ToUInt32(address.GetAddressBytes());

    [DllImport("iphlpapi.dll")]
    private static extern int SendARP(uint destination, uint source, byte[] mac, ref uint macLength);

    [DllImport("iphlpapi.dll")]
    private static extern int GetBestInterface(uint destination, out uint interfaceIndex);
}
