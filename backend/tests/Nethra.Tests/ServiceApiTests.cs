using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

public sealed class ServiceApiTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string UnknownMaker = "02:00:00:00:00:07";

    private readonly NethraApp _app = new(postgres.NewDatabase(), serviceInspection: true);

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Advertised_data_is_stored_and_never_erased()
    {
        await _app.ScanJsonAsync($$"""
            [{ "macAddress": "{{UnknownMaker}}", "ipAddress": "192.168.1.7", "hostname": "cast", "discoverySources": ["Arp", "Mdns", "Ssdp"],
               "advertised": { "name": "Living Room", "model": "Chromecast", "manufacturer": "Google", "services": ["_googlecast._tcp"] } }]
            """);
        // An agent without this field, a null, empty fields and unusable text must all keep the stored values.
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"));
        string[] empty = ["null", "{}", """{ "name": null, "services": null }""", """{ "name": " ", "model": "\u202e", "services": [null, "\u0000"] }"""];
        foreach (var advertised in empty)
        {
            await _app.ScanJsonAsync(
                $$"""[{ "macAddress": "{{UnknownMaker}}", "ipAddress": "192.168.1.7", "discoverySources": ["Arp"], "advertised": {{advertised}} }]""");
        }

        var device = await _app.GetDeviceAsync(UnknownMaker);
        Assert.Equal("Living Room", (string?)device["advertisedName"]);
        Assert.Equal("Chromecast", (string?)device["model"]);
        Assert.Equal("Google", (string?)device["manufacturer"]);
        Assert.Equal("TV", (string?)device["detectedType"]);
        Assert.Equal("Reports the model Chromecast", (string?)device["detectedTypeReason"]);
        Assert.Equal("""["_googlecast._tcp"]""", device["advertisedServices"]!.ToJsonString());
        Assert.Null(device["deviceType"]);
        Assert.Equal("Living Room", (string?)(await _app.GetAsync("/overview"))["recentEvents"]![0]!["deviceName"]);
        var listed = (await _app.GetAsync("/devices"))[0]!;
        Assert.Equal("TV", (string?)listed["detectedType"]);
        Assert.False(listed.AsObject().ContainsKey("detectedTypeReason"));
    }

    [Fact]
    public async Task Odd_advertised_text_does_not_fail_the_scan()
    {
        var services = string.Join(",", Enumerable.Range(0, 60).Select(i => $"\"_s{i}._tcp\""));
        await _app.ScanJsonAsync($$"""
            [{ "macAddress": "{{UnknownMaker}}", "ipAddress": "192.168.1.7", "discoverySources": ["Mdns"],
               "advertised": { "name": "a\u0000\u202eb", "model": "\ud800", "manufacturer": "{{new string('m', 5000)}}", "services": [{{services}}] } },
             { "macAddress": "{{NethraApp.Laptop}}", "ipAddress": "192.168.1.8", "discoverySources": ["Arp"],
               "advertised": { "manufacturer": "Fake" } }]
            """);

        var device = await _app.GetDeviceAsync(UnknownMaker);
        Assert.Equal("ab", (string?)device["advertisedName"]);
        Assert.Null(device["model"]);
        Assert.Equal(new string('m', 200), (string?)device["manufacturer"]);
        Assert.Equal(50, device["advertisedServices"]!.AsArray().Count);
        Assert.Null(device["detectedType"]);
        Assert.Null(device["detectedTypeReason"]);
        Assert.Equal("Raspberry Pi Foundation", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["manufacturer"]);
    }

    [Fact]
    public async Task Advertised_data_of_one_mac_with_several_addresses_is_merged()
    {
        string Sighting(string ip, string advertised) =>
            $$"""{ "macAddress": "{{UnknownMaker}}", "ipAddress": "{{ip}}", "discoverySources": ["Arp"], "advertised": {{advertised}} }""";
        var first = Sighting("192.168.1.7", """{ "name": "First", "services": ["_http._tcp"] }""");
        var second = Sighting("192.168.1.8", """{ "name": "Second", "model": "X1", "services": ["_HTTP._tcp", "_ipp._tcp"] }""");
        await _app.ScanJsonAsync($"[{first}, {second}]");
        await _app.ScanJsonAsync($"[{second}, {first}]");

        var device = await _app.GetDeviceAsync(UnknownMaker);
        Assert.Equal("First", (string?)device["advertisedName"]);
        Assert.Equal("X1", (string?)device["model"]);
        Assert.Equal("""["_http._tcp","_ipp._tcp"]""", device["advertisedServices"]!.ToJsonString());
        Assert.Equal("Printer", (string?)device["detectedType"]);
    }

    [Fact]
    public async Task Services_of_a_device_are_inspected()
    {
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"));
        var id = await DeviceIdAsync();
        Assert.Equal("""{"inspectedAt":null,"services":[]}""", (await _app.GetAsync($"/devices/{id}/services")).ToJsonString());
        Assert.True((bool)(await _app.GetAsync("/overview"))["serviceInspectionEnabled"]!);

        var created = await InspectAsync(id);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var scan = await NethraApp.ReadAsync(created);
        Assert.Equal("Services", (string?)scan["scanType"]);
        Assert.Equal("Manual", (string?)scan["trigger"]);
        Assert.Equal(id, (string?)scan["targetDeviceId"]);
        Assert.Equal(HttpStatusCode.Conflict, (await InspectAsync(id)).StatusCode);

        var job = await NethraApp.ReadAsync(await _app.ClaimAsync());
        Assert.Equal($$"""{"ipAddress":"192.168.1.7","macAddress":"{{UnknownMaker}}"}""", job["target"]!.ToJsonString());
        var scanId = job["scanId"]!.GetValue<Guid>();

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

        Assert.Equal(HttpStatusCode.Conflict, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, 9100, 22, 4444)).StatusCode);
        Assert.True(await changes.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, 1)).StatusCode);

        var services = await _app.GetAsync($"/devices/{id}/services");
        Assert.Equal(_app.Clock.GetUtcNow(), services["inspectedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(
            """[{"port":22,"protocol":"Tcp","serviceName":"SSH"},{"port":4444,"protocol":"Tcp","serviceName":null},{"port":9100,"protocol":"Tcp","serviceName":"Raw printing"}]""",
            services["services"]!.ToJsonString());
        Assert.Equal("Printer", (string?)(await _app.GetDeviceAsync(UnknownMaker))["detectedType"]);
        var finished = await _app.GetAsync($"/scans/{scanId}");
        Assert.Equal("Completed", (string?)finished["status"]);
        Assert.Null(finished["deviceCount"]);

        // New results replace the old ones, also when nothing is open.
        await InspectAndSubmitAsync(id);
        Assert.Empty((await _app.GetAsync($"/devices/{id}/services"))["services"]!.AsArray());
        Assert.Null((await _app.GetDeviceAsync(UnknownMaker))["detectedType"]);
    }

    [Fact]
    public async Task Services_scans_do_not_change_presence_or_the_schedule()
    {
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"), (NethraApp.Laptop, "192.168.1.8"));
        var before = (await _app.GetDeviceAsync(UnknownMaker))["lastSeenAt"]!.ToJsonString();
        var id = await DeviceIdAsync();
        for (var i = 0; i < 4; i++)
        {
            _app.Clock.Advance(14);
            await InspectAndSubmitAsync(id, 80);
        }

        Assert.Equal(before, (await _app.GetDeviceAsync(UnknownMaker))["lastSeenAt"]!.ToJsonString());
        Assert.Equal("Online", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);

        _app.Clock.Advance(5);
        await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId });
        await _app.RunMonitorAsync();
        var latest = (await _app.GetAsync("/scans"))[0]!;
        Assert.Equal("Quick", (string?)latest["scanType"]);
        Assert.Equal("Scheduled", (string?)latest["trigger"]);
        Assert.Null(latest["targetDeviceId"]);
    }

    [Fact]
    public async Task Invalid_service_results_are_rejected()
    {
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"), (NethraApp.Laptop, "192.168.1.8"));
        await InspectAsync(await DeviceIdAsync());
        var scanId = (await NethraApp.ReadAsync(await _app.ClaimAsync()))["scanId"]!.GetValue<Guid>();

        int[][] badPorts = [[0], [65536], [-1], [80, 80], [.. Enumerable.Range(1, 201)]];
        foreach (var ports in badPorts)
            Assert.Equal(HttpStatusCode.BadRequest, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, ports)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.SubmitServicesAsync(scanId, 1, NethraApp.Laptop, 80)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitServicesAsync(scanId, 2, UnknownMaker, 80)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitAsync(scanId, 1, (UnknownMaker, "192.168.1.7"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.SubmitServicesAsync(Guid.NewGuid(), 1, UnknownMaker, 80)).StatusCode);
        Assert.Equal(
            HttpStatusCode.NoContent,
            (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, [.. Enumerable.Range(1, 199), 65535])).StatusCode);
        await _app.CompleteAsync(scanId, 1);

        var full = await _app.StartScanAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitServicesAsync(full, 1, UnknownMaker, 80)).StatusCode);
    }

    [Fact]
    public async Task Services_scan_is_retried_after_a_lost_lease_and_can_be_cancelled()
    {
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"));
        var id = await DeviceIdAsync();
        var scanId = (await NethraApp.ReadAsync(await InspectAsync(id)))["id"]!.GetValue<Guid>();
        await _app.ClaimAsync();
        _app.Clock.Advance(61);
        await _app.RunMonitorAsync();

        var job = await NethraApp.ReadAsync(await _app.ClaimAsync());
        Assert.Equal(2, (int)job["attempt"]!);
        Assert.NotNull(job["target"]);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, 80)).StatusCode);
        await _app.Web.PostAsync($"/api/v1/scans/{scanId}/cancel", null);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitServicesAsync(scanId, 2, UnknownMaker, 80)).StatusCode);
        Assert.Null((await _app.GetAsync($"/devices/{id}/services"))["inspectedAt"]);
    }

    [Fact]
    public async Task Only_a_device_that_can_be_reached_is_inspected()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await InspectAsync(Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Web.GetAsync($"/api/v1/devices/{Guid.NewGuid()}/services")).StatusCode);
        Assert.Equal(
            HttpStatusCode.BadRequest, (await _app.Web.PostAsJsonAsync("/api/v1/scans", new { scanType = "Services" })).StatusCode);

        await _app.ScanAsync((UnknownMaker, "192.168.1.7"));
        var id = await DeviceIdAsync();

        // The device is gone by the time the agent asks for the job.
        var scan = await NethraApp.ReadAsync(await InspectAsync(id));
        await using (var db = OpenDatabase(_app))
            await db.Devices.ExecuteUpdateAsync(d => d.SetProperty(x => x.Status, Domain.DeviceStatus.Offline));
        Assert.Equal(HttpStatusCode.NoContent, (await _app.ClaimAsync()).StatusCode);
        var failed = await _app.GetAsync($"/scans/{scan["id"]}");
        Assert.Equal("Failed", (string?)failed["status"]);
        Assert.NotNull(failed["error"]);

        Assert.Equal(HttpStatusCode.Conflict, (await InspectAsync(id)).StatusCode);
        await _app.ScanAsync((UnknownMaker, "192.168.1.7"));

        // The same home network with a new address range, before any scan has seen the new addresses.
        await InspectAsync(id);
        await _app.RegisterAsync("192.168.7.0/24", "192.168.7.1");
        Assert.Equal(HttpStatusCode.NoContent, (await _app.ClaimAsync()).StatusCode);

        // Another network becomes the active one.
        await _app.RegisterAsync("192.168.1.0/24", "192.168.1.1", "00:00:03:00:00:99");
        Assert.Equal(HttpStatusCode.Conflict, (await InspectAsync(id)).StatusCode);
    }

    [Fact]
    public async Task Inspection_is_disabled_by_default()
    {
        await using var app = new NethraApp(postgres.NewDatabase());
        Assert.False((bool)(await app.GetAsync("/overview"))["serviceInspectionEnabled"]!);
        await app.RegisterAsync();
        await app.ScanAsync((UnknownMaker, "192.168.1.7"));
        Assert.False((bool)(await app.GetAsync("/overview"))["serviceInspectionEnabled"]!);
        var id = (await app.GetDeviceAsync(UnknownMaker))["id"];

        var response = await app.Web.PostAsync($"/api/v1/devices/{id}/services/inspect", null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Null((await app.GetAsync("/overview"))["activeScan"]);
    }

    [Fact]
    public async Task Upgrade_keeps_existing_data()
    {
        var connectionString = postgres.NewDatabase();
        await using (var db = OpenDatabase(connectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync("Initial");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Networks" VALUES ('00000000-0000-0000-0000-000000000001', 'Wi-Fi', '192.168.1.0/24', '192.168.1.1', NULL, TRUE);
                INSERT INTO "Devices" ("Id", "NetworkId", "MacAddress", "IpAddress", "FriendlyName", "Status", "TrustStatus", "FirstSeenAt",
                    "LastSeenAt", "LastSeenScanId", "LastDiscoverySources", "MissedCycles", "CurrentIpMisses")
                VALUES ('00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000001', '00:4B:12:00:00:01', '192.168.1.7',
                    'Lamp', 'Online', 'Trusted', now(), now(), '00000000-0000-0000-0000-000000000003', ARRAY[0, 1], 0, 0);
                INSERT INTO "Scans" ("Id", "NetworkId", "ScanType", "Trigger", "Status", "CreatedAt", "Attempts")
                VALUES ('00000000-0000-0000-0000-000000000003', '00000000-0000-0000-0000-000000000001', 'Full', 'Manual', 'Completed', now(), 1);
                """);
        }

        await using var app = new NethraApp(connectionString);
        var device = await app.GetDeviceAsync("00:4B:12:00:00:01");
        Assert.Equal("Lamp", (string?)device["friendlyName"]);
        Assert.Equal("Trusted", (string?)device["trustStatus"]);
        Assert.Equal("""["Arp","Icmp"]""", device["lastDiscoverySources"]!.ToJsonString());
        Assert.Empty(device["advertisedServices"]!.AsArray());
        Assert.Equal("SmartHome", (string?)device["detectedType"]);
        Assert.Null((await app.GetAsync("/scans"))[0]!["targetDeviceId"]);
    }

    private async Task<string> DeviceIdAsync() => (string)(await _app.GetDeviceAsync(UnknownMaker))["id"]!;

    private Task<HttpResponseMessage> InspectAsync(string deviceId) =>
        _app.Web.PostAsync($"/api/v1/devices/{deviceId}/services/inspect", null);

    private async Task InspectAndSubmitAsync(string deviceId, params int[] ports)
    {
        Assert.Equal(HttpStatusCode.Created, (await InspectAsync(deviceId)).StatusCode);
        var scanId = (await NethraApp.ReadAsync(await _app.ClaimAsync()))["scanId"]!.GetValue<Guid>();
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitServicesAsync(scanId, 1, UnknownMaker, ports)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 1)).StatusCode);
    }

    private static NethraDbContext OpenDatabase(string connectionString) =>
        new(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(connectionString).Options);

    private static NethraDbContext OpenDatabase(NethraApp app) => OpenDatabase(app.ConnectionString);
}
