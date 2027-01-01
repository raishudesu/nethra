using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Identification;

namespace Nethra.Tests;

public class DomainTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("B8:27:EB:00:00:01", false)]
    [InlineData("DA:A1:19:00:00:01", true)]
    [InlineData("02:00:00:00:00:01", true)]
    public void Randomized_mac_is_recognised(string mac, bool expected) => Assert.Equal(expected, MacAddress.IsRandomized(mac));

    [Theory]
    [InlineData("192.168.1.0/24", true)]
    [InlineData("10.0.4.0/22", true)]
    [InlineData("172.31.255.252/30", true)]
    [InlineData("192.168.1.5/24", false)] // host bits set
    [InlineData("192.168.0.0/21", false)] // too large
    [InlineData("192.168.1.0/31", false)] // too small
    [InlineData("8.8.8.0/24", false)]
    [InlineData("172.32.0.0/24", false)]
    [InlineData("fd00::/24", false)]
    [InlineData("192.168.1.0", false)]
    [InlineData("nonsense", false)]
    public void Subnet_is_validated(string subnet, bool expected) => Assert.Equal(expected, Subnet.IsValid(subnet));

    [Theory]
    [InlineData("192.168.1.7", true)]
    [InlineData("192.168.2.7", false)]
    [InlineData("192.168.263", false)] // legacy short form of 192.168.1.7
    [InlineData("::ffff:192.168.1.7", false)]
    [InlineData("", false)]
    public void Address_must_be_inside_the_subnet(string ip, bool expected) =>
        Assert.Equal(expected, Subnet.Contains("192.168.1.0/24", ip));

    [Theory]
    [InlineData("B8:27:EB:12:34:56", "Raspberry Pi Foundation")]
    [InlineData("00:55:DA:1A:BC:DE", "KoolPOS Inc.")] // 28 bit block
    [InlineData("00:1B:C5:00:1A:BC", "OpenRB.com, Direct SIA")] // 36 bit block
    [InlineData("3A:35:41:00:00:01", null)] // registered, but locally administered
    public void Manufacturer_comes_from_the_longest_prefix(string mac, string? expected) =>
        Assert.Equal(expected, OuiLookup.Find(mac));

    [Fact]
    public void Device_goes_offline_after_three_missed_cycles_in_a_row()
    {
        var device = NewDevice("192.168.1.4");
        device.MissCycle(Start, 3);
        device.MissCycle(Start, 3);
        See(device, 1, "192.168.1.4");
        device.MissCycle(Start, 3);
        device.MissCycle(Start, 3);
        Assert.Equal(DeviceStatus.Online, device.Status);

        device.MissCycle(Start, 3);
        device.MissCycle(Start, 3);
        Assert.Equal(DeviceStatus.Offline, device.Status);
        Assert.Single(device.Events, e => e.Type == DeviceEventType.Offline);
    }

    [Fact]
    public void Device_with_two_addresses_does_not_report_changes_when_a_scan_misses_one()
    {
        var device = NewDevice("192.168.1.4");
        See(device, 1, "192.168.1.4", "192.168.1.5");
        See(device, 2, "192.168.1.5");
        See(device, 3, "192.168.1.5", "192.168.1.4");
        See(device, 4, "192.168.1.5");
        See(device, 5, "192.168.1.4");

        Assert.Equal("192.168.1.4", device.IpAddress);
        Assert.Equal(2, device.Addresses.Count);
        Assert.DoesNotContain(device.Events, e => e.Type == DeviceEventType.IpChanged);

        // The first address is really gone.
        See(device, 6, "192.168.1.5");
        See(device, 7, "192.168.1.5");
        See(device, 8, "192.168.1.5");
        See(device, 9, "192.168.1.5");
        Assert.Equal("192.168.1.5", device.IpAddress);
        Assert.Single(device.Events, e => e.Type == DeviceEventType.IpChanged);
    }

    [Fact]
    public void Returning_to_an_old_address_is_a_change_with_its_own_row()
    {
        var device = NewDevice("192.168.1.4");
        See(device, 1, "192.168.1.9");
        See(device, 2, "192.168.1.4");

        Assert.Equal(
            ["192.168.1.4 -> 192.168.1.9", "192.168.1.9 -> 192.168.1.4"],
            device.Events.Where(e => e.Type == DeviceEventType.IpChanged).Select(e => e.Detail));
        Assert.Equal(3, device.Addresses.Count);
    }

    private static Device NewDevice(string ip) => Device.Discover(Guid.NewGuid(), "B8:27:EB:00:00:01", ip, Start);

    private static void See(Device device, int minute, params string[] ips) =>
        device.Observe(Guid.NewGuid(), ips, null, [DiscoverySource.Arp], Start.AddMinutes(minute));
}
