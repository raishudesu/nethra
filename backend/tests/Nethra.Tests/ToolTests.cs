using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Nethra.Api.Features.Tools;
using Nethra.Domain;

namespace Nethra.Tests;

public sealed class ToolTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync()
    {
        await _app.RegisterAsync();
        _app.Services.GetRequiredService<ToolQueue>().HoldTime = TimeSpan.FromMilliseconds(50);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();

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
    [InlineData("127.1", false)]
    [InlineData("2130706433", false)]
    [InlineData("0x7f.0.0.1", false)]
    [InlineData("010.8.8.8", false)]
    [InlineData("8.8.8.8 ", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    public void Only_the_subnet_and_public_addresses_are_allowed(string address, bool allowed)
    {
        Assert.Equal(allowed, ToolTarget.IsAllowedAddress("192.168.1.0/24", address));
        Assert.False(ToolTarget.IsName(address));
    }

    [Theory]
    [InlineData("example.com", true)]
    [InlineData("printer", true)]
    [InlineData("_dmarc.example.com.", true)]
    [InlineData("xn--bcher-kva.example", true)]
    [InlineData("", false)]
    [InlineData("a..b", false)]
    [InlineData("-a.example", false)]
    [InlineData("example.com\n", false)]
    [InlineData("example.com/path", false)]
    [InlineData("a b", false)]
    [InlineData("bücher.example", false)]
    public void Names_are_plain(string name, bool valid) => Assert.Equal(valid, ToolTarget.IsName(name));

    [Theory]
    [InlineData("""{ "type": "Ping" }""")]
    [InlineData("""{ "type": "Ping", "target": "10.0.0.1" }""")]
    [InlineData("""{ "type": "Ping", "target": "1.1.1.1 -t" }""")]
    [InlineData("""{ "type": "Ping", "target": "1.1.1.1", "recordType": "A" }""")]
    [InlineData("""{ "type": "Traceroute", "target": "1.1.1.1", "deviceId": "0197b6f4-0000-7000-8000-000000000000" }""")]
    [InlineData("""{ "type": "DnsLookup", "target": "example.com" }""")]
    [InlineData("""{ "type": "DnsLookup", "target": "example.com", "recordType": "ANY" }""")]
    [InlineData("""{ "type": "DnsLookup", "target": "1.1.1.1", "recordType": "A" }""")]
    [InlineData("""{ "type": "WakeOnLan", "target": "AA:BB:CC:DD:EE:FF" }""")]
    [InlineData("""{ "type": "WakeOnLan" }""")]
    [InlineData("""{ "type": "Wifi", "target": "example.com" }""")]
    [InlineData("""{ "type": "Wifi", "recordType": "A" }""")]
    [InlineData("""{ "type": "Shell", "target": "example.com" }""")]
    public async Task Bad_requests_are_refused(string body)
    {
        var response = await _app.Web.PostAsync("/api/v1/tools", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await ClaimAsync()).StatusCode);
    }

    [Fact]
    public async Task A_tool_runs_beside_a_scan_and_leaves_no_trace_in_the_scans()
    {
        await _app.StartScanAsync();
        // The agent already waits when the user asks.
        _app.Services.GetRequiredService<ToolQueue>().HoldTime = TimeSpan.FromSeconds(10);
        var waiting = ClaimAsync();
        var run = await StartAsync(new { type = "Ping", target = "example.com" });
        Assert.Equal("Pending", (string?)run["status"]);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(new { type = "Ping", target = "1.1.1.1" })).StatusCode);

        var claimed = await NethraApp.ReadAsync(await waiting);
        Assert.Equal($$"""{"id":"{{run["id"]}}","type":"Ping","subnet":"192.168.1.0/24","target":"example.com","recordType":null}""", claimed.ToJsonString());
        Assert.Equal("Running", (string?)(await _app.GetAsync($"/tools/{run["id"]}"))["status"]);

        var result = new { agentId = _app.AgentId, address = "93.184.215.14", pings = new double?[] { 12.5, null } };
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(run, new { agentId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SubmitAsync(run, result)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(run, result)).StatusCode);

        var done = await _app.GetAsync($"/tools/{run["id"]}");
        Assert.Equal("Completed", (string?)done["status"]);
        Assert.Equal("""{"address":"93.184.215.14","pings":[12.5,null],"hops":null,"reached":false,"dns":null,"wifi":null}""", done["result"]!.ToJsonString());
        Assert.Single((await _app.GetAsync("/scans")).AsArray());

        _app.Clock.Advance(601);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Web.GetAsync($"/api/v1/tools/{run["id"]}")).StatusCode);
    }

    [Fact]
    public async Task Dns_answers_are_cleaned_and_bad_results_refused()
    {
        var run = await StartAsync(new { type = "DnsLookup", target = "example.com", recordType = "TXT" });
        Assert.Equal("TXT", (string?)(await NethraApp.ReadAsync(await ClaimAsync()))["recordType"]);

        object[] bad =
        [
            new { agentId = _app.AgentId, address = "<b>" },
            new { agentId = _app.AgentId, pings = new double?[] { -1 } },
            new { agentId = _app.AgentId, hops = new object?[] { null } },
            new { agentId = _app.AgentId, hops = new[] { new { address = "x", ms = 1 } } },
            new { agentId = _app.AgentId, hops = new[] { new { address = "1.1.1.1", ms = -1 } } },
            new { agentId = _app.AgentId, dns = new object?[] { null } },
            new { agentId = _app.AgentId, dns = new[] { new { outcome = "Answered", records = new string?[] { null } } } },
            new { agentId = _app.AgentId, dns = new[] { new { outcome = "Answered", records = Enumerable.Repeat("a", 21) } } },
        ];
        foreach (var body in bad)
            Assert.Equal(HttpStatusCode.BadRequest, (await SubmitAsync(run, body)).StatusCode);

        var records = new[] { "v=spf1\u202E\n -all", new string('x', 500), "\u0007" };
        Assert.Equal(HttpStatusCode.NoContent, (await SubmitAsync(run, new
        {
            agentId = _app.AgentId, dns = new[] { new { server = "fe80::1", outcome = "Answered", ms = 3.5, records } },
        })).StatusCode);
        var answer = (await _app.GetAsync($"/tools/{run["id"]}"))["result"]!["dns"]![0]!;
        Assert.Equal(["v=spf1 -all", new string('x', 200)], answer["records"]!.AsArray().Select(r => (string?)r));
    }

    [Fact]
    public async Task Wifi_names_are_cleaned_and_bad_reports_refused()
    {
        var run = await StartAsync(new { type = "Wifi" });
        Assert.Equal("Wifi", (string?)(await NethraApp.ReadAsync(await ClaimAsync()))["type"]);

        object Network(string? name = "a", int signalDbm = -50, string band = "Ghz5", int channel = 36) =>
            new { name, signalDbm, band, channel, security = "Wpa2" };
        object Report(params object?[] nearby) => new { agentId = _app.AgentId, wifi = new { state = "Ready", nearby } };
        object[] bad =
        [
            new { agentId = _app.AgentId, wifi = new { state = "Broken" } },
            new { agentId = _app.AgentId, wifi = new { state = "Ready", connection = new { security = "Wpa2", receiveMbps = -1, sendMbps = 1 } } },
            Report([null]),
            Report(Network(signalDbm: 5)),
            Report(Network(band: "Ghz60")),
            Report(Network(channel: 0)),
            Report([.. Enumerable.Repeat(Network(), 101)]),
        ];
        foreach (var body in bad)
            Assert.Equal(HttpStatusCode.BadRequest, (await SubmitAsync(run, body)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SubmitAsync(run, Report(Network("<b>Free\u202E\n"), Network("\u0007"), Network(null)))).StatusCode);
        var wifi = (await _app.GetAsync($"/tools/{run["id"]}"))["result"]!["wifi"]!;
        Assert.Equal("Ready", (string?)wifi["state"]);
        Assert.Equal(["<b>Free", null, null], wifi["nearby"]!.AsArray().Select(n => (string?)n!["name"]));

        var refused = await StartAsync(new { type = "Wifi" });
        await ClaimAsync();
        await SubmitAsync(refused, new { agentId = _app.AgentId, wifi = new { state = "Refused" } });
        Assert.Equal("""{"state":"Refused","connection":null,"carriesNetwork":false,"scannedAt":null,"nearby":null}""",
            (await _app.GetAsync($"/tools/{refused["id"]}"))["result"]!["wifi"]!.ToJsonString());
    }

    [Fact]
    public async Task Wake_on_lan_takes_the_address_of_an_offline_device_from_the_database()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.20"), (NethraApp.Phone, "192.168.1.30"));
        var id = (await _app.GetDeviceAsync(NethraApp.Laptop))["id"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(new { type = "WakeOnLan", deviceId = id })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(new { type = "WakeOnLan", deviceId = Guid.NewGuid() })).StatusCode);

        while ((string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"] == "Online")
            await _app.ScanAsync((NethraApp.Phone, "192.168.1.30"));
        await HeartbeatAsync();
        var run = await StartAsync(new { type = "WakeOnLan", deviceId = id });
        Assert.Equal(NethraApp.Laptop, (string?)(await NethraApp.ReadAsync(await ClaimAsync()))["target"]);
        await SubmitAsync(run, new { agentId = _app.AgentId });

        await StartAsync(new { type = "Ping", deviceId = id });
        Assert.Equal("192.168.1.20", (string?)(await NethraApp.ReadAsync(await ClaimAsync()))["target"]);

        // A device of the previous network cannot be reached from the new one.
        await _app.RegisterAsync("192.168.7.0/24", "192.168.7.1", "00:00:03:00:00:99");
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(new { type = "WakeOnLan", deviceId = id })).StatusCode);
    }

    [Fact]
    public async Task An_old_silent_or_missing_agent_gives_a_message()
    {
        Assert.True((bool)(await HeartbeatAsync())["toolRequests"]!);
        var ignored = await StartAsync(new { type = "Ping", target = "1.1.1.1" });
        _app.Clock.Advance(7);
        ignored = await _app.GetAsync($"/tools/{ignored["id"]}");
        Assert.Equal("Failed", (string?)ignored["status"]);
        Assert.Contains("Update the agent", (string?)ignored["error"]);
        Assert.Equal(HttpStatusCode.NoContent, (await ClaimAsync()).StatusCode);

        var lost = await StartAsync(new { type = "Ping", target = "1.1.1.1" });
        Assert.Equal(HttpStatusCode.OK, (await ClaimAsync()).StatusCode);
        _app.Clock.Advance(21);
        Assert.Contains("in time", (string?)(await _app.GetAsync($"/tools/{lost["id"]}"))["error"]);
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitAsync(lost, new { agentId = _app.AgentId })).StatusCode);

        await HeartbeatAsync();
        var refused = await StartAsync(new { type = "Ping", target = "router.example" });
        await ClaimAsync();
        await SubmitAsync(refused, new { agentId = _app.AgentId, error = "127.0.0.1 is refused." });
        Assert.Equal("127.0.0.1 is refused.", (string?)(await _app.GetAsync($"/tools/{refused["id"]}"))["error"]);

        _app.Clock.Advance(31);
        var response = await PostAsync(new { type = "Ping", target = "1.1.1.1" });
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("disconnected", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Agent.GetAsync($"/api/v1/agents/tools/next?agentId={Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Starts_are_limited_and_two_agents_cannot_take_the_same_request()
    {
        for (var i = 0; i < 20; i++)
        {
            var run = await StartAsync(new { type = "Ping", target = "1.1.1.1" });
            var claims = await Task.WhenAll(ClaimAsync(), ClaimAsync());
            Assert.Single(claims, c => c.StatusCode == HttpStatusCode.OK);
            await SubmitAsync(run, new { agentId = _app.AgentId });
        }

        var response = await PostAsync(new { type = "Ping", target = "1.1.1.1" });
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    private Task<HttpResponseMessage> PostAsync(object body) => _app.Web.PostAsJsonAsync("/api/v1/tools", body);

    private async Task<JsonNode> StartAsync(object body)
    {
        var response = await PostAsync(body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await NethraApp.ReadAsync(response);
    }

    private Task<HttpResponseMessage> ClaimAsync() => _app.Agent.GetAsync($"/api/v1/agents/tools/next?agentId={_app.AgentId}");

    private Task<HttpResponseMessage> SubmitAsync(JsonNode run, object body) =>
        _app.Agent.PostAsJsonAsync($"/api/v1/agents/tools/{run["id"]}/result", body);

    private async Task<JsonNode> HeartbeatAsync() =>
        await NethraApp.ReadAsync(await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId }));
}
