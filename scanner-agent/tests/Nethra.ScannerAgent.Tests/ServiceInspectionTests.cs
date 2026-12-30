using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace Nethra.ScannerAgent.Tests;

public class ServiceInspectionTests
{
    private const string Mac = "AA:BB:CC:DD:EE:01";
    private static readonly LocalNetwork Home = new("Wi-Fi", IPAddress.Parse("192.168.1.5"), IPNetwork.Parse("192.168.1.0/24"), IPAddress.Parse("192.168.1.1"), null);

    private readonly ConcurrentQueue<IPEndPoint> _tried = new();

    [Fact]
    public async Task Tries_only_the_fixed_ports_of_the_target()
    {
        Assert.Equal([22, 80], await RunAsync("192.168.1.9", _ => Mac.ToLowerInvariant()));

        Assert.All(_tried, endpoint => Assert.Equal("192.168.1.9", endpoint.Address.ToString()));
        Assert.Equal(ServiceInspection.Ports, _tried.Select(endpoint => endpoint.Port).Order());
    }

    [Theory]
    [InlineData("192.168.2.9")]
    [InlineData("192.168.1.0")]
    [InlineData("192.168.1.255")]
    [InlineData("192.168.265")]
    [InlineData("::1")]
    [InlineData("tv.local")]
    [InlineData(null)]
    public async Task Refuses_an_address_that_is_not_a_host_of_the_subnet(string? address)
    {
        await AssertRefused("is not a device address", address!, _ => Mac);
        Assert.Empty(_tried);
    }

    [Theory]
    [InlineData(null, "did not answer ARP before")]
    [InlineData("AA:BB:CC:DD:EE:02", "instead of AA:BB:CC:DD:EE:01 before")]
    public async Task Refuses_another_device_before_any_connection(string? mac, string reason)
    {
        await AssertRefused(reason, "192.168.1.9", _ => mac);
        Assert.Empty(_tried);
    }

    [Theory]
    [InlineData(null, "did not answer ARP after")]
    [InlineData("AA:BB:CC:DD:EE:02", "instead of AA:BB:CC:DD:EE:01 after")]
    public async Task Fails_when_the_address_changes_hands_during_the_check(string? macAfter, string reason)
    {
        var calls = 0;
        await AssertRefused(reason, "192.168.1.9", _ => Interlocked.Increment(ref calls) == 1 ? Mac : macAfter);
        Assert.NotEmpty(_tried);
    }

    [Fact]
    public async Task Connects_without_sending_anything()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var endpoint = (IPEndPoint)listener.LocalEndpoint;

        Assert.True(await ServiceInspection.IsOpenAsync(IPAddress.Loopback, endpoint, CancellationToken.None));
        using var client = await listener.AcceptTcpClientAsync();
        Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1]));

        listener.Stop();
        Assert.False(await ServiceInspection.IsOpenAsync(IPAddress.Loopback, endpoint, CancellationToken.None));
    }

    private async Task AssertRefused(string reason, string address, Func<IPAddress, string?> resolveMac) =>
        Assert.Contains(reason, (await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(address, resolveMac))).Message);

    private Task<IReadOnlyList<int>> RunAsync(string address, Func<IPAddress, string?> resolveMac) =>
        ServiceInspection.RunAsync(Home, new ScanTarget(address, Mac), resolveMac, (endpoint, _) =>
        {
            _tried.Enqueue(endpoint);
            return Task.FromResult(endpoint.Port is 22 or 80);
        }, CancellationToken.None);
}
