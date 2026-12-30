using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Options;

namespace Nethra.Tests;

public sealed class ApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task New_devices_are_discovered()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"), (NethraApp.Phone, "192.168.1.5"), ("00:00:03:00:00:01", "192.168.1.1"));

        var laptop = await _app.GetDeviceAsync(NethraApp.Laptop);
        Assert.Equal("Raspberry Pi Foundation", (string?)laptop["manufacturer"]);
        Assert.Equal("Online", (string?)laptop["status"]);
        Assert.Equal("Unknown", (string?)laptop["trustStatus"]);
        Assert.Equal("192.168.1.4", (string?)laptop["ipAddress"]);
        Assert.Equal("""["Arp"]""", laptop["lastDiscoverySources"]!.ToJsonString());
        Assert.False((bool)laptop["isGateway"]!);
        Assert.Equal(["Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));

        var phone = await _app.GetDeviceAsync(NethraApp.Phone);
        Assert.True((bool)phone["isRandomizedMac"]!);
        Assert.Null(phone["manufacturer"]);
        Assert.True((bool)(await _app.GetDeviceAsync("00:00:03:00:00:01"))["isGateway"]!);

        var overview = await _app.GetAsync("/overview");
        Assert.Equal(3, (int)overview["totalDevices"]!);
        Assert.Equal(3, (int)overview["onlineDevices"]!);
        Assert.Equal(3, (int)overview["unknownDevices"]!);
        Assert.Equal(3, overview["recentEvents"]!.AsArray().Count);
        Assert.Null(overview["activeScan"]);
        var scan = (await _app.GetAsync("/scans")).AsArray().Single()!;
        Assert.Equal("Completed", (string?)scan["status"]);
        Assert.Equal(3, (int)scan["deviceCount"]!);
    }

    [Fact]
    public async Task Repeated_results_create_no_duplicates()
    {
        var scanId = await _app.StartScanAsync();
        for (var i = 0; i < 2; i++)
        {
            var response = await _app.SubmitAsync(
                scanId, 1, (NethraApp.Laptop, "192.168.1.4"), (NethraApp.Laptop, "192.168.1.4"), (NethraApp.Laptop, "192.168.1.5"));
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitAsync(scanId, 1)).StatusCode);
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.5"), (NethraApp.Laptop, "192.168.1.4"));

        Assert.Single((await _app.GetAsync("/devices")).AsArray());
        Assert.Equal(2, (await _app.GetDeviceAsync(NethraApp.Laptop))["addresses"]!.AsArray().Count);
        Assert.Equal(["Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
    }

    [Fact]
    public async Task Ip_change_is_kept_in_the_history()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.9"));

        var device = await _app.GetDeviceAsync(NethraApp.Laptop);
        Assert.Equal("192.168.1.9", (string?)device["ipAddress"]);
        Assert.Equal(["192.168.1.9", "192.168.1.4"], device["addresses"]!.AsArray().Select(a => (string)a!["ipAddress"]!));
        Assert.Equal(["IpChanged 192.168.1.4 -> 192.168.1.9", "Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
    }

    [Fact]
    public async Task Device_goes_offline_after_three_completed_cycles_and_comes_back()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await _app.ScanAsync();
        await _app.ScanAsync();

        // Neither a cancelled nor a failed scan counts as a cycle, even with stored results.
        var cancelled = await _app.StartScanAsync();
        await _app.SubmitAsync(cancelled, 1);
        await _app.Web.PostAsync($"/api/v1/scans/{cancelled}/cancel", null);
        var failed = await _app.StartScanAsync();
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await _app.SubmitAsync(failed, attempt);
            await _app.CompleteAsync(failed, attempt, succeeded: false, "boom");
            await _app.ClaimAsync();
        }

        Assert.Equal("Failed", (string?)(await _app.GetAsync($"/scans/{failed}"))["status"]);
        Assert.Equal("Online", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);

        await _app.ScanAsync();
        Assert.Equal("Offline", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);
        Assert.Equal(1, (int)(await _app.GetAsync("/overview"))["offlineDevices"]!);

        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        Assert.Equal("Online", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);
        Assert.Equal(["Online", "Offline", "Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
    }

    [Theory]
    [InlineData("192.168.1.5/24", "192.168.1.1", null)]
    [InlineData("8.8.8.0/24", "8.8.8.8", null)]
    [InlineData("192.168.0.0/16", "192.168.1.1", null)]
    [InlineData("192.168.1.0/24", "192.168.2.1", null)]
    [InlineData("192.168.1.0/24", "192.168.1.1", "aa-bb-cc-dd-ee-ff")]
    public async Task Invalid_network_is_rejected(string subnet, string gatewayIp, string? gatewayMac)
    {
        var response = await _app.RegisterAsync(subnet, gatewayIp, gatewayMac);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData(NethraApp.Laptop, "192.168.2.4")]
    [InlineData("b8:27:eb:00:00:01", "192.168.1.4")]
    [InlineData("", "192.168.1.4")]
    public async Task Invalid_results_are_rejected(string mac, string ip)
    {
        var scanId = await _app.StartScanAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.SubmitAsync(scanId, 1, (NethraApp.Phone, "192.168.1.8"), (mac, ip))).StatusCode);
        Assert.Empty((await _app.GetAsync("/devices")).AsArray());
        Assert.Equal(HttpStatusCode.Conflict, (await _app.CompleteAsync(scanId, 1)).StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    public async Task Agent_endpoints_need_the_key(string? key)
    {
        using var client = _app.CreateClient();
        if (key is not null)
            client.DefaultRequestHeaders.Add("X-Agent-Key", key);

        // The bodies are invalid on purpose: the key is checked first.
        HttpResponseMessage[] responses =
        [
            await client.PostAsync("/api/v1/agents/register", Json("nonsense")),
            await client.PostAsync("/api/v1/agents/heartbeat", Json("nonsense")),
            await client.GetAsync("/api/v1/agents/jobs/next"),
            await client.PostAsync($"/api/v1/agents/jobs/{Guid.NewGuid()}/results", Json("nonsense")),
            await client.PostAsync($"/api/v1/agents/jobs/{Guid.NewGuid()}/services", Json("nonsense")),
            await client.PostAsync($"/api/v1/agents/jobs/{Guid.NewGuid()}/complete", Json("nonsense")),
        ];
        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }

    [Fact]
    public void Short_agent_key_stops_the_start()
    {
        using var app = new NethraApp(postgres.NewDatabase(), "CHANGE_ME");
        Assert.Throws<OptionsValidationException>(() => app.CreateClient());
    }

    [Fact]
    public async Task Only_one_concurrent_poll_claims_a_scan()
    {
        await _app.CreateScanAsync();
        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => _app.ClaimAsync()));

        var claimed = Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Equal(19, responses.Count(r => r.StatusCode == HttpStatusCode.NoContent));
        var job = await NethraApp.ReadAsync(claimed);
        Assert.Equal("192.168.1.0/24", (string?)job["subnet"]);
        Assert.Equal("Full", (string?)job["scanType"]);
        Assert.Equal(1, (int)job["attempt"]!);
        Assert.Equal(180, (int)job["timeoutSeconds"]!);
    }

    [Fact]
    public async Task Only_one_scan_can_be_active()
    {
        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => _app.Web.PostAsJsonAsync("/api/v1/scans", new { scanType = "Quick" })));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Expired_lease_is_retried_and_then_fails()
    {
        var scanId = await _app.StartScanAsync();

        _app.Clock.Advance(50);
        Assert.False(await HeartbeatAsync(scanId));
        _app.Clock.Advance(50);
        await _app.RunMonitorAsync();
        Assert.Equal("Running", (string?)(await _app.GetAsync($"/scans/{scanId}"))["status"]);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            _app.Clock.Advance(61);
            await _app.RunMonitorAsync();
            Assert.Equal(attempt < 3 ? "Pending" : "Failed", (string?)(await _app.GetAsync($"/scans/{scanId}"))["status"]);
            Assert.True(await HeartbeatAsync(scanId));
            await _app.ClaimAsync();
        }

        var scan = await _app.GetAsync($"/scans/{scanId}");
        Assert.Equal(3, (int)scan["attempts"]!);
        Assert.NotNull(scan["error"]);
        Assert.NotNull(scan["completedAt"]);
    }

    [Fact]
    public async Task Stale_attempt_is_refused()
    {
        var scanId = await _app.StartScanAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1, succeeded: false)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1, succeeded: false)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _app.ClaimAsync()).StatusCode);

        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitAsync(scanId, 1, (NethraApp.Laptop, "192.168.1.4"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1, succeeded: false)).StatusCode);
        var scan = await _app.GetAsync($"/scans/{scanId}");
        Assert.Equal("Running", (string?)scan["status"]);
        Assert.Equal(2, (int)scan["attempts"]!);
    }

    [Fact]
    public async Task Scan_can_be_cancelled()
    {
        var scanId = await _app.StartScanAsync();
        var response = await _app.Web.PostAsync($"/api/v1/scans/{scanId}/cancel", null);
        Assert.Equal("Cancelled", (string?)(await NethraApp.ReadAsync(response))["status"]);

        Assert.True(await HeartbeatAsync(scanId));
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.Web.PostAsync($"/api/v1/scans/{scanId}/cancel", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Web.PostAsync($"/api/v1/scans/{Guid.NewGuid()}/cancel", null)).StatusCode);
        await _app.CreateScanAsync();
    }

    [Fact]
    public async Task Scans_are_scheduled_only_while_the_agent_is_connected()
    {
        await _app.RunMonitorAsync();
        await _app.RunMonitorAsync();
        var full = (await _app.GetAsync("/scans")).AsArray().Single()!;
        Assert.Equal("Full", (string?)full["scanType"]);
        Assert.Equal("Scheduled", (string?)full["trigger"]);
        await _app.Web.PostAsync($"/api/v1/scans/{full["id"]}/cancel", null);

        _app.Clock.Advance(61);
        await _app.RunMonitorAsync();
        Assert.Single((await _app.GetAsync("/scans")).AsArray());
        Assert.False((bool)(await _app.GetAsync("/overview"))["agent"]!["connected"]!);

        await HeartbeatAsync(null);
        await _app.RunMonitorAsync();
        Assert.Equal("Quick", (string?)(await _app.GetAsync("/scans")).AsArray()[0]!["scanType"]);
        Assert.True((bool)(await _app.GetAsync("/overview"))["agent"]!["connected"]!);
    }

    [Fact]
    public async Task Device_can_be_renamed_and_trusted()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        var path = $"/api/v1/devices/{(await _app.GetDeviceAsync(NethraApp.Laptop))["id"]}";

        await _app.Web.PatchAsync(path, Json("""{ "friendlyName": " TV ", "deviceType": "TV" }"""));
        var device = await NethraApp.ReadAsync(await _app.Web.PatchAsync(path, Json("""{ "deviceType": null }""")));
        Assert.Equal("TV", (string?)device["friendlyName"]);
        Assert.Null(device["deviceType"]);

        for (var i = 0; i < 2; i++)
            device = await NethraApp.ReadAsync(await _app.Web.PutAsync($"{path}/trust", Json("""{ "trustStatus": "Trusted" }""")));
        Assert.Equal("Trusted", (string?)device["trustStatus"]);
        Assert.Equal(["TrustChanged Unknown -> Trusted", "Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
        Assert.Equal("TV", (string?)(await _app.GetAsync("/overview"))["recentEvents"]![0]!["deviceName"]);
        Assert.Empty((await _app.GetAsync("/devices?trust=Unknown")).AsArray());
        Assert.Single((await _app.GetAsync("/devices?trust=Trusted")).AsArray());

        string[] badBodies = [$$"""{ "friendlyName": "{{new string('a', 101)}}" }""", """{ "friendlyName": "a\u0000" }""", "null", "{"];
        foreach (var body in badBodies)
            Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PatchAsync(path, Json(body))).StatusCode);
        string[] badTrust = ["{}", """{ "trustStatus": 1 }""", """{ "trustStatus": "Friend" }"""];
        foreach (var body in badTrust)
            Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PutAsync($"{path}/trust", Json(body))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.GetAsync("/api/v1/devices?trust=9")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Web.PatchAsync($"/api/v1/devices/{Guid.NewGuid()}", Json("{}"))).StatusCode);
    }

    [Fact]
    public async Task Network_is_matched_by_gateway_mac_and_then_by_subnet()
    {
        async Task<string> NetworkIdAsync(string subnet, string gatewayIp, string? mac) =>
            (string)(await NethraApp.ReadAsync(await _app.RegisterAsync(subnet, gatewayIp, mac)))["networkId"]!;

        var home = await NetworkIdAsync("192.168.1.0/24", "192.168.1.1", "00:00:03:00:00:01");
        Assert.Equal(home, await NetworkIdAsync("192.168.1.0/24", "192.168.1.1", null));
        Assert.Equal(home, await NetworkIdAsync("192.168.7.0/24", "192.168.7.1", "00:00:03:00:00:01"));
        Assert.NotEqual(home, await NetworkIdAsync("192.168.7.0/24", "192.168.7.1", "00:00:03:00:00:99"));

        await _app.ScanAsync((NethraApp.Laptop, "192.168.7.4"));
        await NetworkIdAsync("192.168.1.0/24", "192.168.1.1", "00:00:03:00:00:01");
        Assert.Empty((await _app.GetAsync("/devices")).AsArray());
        Assert.Empty((await _app.GetAsync("/scans")).AsArray());
    }

    [Fact]
    public async Task Foreign_web_pages_cannot_write()
    {
        var scanId = (await _app.CreateScanAsync())["id"];
        async Task<HttpStatusCode> SendAsync(string path, string? origin, string? body = null, string mediaType = "text/plain")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            if (origin is not null)
                request.Headers.Add("Origin", origin);
            if (body is not null)
                request.Content = new StringContent(body, Encoding.UTF8, mediaType);
            return (await _app.Web.SendAsync(request)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync($"/api/v1/scans/{scanId}/cancel", "http://evil.example"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync($"/api/v1/scans/{scanId}/cancel", "null"));
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync("/hubs/network/negotiate", "http://evil.example"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync("/hubs/network/negotiate?negotiateVersion=1", "http://localhost:3000"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync("/hubs/network/negotiate?negotiateVersion=1", "http://127.0.0.1:3000"));
        Assert.Equal(HttpStatusCode.OK, await SendAsync($"/api/v1/scans/{scanId}/cancel", "http://localhost:3000"));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, await SendAsync("/api/v1/scans", null, """{ "scanType": "Full" }"""));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            await SendAsync("/api/v1/scans", null, "scanType=Full", "application/x-www-form-urlencoded"));

        using var rebinding = new HttpRequestMessage(HttpMethod.Get, "/api/v1/devices") { Headers = { Host = "evil.example" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.SendAsync(rebinding)).StatusCode);
    }

    [Fact]
    public async Task Cors_allows_only_the_frontend()
    {
        async Task<HttpResponseMessage> PreflightAsync(string origin)
        {
            using var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/devices/x");
            request.Headers.Add("Origin", origin);
            request.Headers.Add("Access-Control-Request-Method", "PATCH");
            request.Headers.Add("Access-Control-Request-Headers", "content-type");
            return await _app.Web.SendAsync(request);
        }

        Assert.Equal("http://localhost:3000", (await PreflightAsync("http://localhost:3000")).Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("http://127.0.0.1:3000", (await PreflightAsync("http://127.0.0.1:3000")).Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.False((await PreflightAsync("http://evil.example")).Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task Dashboards_hear_about_agent_connectivity()
    {
        await _app.RunMonitorAsync();
        var changes = new SemaphoreSlim(0);
        await using var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/network", options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _app.Server.CreateHandler();
            })
            .Build();
        connection.On("changed", () => { changes.Release(); });
        await connection.StartAsync(TestContext.Current.CancellationToken);

        _app.Clock.Advance(31);
        await _app.RunMonitorAsync();
        Assert.True(await changes.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "disconnect");
        await HeartbeatAsync(null);
        await _app.RunMonitorAsync();
        Assert.True(await changes.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), "reconnect");
    }

    [Fact]
    public async Task Unknown_agent_must_register_again()
    {
        var id = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = id })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Agent.GetAsync($"/api/v1/agents/jobs/next?agentId={id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.GetAsync("/openapi/v1.json")).StatusCode);
    }

    private async Task<bool> HeartbeatAsync(Guid? scanId)
    {
        var response = await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId, currentScanId = scanId });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (bool)(await NethraApp.ReadAsync(response))["cancelCurrentScan"]!;
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");
}
