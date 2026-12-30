using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Nethra.ScannerAgent.Tests;

public class SsdpTests
{
    private const string Renderer = "urn:schemas-upnp-org:device:MediaRenderer:1";
    private static readonly LocalNetwork Home = new("Wi-Fi", IPAddress.Parse("192.168.1.5"), IPNetwork.Parse("192.168.1.0/24"), IPAddress.Parse("192.168.1.1"), null);

    [Fact]
    public void Reads_the_device_types_and_the_location()
    {
        var answer = Parse($"HTTP/1.1 200 OK\r\nst: {Renderer}\r\nUSN: uuid:1::{Renderer}\r\nLocation: http://192.168.1.9:80/d.xml\r\n\r\n")!;
        Assert.Equal([Renderer], answer.DeviceTypes);
        Assert.Equal("http://192.168.1.9:80/d.xml", answer.Location);

        Assert.Empty(Parse("HTTP/1.1 200 OK\r\nST: upnp:rootdevice\r\nUSN: uuid:1::urn:schemas-upnp-org:service:AVTransport:1\r\nbroken")!.DeviceTypes);
        Assert.Null(Parse("NOTIFY * HTTP/1.1\r\nNT: upnp:rootdevice\r\n\r\n"));
        Assert.Null(Parse("HTTP/1.1 404 Not Found\r\n\r\n"));
        Assert.Null(Parse(""));
    }

    [Theory]
    [InlineData("http://192.168.1.9/d.xml", true)]
    [InlineData("http://192.168.1.9:49152/d.xml", true)]
    [InlineData("https://192.168.1.9/d.xml", false)]
    [InlineData("file://192.168.1.9/d.xml", false)]
    [InlineData("http://192.168.1.10/d.xml", false)]
    [InlineData("http://192.168.1.9.example.com/", false)]
    [InlineData("http://192.168.1.9@192.168.1.1/", false)]
    [InlineData("http://user:pw@192.168.1.9/", false)]
    [InlineData("http://localhost/", false)]
    [InlineData("http://tv.local/", false)]
    [InlineData("http://[::ffff:192.168.1.9]/", false)]
    [InlineData("/d.xml", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Location_must_be_the_responder_itself(string? location, bool allowed) =>
        Assert.Equal(allowed, SsdpDiscovery.AllowedLocation(location, IPAddress.Parse("192.168.1.9"), Home) is not null);

    [Fact]
    public void Location_is_refused_outside_the_subnet_and_on_this_pc()
    {
        Assert.Null(SsdpDiscovery.AllowedLocation("http://10.0.0.9/", IPAddress.Parse("10.0.0.9"), Home));
        Assert.Null(SsdpDiscovery.AllowedLocation("http://192.168.1.5/", Home.Address, Home));
    }

    [Fact]
    public void Description_of_the_root_device_wins()
    {
        var description = Describe($"""
            <root xmlns="urn:schemas-upnp-org:device-1-0"><device><deviceType>{Renderer}</deviceType><friendlyName>TV &amp; more</friendlyName>
            <manufacturer>Example</manufacturer><modelName></modelName><deviceList><device><friendlyName>Inner</friendlyName></device></deviceList></device></root>
            """);
        Assert.Equal(new UpnpDescription("TV & more", null, "Example", Renderer), description);
    }

    [Theory]
    [InlineData("<!DOCTYPE r [<!ENTITY a \"aaaa\">]><r><friendlyName>&a;</friendlyName></r>")]
    [InlineData("<!DOCTYPE r SYSTEM \"http://192.168.1.1/x.dtd\"><r><friendlyName>a</friendlyName></r>")]
    [InlineData("<r><friendlyName>a</friendlyName>")]
    [InlineData("not xml")]
    [InlineData("")]
    public void Dtd_and_malformed_xml_are_refused(string xml) => Assert.Null(Describe(xml));

    [Fact]
    public void Deep_xml_does_not_overflow() => Assert.Null(Describe(string.Concat(Enumerable.Repeat("<a>", 80_000))));

    [Fact]
    public async Task Downloads_a_description() =>
        Assert.Equal("TV", (await DownloadAsync("200 OK", "", "<r><friendlyName>TV</friendlyName></r>")).Description?.FriendlyName);

    [Fact]
    public async Task Too_large_descriptions_and_redirects_are_refused()
    {
        var padding = new string(' ', SsdpDiscovery.MaxDescriptionLength);
        Assert.Null((await DownloadAsync("200 OK", "", "<r><friendlyName>TV</friendlyName></r>" + padding)).Description);

        var redirected = await DownloadAsync("302 Found", "Location: /other.xml\r\n", "<r><friendlyName>TV</friendlyName></r>");
        Assert.Null(redirected.Description);
        Assert.Equal(1, redirected.Requests);
    }

    [Fact]
    public async Task Collects_types_from_all_answers_of_a_device()
    {
        using var responder = new FakeResponder();
        _ = responder.AnswerAsync(question => Encoding.ASCII.GetString(question).StartsWith("M-SEARCH * HTTP/1.1\r\n", StringComparison.Ordinal)
            ? Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nST: {Renderer}\r\nLOCATION: http://127.0.0.1:9/\r\n\r\n") : null);

        var devices = await SsdpDiscovery.RunAsync(FakeResponder.Network, responder.Group, CancellationToken.None);

        Assert.Equal([Renderer], devices[IPAddress.Loopback]!.Services);
    }

    private static SsdpAnswer? Parse(string packet) => SsdpDiscovery.Parse(Encoding.UTF8.GetBytes(packet));

    private static UpnpDescription? Describe(string xml) => SsdpDiscovery.ParseDescription(Encoding.UTF8.GetBytes(xml));

    private static async Task<(UpnpDescription? Description, int Requests)> DownloadAsync(string status, string headers, string body)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var requests = 0;
        var server = Task.Run(async () =>
        {
            while (true)
            {
                using var client = await listener.AcceptTcpClientAsync();
                requests++;
                var stream = client.GetStream();
                _ = await stream.ReadAsync(new byte[4096]);
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{headers}Content-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"));
            }
        });
        var description = await SsdpDiscovery.DownloadAsync(new Uri($"http://{listener.LocalEndpoint}/d.xml"), CancellationToken.None);
        return (description, requests);
    }
}
