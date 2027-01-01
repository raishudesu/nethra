using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Nethra.ScannerAgent.Tests;

public sealed class NetworkToolsTests
{
    private static readonly IPNetwork Subnet = IPNetwork.Parse("192.168.1.0/24");
    private static readonly LocalNetwork Home = new("No such adapter", IPAddress.Parse("192.168.1.5"), Subnet, IPAddress.Parse("192.168.1.1"), null);

    [Theory]
    [InlineData("192.168.1.20", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.0", false)]
    [InlineData("192.168.1.255", false)]
    [InlineData("192.168.2.1", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.1.1", false)]
    [InlineData("224.0.0.251", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:1.1.1.1", false)]
    public async Task The_address_is_checked_after_the_name_is_resolved(string address, bool allowed)
    {
        var lookUps = 0;
        var resolve = NetworkTools.ResolveAsync(Subnet, "rebind.example", (_, _) =>
        {
            lookUps++;
            return Task.FromResult<IPAddress[]>([IPAddress.Parse(address)]);
        }, CancellationToken.None);

        if (allowed)
            Assert.Equal(address, (await resolve).ToString());
        else
            Assert.Contains("is refused", (await Assert.ThrowsAsync<InvalidOperationException>(() => resolve)).Message);
        Assert.Equal(1, lookUps);
    }

    [Theory]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    [InlineData("0x7f.0.0.1")]
    [InlineData("010.8.8.8")]
    [InlineData("1.1.1.1 -t")]
    [InlineData("a b")]
    [InlineData("")]
    public async Task Odd_targets_are_refused_without_a_lookup(string target) =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NetworkTools.ResolveAsync(Subnet, target, (_, _) => throw new NotSupportedException(), CancellationToken.None));

    [Theory]
    [InlineData("Ping", "192.168.1.0/24", "127.0.0.1", null)]
    [InlineData("Traceroute", "192.168.1.0/24", "10.0.0.1", null)]
    [InlineData("Ping", "192.168.2.0/24", "1.1.1.1", null)]
    [InlineData("DnsLookup", "192.168.1.0/24", "example.com", "ANY")]
    [InlineData("DnsLookup", "192.168.1.0/24", "a b", "A")]
    [InlineData("WakeOnLan", "192.168.1.0/24", "192.168.1.20", null)]
    [InlineData("Shell", "192.168.1.0/24", "example.com", null)]
    public async Task Requests_outside_the_rules_are_refused(string type, string subnet, string target, string? recordType) =>
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NetworkTools.RunAsync(Home, new ToolRequest(Guid.NewGuid(), type, subnet, target, recordType), CancellationToken.None));

    [Fact]
    public void The_magic_packet_is_six_ff_and_sixteen_times_the_address()
    {
        var packet = NetworkTools.MagicPacket("01:23:45:67:89:AB");
        Assert.Equal("FFFFFFFFFFFF" + string.Concat(Enumerable.Repeat("0123456789AB", 16)), Convert.ToHexString(packet));
        Assert.Equal(102, packet.Length);
    }

    [Fact]
    public async Task A_trace_asks_silent_hops_again_and_ends_at_the_target()
    {
        var probes = new int[NetworkTools.MaxHops + 1];
        var (hops, reached) = await NetworkTools.TraceAsync(ttl => Task.FromResult(++probes[ttl] switch
        {
            _ when ttl == 2 => null,
            1 when ttl == 3 => null,
            _ when ttl < 5 => Reply(IPStatus.TtlExpired, ttl),
            _ => Reply(IPStatus.Success, 5),
        }));

        Assert.True(reached);
        Assert.Equal(["10.0.0.1", null, "10.0.0.3", "10.0.0.4", "10.0.0.5"], hops.Select(h => h.Address));
        Assert.Equal([1, 2, 2, 1, 1, 1], probes[1..7]);
    }

    [Fact]
    public async Task A_trace_without_the_target_ends_at_the_last_answer()
    {
        var (hops, reached) = await NetworkTools.TraceAsync(ttl => Task.FromResult(ttl <= 2 ? Reply(IPStatus.TtlExpired, ttl) : null));
        Assert.False(reached);
        Assert.Equal(2, hops.Count);

        (hops, reached) = await NetworkTools.TraceAsync(ttl => Task.FromResult(Reply(ttl < 3 ? IPStatus.TtlExpired : IPStatus.DestinationHostUnreachable, ttl)));
        Assert.False(reached);
        Assert.Equal(3, hops.Count);

        (hops, reached) = await NetworkTools.TraceAsync(_ => Task.FromResult<NetworkTools.HopReply?>(null));
        Assert.False(reached);
        Assert.Empty(hops);
    }

    [Theory]
    [InlineData(DnsMessage.A, "01020304", "1.2.3.4")]
    [InlineData(DnsMessage.A, "0102", null)]
    [InlineData(DnsMessage.Aaaa, "20010DB8000000000000000000000001", "2001:db8::1")]
    [InlineData(DnsMessage.Cname, "0161C00C", "a.ab.example")]
    [InlineData(DnsMessage.Ns, "C0FF", null)]
    [InlineData(DnsMessage.Mx, "000A0161C00C", "10 a.ab.example")]
    [InlineData(DnsMessage.Txt, "036162630264 65", "abcde")]
    [InlineData(DnsMessage.Txt, "096162", "")]
    public async Task A_dns_answer_becomes_text(int type, string data, string? expected)
    {
        var bytes = Convert.FromHexString(data.Replace(" ", ""));
        var answer = await AskAsync(type, query => Answer(query, 0, type, bytes));
        Assert.Equal("Answered", answer.Outcome);
        Assert.Equal("127.0.0.1", answer.Server);
        Assert.Equal(expected is null ? [] : [expected], answer.Records);
        // A record of another type, such as the CNAME before an address, is left out.
        Assert.Empty((await AskAsync(type, query => Answer(query, 0, 99, bytes))).Records);
    }

    [Theory]
    [InlineData(3, "NotFound")]
    [InlineData(5, "Failed")]
    public async Task A_dns_error_has_an_outcome(byte code, string outcome) =>
        Assert.Equal(outcome, (await AskAsync(DnsMessage.A, query => Answer(query, code, 99, []))).Outcome);

    [Fact]
    public async Task Without_a_dns_server_there_is_no_answer() =>
        Assert.Equal("NoAnswer", (await NetworkTools.AskAsync([], ["example"], DnsMessage.A, CancellationToken.None)).Outcome);

    [Fact]
    public async Task A_truncated_answer_is_asked_again_over_tcp()
    {
        using var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
        var asking = NetworkTools.AskAsync([new IPEndPoint(IPAddress.Loopback, port)], ["ab", "example"], DnsMessage.Txt, CancellationToken.None);

        var question = await udp.ReceiveAsync();
        var truncated = Answer(question.Buffer, 0, 99, []);
        truncated[2] |= 2;
        await udp.SendAsync(truncated, question.RemoteEndPoint);

        using var client = await tcp.AcceptTcpClientAsync();
        var stream = client.GetStream();
        var header = new byte[2];
        await stream.ReadExactlyAsync(header);
        var query = new byte[header[0] << 8 | header[1]];
        await stream.ReadExactlyAsync(query);
        var full = Answer(query, 0, DnsMessage.Txt, [.. "\u0004"u8, .. "long"u8]);
        await stream.WriteAsync((byte[])[(byte)(full.Length >> 8), (byte)full.Length, .. full]);

        var answer = await asking;
        Assert.Equal("Answered", answer.Outcome);
        Assert.Equal(["long"], answer.Records);
    }

    private static NetworkTools.HopReply? Reply(IPStatus status, int ttl) => new(status, IPAddress.Parse($"10.0.0.{ttl}"), 1);

    private static async Task<DnsAnswer> AskAsync(int type, Func<byte[], byte[]> reply)
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var asking = NetworkTools.AskAsync([(IPEndPoint)server.Client.LocalEndPoint!], ["ab", "example"], type, CancellationToken.None);
        var question = await server.ReceiveAsync();
        await server.SendAsync(reply(question.Buffer), question.RemoteEndPoint);
        return await asking;
    }

    /// <summary>One record whose name points to the question, which starts at byte 12 (C00C).</summary>
    private static byte[] Answer(byte[] query, byte code, int type, byte[] data)
    {
        byte[] answer = [.. query, 0xC0, 0x0C, 0, (byte)type, 0, 1, 0, 0, 0, 0, 0, (byte)data.Length, .. data];
        answer[2] |= 0x80;
        answer[3] = code;
        answer[7] = 1;
        return answer;
    }
}
