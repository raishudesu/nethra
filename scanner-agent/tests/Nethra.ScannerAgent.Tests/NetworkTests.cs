using System.Net;

namespace Nethra.ScannerAgent.Tests;

public class NetworkTests
{
    private static readonly AdapterAddress Wifi = Adapter("Wi-Fi", 15, "192.168.1.5", 24, "192.168.1.1");
    private static readonly AdapterAddress Wsl = Adapter("vEthernet (WSL)", 44, "172.17.80.1", 20);

    [Theory]
    [InlineData("192.168.1.5", 24, "192.168.1.0/24", 254, "192.168.1.1", "192.168.1.254")]
    [InlineData("10.0.7.200", 22, "10.0.4.0/22", 1022, "10.0.4.1", "10.0.7.254")]
    [InlineData("192.168.1.130", 30, "192.168.1.128/30", 2, "192.168.1.129", "192.168.1.130")]
    public void Subnet_is_canonical_and_lists_its_hosts(string address, int prefix, string subnet, int count, string first, string last)
    {
        var actual = NetworkSelection.SubnetOf(IPAddress.Parse(address), prefix);
        var hosts = NetworkSelection.Hosts(actual);

        Assert.Equal(subnet, actual.ToString());
        Assert.Equal(count, hosts.Distinct().Count());
        Assert.Equal(first, hosts[0].ToString());
        Assert.Equal(last, hosts[^1].ToString());
    }

    [Fact]
    public void Picks_the_adapter_with_a_gateway_and_not_the_virtual_one()
    {
        var network = NetworkSelection.Select([Wsl, Wifi], -1, null);

        Assert.Equal("Wi-Fi", network.Name);
        Assert.Equal("192.168.1.0/24", network.Subnet.ToString());
        Assert.Equal("192.168.1.1", network.Gateway.ToString());
    }

    [Fact]
    public void Prefers_the_default_route_and_obeys_the_configured_name()
    {
        var ethernet = Adapter("Ethernet", 12, "10.0.0.9", 24, "10.0.0.1");

        Assert.Equal("Wi-Fi", NetworkSelection.Select([ethernet, Wifi], 15, null).Name);
        Assert.Equal("Ethernet", NetworkSelection.Select([ethernet, Wifi], 15, "ethernet").Name);
        Assert.Equal("Ethernet", NetworkSelection.Select([ethernet, Wifi], -1, null).Name);
    }

    [Fact]
    public void Refuses_unusable_adapters()
    {
        AssertRefused("No connected adapter", Wsl, Wifi with { IsUp = false },
            Adapter("Public", 1, "8.8.8.8", 24, "8.8.8.1"),
            Adapter("Gateway elsewhere", 2, "192.168.7.2", 24, "192.168.8.1"));
        AssertRefused("10.1.0.0/16", Adapter("Office", 3, "10.1.2.3", 16, "10.1.0.1"));
        AssertRefused("192.168.1.4/31", Adapter("Tiny", 4, "192.168.1.5", 31, "192.168.1.4"));
        Assert.Contains("'Nope'", Assert.Throws<NoUsableNetworkException>(() => NetworkSelection.Select([Wifi], 15, "Nope")).Message);
    }

    [Fact]
    public void Merge_needs_a_mac_and_combines_sources_in_address_order()
    {
        IPAddress near = IPAddress.Parse("192.168.1.9"), far = IPAddress.Parse("192.168.1.10"), pingOnly = IPAddress.Parse("192.168.1.2");

        var devices = NetworkScanner.Merge(
            new Dictionary<IPAddress, string> { [far] = "AA:BB:CC:DD:EE:02", [near] = "AA:BB:CC:DD:EE:01" },
            [near, pingOnly],
            new Dictionary<IPAddress, string> { [near] = "tv" },
            new Dictionary<IPAddress, MdnsDevice>
            {
                [near] = new("other", null),
                [far] = new("printer", new Advertised("Office", null, null, ["_ipp._tcp"])),
                [pingOnly] = new("no-mac", null),
            },
            new Dictionary<IPAddress, Advertised?> { [far] = new("Ignored", "LaserJet", "HP", ["urn:schemas-upnp-org:device:Printer:1"]) });

        Assert.Equal(["192.168.1.9", "192.168.1.10"], devices.Select(d => d.IpAddress));
        Assert.Equal([DiscoverySource.Arp, DiscoverySource.Icmp, DiscoverySource.Mdns], devices[0].DiscoverySources);
        Assert.Equal("tv", devices[0].Hostname);
        Assert.Null(devices[0].Advertised);
        Assert.Equal([DiscoverySource.Arp, DiscoverySource.Mdns, DiscoverySource.Ssdp], devices[1].DiscoverySources);
        Assert.Equal("printer", devices[1].Hostname);
        Assert.Equal(("Office", "LaserJet", "HP"), (devices[1].Advertised!.Name, devices[1].Advertised!.Model, devices[1].Advertised!.Manufacturer));
        Assert.Equal(["_ipp._tcp", "urn:schemas-upnp-org:device:Printer:1"], devices[1].Advertised!.Services);
    }

    [Theory]
    [InlineData(" tv.lan. ", "tv.lan")]
    [InlineData("192.168.1.9", null)]
    [InlineData(" ", null)]
    [InlineData(null, null)]
    public void Hostname_is_cleaned(string? raw, string? expected) =>
        Assert.Equal(expected, NetworkScanner.CleanHostname(raw, IPAddress.Parse("192.168.1.9")));

    [Fact]
    public void Hostname_is_capped() =>
        Assert.Equal(253, NetworkScanner.CleanHostname(new string('a', 300), IPAddress.Loopback)!.Length);

    [Theory]
    [InlineData("http://localhost:5080", true)]
    [InlineData("https://nethra.example", true)]
    [InlineData("http://192.168.1.10:5080", false)]
    [InlineData("nonsense", false)]
    public void Plain_http_is_only_for_this_pc(string url, bool valid) =>
        Assert.Equal(valid, new AgentOptions { ApiUrl = url, AgentApiKey = new string('k', 32) }.Validate() is null);

    [Fact]
    public void Short_key_is_refused_without_repeating_it() =>
        Assert.DoesNotContain("secret-value", new AgentOptions { AgentApiKey = "secret-value" }.Validate()!);

    private static void AssertRefused(string message, params AdapterAddress[] adapters) =>
        Assert.Contains(message, Assert.Throws<NoUsableNetworkException>(() => NetworkSelection.Select(adapters, -1, null)).Message);

    private static AdapterAddress Adapter(string name, int index, string address, int prefix, params string[] gateways) =>
        new(name, index, true, IPAddress.Parse(address), prefix, [.. gateways.Select(IPAddress.Parse)]);
}
