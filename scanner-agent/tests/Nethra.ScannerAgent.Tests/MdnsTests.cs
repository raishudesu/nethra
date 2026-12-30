using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nethra.ScannerAgent.Tests;

public class MdnsTests
{
    private const string Cast = "_googlecast._tcp.local";
    private static readonly IPAddress Source = IPAddress.Parse("192.168.1.9");

    [Fact]
    public void Reads_all_record_types_and_compressed_names()
    {
        // The PTR target is "TV" followed by a pointer to the record name at offset 12.
        var records = DnsMessage.Parse(Response(
            Record(Cast, DnsMessage.Ptr, [2, (byte)'T', (byte)'V', 0xC0, 12]),
            Record("tv.local", DnsMessage.A, [192, 168, 1, 9]),
            Record("TV." + Cast, DnsMessage.Srv, [0, 0, 0, 0, 0x1F, 0x49, .. Name("tv.local")]),
            Record("TV." + Cast, DnsMessage.Txt, Text("fn=Living Room", "flag", "md=Chromecast", "fn=second"))));

        Assert.Equal(["TV." + Cast, null, "tv.local", null], records.Select(r => r.Target));
        Assert.Equal(Source, records[1].Address);
        Assert.Equal(new Dictionary<string, string> { ["fn"] = "Living Room", ["md"] = "Chromecast" }, records[3].Text);
    }

    [Fact]
    public void Pointers_that_do_not_lead_back_are_refused()
    {
        byte[] toItself = [0xC0, 12], forward = [0xC0, 40], intoOwnPart = [1, (byte)'a', 0xC0, 12], cut = [0xC0];
        foreach (var name in new[] { toItself, forward, intoOwnPart, cut })
            Assert.Empty(DnsMessage.Parse(Response([.. name, 0, 1, 0, 1, 0, 0, 0, 9, 0, 4, 1, 2, 3, 4, .. new byte[40]])));
    }

    [Fact]
    public void Too_long_names_and_reserved_labels_are_refused()
    {
        var longName = Enumerable.Repeat(new byte[] { 63 }.Concat(new byte[63]), 5).SelectMany(l => l);
        Assert.Empty(DnsMessage.Parse(Response([.. longName, 0, .. RecordEnd(DnsMessage.A, [1, 2, 3, 4])])));
        Assert.Empty(DnsMessage.Parse(Response([0x41, (byte)'a', 0, .. RecordEnd(DnsMessage.A, [1, 2, 3, 4])])));
    }

    [Fact]
    public void Queries_expired_records_and_empty_packets_give_nothing()
    {
        var response = Response(Record("tv.local", DnsMessage.A, [1, 2, 3, 4]));
        Assert.Single(DnsMessage.Parse(response));
        Assert.Empty(DnsMessage.Parse([.. response.Take(2), 0, .. response.Skip(3)]));
        Assert.Empty(DnsMessage.Parse(Response(Record("tv.local", DnsMessage.A, [1, 2, 3, 4], lifetime: 0))));
        Assert.Empty(DnsMessage.Parse([]));
    }

    [Fact]
    public void Record_count_is_capped() =>
        Assert.Equal(200, DnsMessage.Parse(Response([.. Enumerable.Repeat(Record("a.local", DnsMessage.A, [1, 2, 3, 4]), 300)])).Count);

    [Fact]
    public void Truncated_and_random_packets_never_throw()
    {
        var valid = Response(
            Record(Cast, DnsMessage.Ptr, [2, (byte)'T', (byte)'V', 0xC0, 12]),
            Record("TV." + Cast, DnsMessage.Srv, [0, 0, 0, 0, 0, 1, .. Name("tv.local")]),
            Record("TV." + Cast, DnsMessage.Txt, Text("fn=Living Room")));
        for (var length = 0; length < valid.Length; length++)
            Assert.True(DnsMessage.Parse(valid.AsSpan(0, length)).Count < 3);

        var random = new Random(1);
        for (var i = 0; i < 50_000; i++)
        {
            var packet = (byte[])valid.Clone();
            for (var changes = random.Next(1, 8); changes > 0; changes--)
                packet[random.Next(packet.Length)] = (byte)random.Next(256);
            var answers = new MdnsAnswers(Source);
            answers.Add(DnsMessage.Parse(packet));
            _ = answers.OpenQuestions().Select(q => DnsMessage.Query(q.Type, q.Labels, true)).ToArray();
            answers.ToDevice();
        }
    }

    [Fact]
    public void Query_refuses_labels_that_do_not_fit()
    {
        Assert.Equal([0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, (byte)'a', 0, 0, 12, 0, 1], DnsMessage.Query(DnsMessage.Ptr, ["a"], unicastAnswer: false));
        Assert.Equal([0x80, 1], DnsMessage.Query(DnsMessage.Ptr, ["a"], unicastAnswer: true)![^2..]);
        Assert.Null(DnsMessage.Query(DnsMessage.Ptr, ["a", ""], true));
        Assert.Null(DnsMessage.Query(DnsMessage.Ptr, [new string('a', 64)], true));
        Assert.Null(DnsMessage.Query(DnsMessage.Ptr, Enumerable.Repeat(new string('a', 63), 5), true));
    }

    [Fact]
    public void Cast_device_gets_its_name_model_and_hostname()
    {
        var device = Device(
            Ptr(Cast, "Chromecast-0123abc"),
            Srv("Chromecast-0123abc." + Cast, "cast-tv.local"),
            new DnsRecord("cast-tv.local", DnsMessage.A, Address: Source),
            Txt("Chromecast-0123abc." + Cast, ("fn", "Living\u0000 \u202ERoom"), ("md", "Chromecast")));

        Assert.Equal("cast-tv", device.Hostname);
        Assert.Equal(("Living Room", "Chromecast"), (device.Advertised!.Name, device.Advertised.Model));
        Assert.Equal(["_googlecast._tcp"], device.Advertised.Services);
    }

    [Fact]
    public void Names_come_from_readable_instances_only()
    {
        Assert.Equal("Dr. No's Mac", Device(Ptr("_raop._tcp.local", "AABBCCDDEEFF@Dr. No's Mac")).Advertised!.Name);
        Assert.Null(Device(Ptr("_spotify-connect._tcp.local", "3f9a77")).Advertised!.Name);
        Assert.Equal("MacBookPro18,1", Device(Txt("Mac._device-info._tcp.local", ("model", "MacBookPro18,1"))).Advertised!.Model);
    }

    [Fact]
    public void Records_kept_for_another_device_are_not_used()
    {
        var device = Device(
            Ptr("_airplay._tcp.local", "Apple TV"),
            Ptr("_smb._tcp.local", "Sleeping Mac"),
            Srv("Sleeping Mac._smb._tcp.local", "mac.local"),
            new DnsRecord("mac.local", DnsMessage.A, Address: IPAddress.Parse("192.168.1.77")),
            Txt("Sleeping Mac._device-info._tcp.local", ("model", "MacBookPro18,1")));

        Assert.Null(device.Hostname);
        Assert.Equal("Apple TV", device.Advertised!.Name);
        Assert.Null(device.Advertised.Model);
        Assert.Equal(["_airplay._tcp"], device.Advertised.Services);
    }

    [Fact]
    public void Advertised_text_stays_within_the_contract()
    {
        var advertised = Advertised.Create(["\r\n", new string('n', 300)], [new string('m', 199) + "\U0001F600"], [null],
            Enumerable.Range(0, 80).Select(i => $"_s{i}._tcp").Append(new string('s', 201)))!;

        Assert.Equal(200, advertised.Name!.Length);
        Assert.Equal(new string('m', 199), advertised.Model);
        Assert.Equal(50, advertised.Services.Count);
        Assert.Null(Advertised.Create([" "], [], [], []));
    }

    [Fact]
    public async Task Asks_for_the_details_of_what_it_finds()
    {
        // A responder on the loopback adapter that answers only the exact question, as some small devices do.
        using var responder = new FakeResponder();
        var asked = responder.AnswerAsync(query =>
        {
            var question = Encoding.UTF8.GetString(query);
            return question.Contains("Kitchen") && query[^3] == DnsMessage.Txt && question.Contains("_hap")
                ? Response(Record("Kitchen._hap._tcp.local", DnsMessage.Txt, Text("md=Bridge")))
                : question.Contains("_hap") && query[^3] == DnsMessage.Ptr ? Response(Record("_hap._tcp.local", DnsMessage.Ptr, Name("Kitchen._hap._tcp.local"))) : null;
        });

        var devices = await MdnsDiscovery.RunAsync(FakeResponder.Network, responder.Group, CancellationToken.None);

        var device = Assert.Single(devices);
        Assert.Equal(IPAddress.Loopback, device.Key);
        Assert.Equal(("Kitchen", "Bridge"), (device.Value.Advertised!.Name, device.Value.Advertised.Model));
        responder.Dispose();
        Assert.InRange(await asked, 1, 80);
    }

    private static MdnsDevice Device(params DnsRecord[] records)
    {
        var answers = new MdnsAnswers(Source);
        answers.Add(records);
        return answers.ToDevice();
    }

    private static DnsRecord Ptr(string service, string instance) => new(service, DnsMessage.Ptr, $"{instance}.{service}");

    private static DnsRecord Srv(string name, string host) => new(name, DnsMessage.Srv, host);

    private static DnsRecord Txt(string name, params (string Key, string Value)[] text) => new(name, DnsMessage.Txt, Text: text.ToDictionary(t => t.Key, t => t.Value));

    private static byte[] Response(params byte[][] records) =>
        [0, 0, 0x84, 0, 0, 0, (byte)(records.Length >> 8), (byte)records.Length, 0, 0, 0, 0, .. records.SelectMany(r => r)];

    private static byte[] Record(string name, int type, byte[] data, byte lifetime = 120) => [.. Name(name), .. RecordEnd(type, data, lifetime)];

    private static byte[] RecordEnd(int type, byte[] data, byte lifetime = 120) => [0, (byte)type, 0x80, 1, 0, 0, 0, lifetime, 0, (byte)data.Length, .. data];

    private static byte[] Name(string name) => [.. name.Split('.').SelectMany(Prefixed), 0];

    private static byte[] Text(params string[] entries) => [.. entries.SelectMany(Prefixed)];

    private static byte[] Prefixed(string text) => [(byte)text.Length, .. Encoding.UTF8.GetBytes(text)];
}

/// <summary>Answers multicast questions on the loopback adapter, so no packet reaches the real network.</summary>
internal sealed class FakeResponder : IDisposable
{
    public static readonly LocalNetwork Network = new("Loopback", IPAddress.Loopback, IPNetwork.Parse("127.0.0.0/24"), IPAddress.Parse("127.0.0.2"), null);

    private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);

    public FakeResponder()
    {
        var group = IPAddress.Parse("239.77.77.77");
        _socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        _socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(group, IPAddress.Loopback));
        Group = new IPEndPoint(group, ((IPEndPoint)_socket.LocalEndPoint!).Port);
    }

    public IPEndPoint Group { get; }

    /// <summary>Runs until this object is disposed, then returns the number of questions.</summary>
    public async Task<int> AnswerAsync(Func<byte[], byte[]?> answer)
    {
        var buffer = new byte[9000];
        for (var questions = 0; ; questions++)
        {
            try
            {
                var received = await _socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0));
                if (answer(buffer[..received.ReceivedBytes]) is { } response)
                    await _socket.SendToAsync(response, SocketFlags.None, received.RemoteEndPoint);
            }
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
            {
                return questions;
            }
        }
    }

    public void Dispose() => _socket.Dispose();
}
