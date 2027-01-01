using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

public sealed class SecurityCheckTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const string OldRouter = "00:00:03:00:00:01";
    private const string NewRouter = "00:00:03:00:00:99";
    private const string Lamp = "00:4B:12:00:00:01";
    private const string Television = "00:4B:12:00:00:02";

    private static readonly (string, string)[] Home =
        [(NethraApp.Laptop, "192.168.1.4"), (NethraApp.Phone, "192.168.1.5"), (Lamp, "192.168.1.6"), (Television, "192.168.1.7")];

    private readonly NethraApp _app = new(postgres.NewDatabase(), serviceInspection: true);

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task New_ports_give_one_alert_after_the_first_inspection()
    {
        await _app.ScanAsync(Home);
        await InspectAsync(Lamp, 80);
        Assert.Empty(await AlertsAsync());

        await InspectAsync(Lamp, 445, 80, 23);
        await InspectAsync(Lamp, 445, 80, 23);
        Assert.Equal(["NewOpenPorts 23, 445"], await AlertsAsync());
        Assert.Equal(Lamp, (string?)(await _app.GetAsync("/alerts"))[0]!["deviceName"]);

        // Another device has its own baseline, also when nothing is open.
        await InspectAsync(Television);
        await InspectAsync(Television, 23);
        Assert.Equal(["NewOpenPorts 23", "NewOpenPorts 23, 445"], await AlertsAsync());
    }

    [Fact]
    public async Task A_port_that_comes_and_goes_gives_an_alert_once_in_30_days()
    {
        await _app.ScanAsync(Home);
        await InspectAsync(Lamp, 80, 7000);
        for (var i = 0; i < 3; i++)
        {
            await InspectAsync(Lamp, 80);
            await InspectAsync(Lamp, 80, 7000);
        }
        Assert.Equal(["NewOpenPorts 7000"], await AlertsAsync());

        // Only the other port is news.
        await InspectAsync(Lamp, 80);
        await InspectAsync(Lamp, 80, 7000, 23);
        Assert.Equal(["NewOpenPorts 23", "NewOpenPorts 7000"], await AlertsAsync());

        await InspectAsync(Lamp, 80);
        await ExecuteAsync("""UPDATE "Alerts" SET "CreatedAt" = "CreatedAt" - interval '31 days'""");
        await InspectAsync(Lamp, 80, 7000);
        Assert.Equal("NewOpenPorts 7000", (await AlertsAsync())[0]);
        Assert.Equal(3, (await AlertsAsync()).Length);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_inspection_that_does_not_complete_changes_no_baseline(bool cancel)
    {
        await _app.ScanAsync(Home);
        // Neither as the first one, nor after one.
        await StopAsync(80);
        await InspectAsync(Lamp, 80, 443);
        Assert.Empty(await AlertsAsync());
        await StopAsync(80, 443, 23);
        Assert.Empty(await AlertsAsync());
        await InspectAsync(Lamp, 80, 443, 23);
        Assert.Equal(["NewOpenPorts 23"], await AlertsAsync());

        async Task StopAsync(params int[] ports)
        {
            var scanId = await StartInspectionAsync(Lamp);
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                if (attempt > 1)
                    await _app.ClaimAsync();
                Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitServicesAsync(scanId, attempt, Lamp, ports)).StatusCode);
                if (cancel)
                {
                    await _app.Web.PostAsync($"/api/v1/scans/{scanId}/cancel", null);
                    return;
                }
                Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, attempt, succeeded: false)).StatusCode);
            }
        }
    }

    [Fact]
    public async Task Another_router_in_a_scan_gives_one_alert_until_it_is_accepted()
    {
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home]);
        Assert.Empty(await AlertsAsync());
        Assert.True((bool)(await RouterAsync())["isAccepted"]!);

        // Both answer for a moment.
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), (NewRouter, "192.168.1.1"), .. Home]);
        Assert.Equal([$"NewDevice"], await AlertsAsync());

        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        string[] expected = [$"RouterChanged {NewRouter}", "NewDevice"];
        Assert.Equal(expected, await AlertsAsync());
        var router = await RouterAsync();
        Assert.Equal(NewRouter, (string?)router["macAddress"]);
        Assert.False((bool)router["isAccepted"]!);
        Assert.Equal($"""["{OldRouter}"]""", router["acceptedMacAddresses"]!.ToJsonString());
        Assert.True((bool)(await _app.GetDeviceAsync(NewRouter))["isGateway"]!);

        // The two take turns. The network and its devices stay.
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home]);
        Assert.True((bool)(await RouterAsync())["isAccepted"]!);
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        Assert.Equal(expected, await AlertsAsync());
        Assert.Equal(6, (await _app.GetAsync("/devices")).AsArray().Count);

        Assert.Equal(HttpStatusCode.Conflict, (await AcceptAsync(OldRouter)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AcceptAsync("router")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(NewRouter)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AcceptAsync(NewRouter)).StatusCode);
        _app.Clock.Advance(2 * 86400);
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home]);
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        Assert.Equal(expected, await AlertsAsync());
        Assert.Equal(2, (await RouterAsync())["acceptedMacAddresses"]!.AsArray().Count);
    }

    [Fact]
    public async Task An_unaccepted_router_gives_an_alert_again_on_another_day()
    {
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), (NewRouter, "192.168.1.9")]);
        await _app.ScanAsync((NewRouter, "192.168.1.1"));
        await _app.ScanAsync((OldRouter, "192.168.1.1"));
        _app.Clock.Advance(86400);
        await _app.ScanAsync((NewRouter, "192.168.1.1"));
        Assert.Equal([$"RouterChanged {NewRouter}", $"RouterChanged {NewRouter}"], await AlertsAsync());
    }

    [Fact]
    public async Task The_first_router_gives_no_alert()
    {
        await _app.RegisterAsync("192.168.5.0/24", "192.168.5.1", gatewayMac: null);
        Assert.Null((await RouterAsync())["macAddress"]);
        await _app.ScanAsync((NethraApp.Laptop, "192.168.5.4"));
        await _app.ScanAsync((NethraApp.Laptop, "192.168.5.4"), (OldRouter, "192.168.5.1"));
        Assert.Equal(["NewDevice"], await AlertsAsync());
        Assert.Equal(OldRouter, (string?)(await RouterAsync())["macAddress"]);
        Assert.True((bool)(await RouterAsync())["isAccepted"]!);
    }

    [Fact]
    public async Task A_new_router_at_registration_keeps_the_home()
    {
        var home = await NetworkIdAsync();
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home]);
        await SendSampleAsync();
        // An old scan is still waiting when the agent comes back.
        await _app.CreateScanAsync();

        await _app.RegisterAsync("192.168.1.0/24", gatewayMac: NewRouter);
        Assert.NotEqual(home, await NetworkIdAsync());
        await SendSampleAsync();
        _app.Clock.Advance(30);
        await SendSampleAsync();
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home.Take(3)]);

        Assert.Equal(home, await NetworkIdAsync());
        Assert.Equal([$"NewDevice", $"RouterChanged {NewRouter}"], (await AlertsAsync()).Order());
        Assert.Equal(6, (await _app.GetAsync("/devices")).AsArray().Count);
        Assert.Equal(["Cancelled", "Completed", "Completed"], (await _app.GetAsync("/scans")).AsArray().Select(s => (string?)s!["status"]).Order());
        Assert.Empty((await RouterAsync())["earlierNetworks"]!.AsArray());
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        Assert.Equal(2, (await _app.GetAsync("/connection"))["hours"]!.AsArray().Sum(h => (int)h!["samples"]!));

        // It is the same network from now on, whichever of the two answers.
        await _app.RegisterAsync("192.168.1.0/24", gatewayMac: NewRouter);
        Assert.Equal(home, await NetworkIdAsync());
        await _app.RegisterAsync("192.168.1.0/24", gatewayMac: OldRouter);
        Assert.Equal(home, await NetworkIdAsync());
    }

    [Fact]
    public async Task Another_place_with_the_same_subnet_stays_apart()
    {
        var home = await NetworkIdAsync();
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home]);
        await _app.RegisterAsync("192.168.1.0/24", gatewayMac: NewRouter);
        // This PC and the phone travel together.
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home.Take(2)]);
        Assert.Empty(await AlertsAsync());
        Assert.Equal(3, (await _app.GetAsync("/devices")).AsArray().Count);
        var earlier = (await RouterAsync())["earlierNetworks"]!.AsArray().Single()!;
        Assert.Equal(home, (string?)earlier["id"]);
        Assert.Equal(5, (int)earlier["devices"]!);
        Assert.Equal(2, (int)earlier["sharedDevices"]!);

        await _app.RegisterAsync();
        Assert.Equal(home, await NetworkIdAsync());
        Assert.Empty(await AlertsAsync());
        Assert.Equal(5, (await _app.GetAsync("/devices")).AsArray().Count);
    }

    [Fact]
    public async Task The_user_can_join_a_small_home_after_a_new_router()
    {
        var home = await NetworkIdAsync();
        await _app.ScanAsync([(OldRouter, "192.168.1.1"), .. Home.Take(2)]);
        await EditAsync(NethraApp.Laptop, "Work laptop", "Old note", "Work", "Desk");
        await _app.RegisterAsync("192.168.1.0/24", gatewayMac: NewRouter);
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home.Take(2)]);
        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home.Take(3)]);
        await EditAsync(NethraApp.Laptop, "Other name", "New note", "desk", "Upstairs");
        await EditAsync(NethraApp.Phone, "My phone", "Same", "Mine");
        await InspectAsync(NethraApp.Laptop, 80);

        Assert.Equal(HttpStatusCode.NotFound, (await JoinAsync(Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await JoinAsync(await NetworkIdAsync())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await JoinAsync(home)).StatusCode);

        Assert.Equal(home, await NetworkIdAsync());
        var router = await RouterAsync();
        Assert.Equal(NewRouter, (string?)router["macAddress"]);
        Assert.True((bool)router["isAccepted"]!);
        Assert.Empty(router["earlierNetworks"]!.AsArray());
        Assert.Equal(5, (await _app.GetAsync("/devices")).AsArray().Count);
        var laptop = await _app.GetDeviceAsync(NethraApp.Laptop);
        Assert.Equal("Work laptop", (string?)laptop["friendlyName"]);
        Assert.Equal("Old note\n\nNew note", (string?)laptop["note"]);
        Assert.Equal("""["Work","Desk","Upstairs"]""", laptop["tags"]!.ToJsonString());
        var phone = await _app.GetDeviceAsync(NethraApp.Phone);
        Assert.Equal("My phone", (string?)phone["friendlyName"]);
        Assert.Equal("Same", (string?)phone["note"]);
        Assert.Null((await _app.GetDeviceAsync(OldRouter))["note"]);
        Assert.Equal(["Discovered 192.168.1.4", "Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
        Assert.Equal(4, (await _app.GetAsync("/scans")).AsArray().Count);

        await _app.ScanAsync([(NewRouter, "192.168.1.1"), .. Home]);
        Assert.DoesNotContain(await AlertsAsync(), a => a.StartsWith("RouterChanged"));
    }

    [Fact]
    public async Task Upgrade_takes_what_is_known_as_the_baseline_and_can_be_undone()
    {
        var connectionString = postgres.NewDatabase();
        await using var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(connectionString).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("ConnectionMonitor", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync($"""
            INSERT INTO "Networks" ("Id", "Name", "Subnet", "GatewayIp", "GatewayMac", "IsActive") VALUES
                ('00000000-0000-0000-0000-000000000001', 'Wi-Fi', '192.168.1.0/24', '192.168.1.1', '{OldRouter}', TRUE),
                ('00000000-0000-0000-0000-000000000009', 'Other', '192.168.9.0/24', '192.168.9.1', NULL, FALSE);
            INSERT INTO "Devices" ("Id", "NetworkId", "MacAddress", "IpAddress", "Status", "TrustStatus", "FirstSeenAt", "LastSeenAt", "LastSeenScanId",
                "LastDiscoverySources", "MissedCycles", "CurrentIpMisses", "AdvertisedServices", "OpenTcpPorts", "ServicesInspectedAt")
            SELECT id::uuid, '00000000-0000-0000-0000-000000000001', mac, ip, 'Online', 'Unknown', now(), now(), '00000000-0000-0000-0000-000000000003',
                ARRAY[0], 0, 0, ARRAY[]::text[], ports, inspected
            FROM (VALUES ('00000000-0000-0000-0000-000000000002', '{Lamp}', '192.168.1.6', ARRAY[80, 23], now()),
                         ('00000000-0000-0000-0000-000000000004', '{Television}', '192.168.1.7', ARRAY[]::int[], NULL)) v(id, mac, ip, ports, inspected);
            INSERT INTO "DeviceAddresses" ("Id", "DeviceId", "IpAddress", "FirstSeenAt", "LastSeenAt")
            SELECT gen_random_uuid(), "Id", "IpAddress", now(), now() FROM "Devices";
            """, TestContext.Current.CancellationToken);

        await using (var app = new NethraApp(connectionString, serviceInspection: true))
        {
            await app.RegisterAsync();
            await app.ScanAsync((OldRouter, "192.168.1.1"), (Lamp, "192.168.1.6"), (Television, "192.168.1.7"));
            await InspectAsync(app, Lamp, 80, 23);
            await InspectAsync(app, Television, 80, 23);
            Assert.Equal(["NewDevice"], await AlertsAsync(app));
            Assert.True((bool)(await app.GetAsync("/router"))["isAccepted"]!);

            await InspectAsync(app, Lamp, 80, 23, 445);
            await app.ScanAsync((NewRouter, "192.168.1.1"), (Lamp, "192.168.1.6"));
            Assert.Equal(4, (await AlertsAsync(app)).Length);
        }

        await migrator.MigrateAsync("ConnectionMonitor", TestContext.Current.CancellationToken);
        Assert.Equal(["NewDevice", "NewDevice"], await db.Database.SqlQuery<string>($"""SELECT "Type" AS "Value" FROM "Alerts" """).ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(4, await db.Database.SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM "Devices" """).SingleAsync(TestContext.Current.CancellationToken));
    }

    private Task<JsonNode> RouterAsync() => _app.GetAsync("/router");

    private async Task<string> NetworkIdAsync() => (string)(await _app.GetAsync("/overview"))["network"]!["id"]!;

    private Task<HttpResponseMessage> AcceptAsync(string macAddress) => _app.Web.PostAsJsonAsync("/api/v1/router/accept", new { macAddress });

    private Task<HttpResponseMessage> JoinAsync(string networkId) => _app.Web.PostAsJsonAsync("/api/v1/router/join", new { networkId });

    private async Task EditAsync(string mac, string friendlyName, string? note = null, params string[] tags) =>
        (await _app.Web.PatchAsJsonAsync($"/api/v1/devices/{(await _app.GetDeviceAsync(mac))["id"]}", new { friendlyName, note, tags })).EnsureSuccessStatusCode();

    private async Task SendSampleAsync() => Assert.Equal(HttpStatusCode.NoContent, (await _app.Agent.PostAsJsonAsync("/api/v1/agents/connection", new
    {
        agentId = _app.AgentId, samples = new[] { new { measuredAt = _app.Clock.GetUtcNow(), gatewaySeen = true, gatewayMs = 1, internetMs = 2, dnsMs = 3 } },
    })).StatusCode);

    private Task<string[]> AlertsAsync() => AlertsAsync(_app);

    private static async Task<string[]> AlertsAsync(NethraApp app) =>
        [.. (await app.GetAsync("/alerts")).AsArray().Select(a => $"{a!["type"]} {a["detail"]}".Trim())];

    private Task InspectAsync(string mac, params int[] ports) => InspectAsync(_app, mac, ports);

    private static async Task InspectAsync(NethraApp app, string mac, params int[] ports)
    {
        app.Clock.Advance(1);
        var scanId = await StartInspectionAsync(app, mac);
        Assert.Equal(HttpStatusCode.NoContent, (await app.SubmitServicesAsync(scanId, 1, mac, ports)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.CompleteAsync(scanId, 1)).StatusCode);
    }

    private Task<Guid> StartInspectionAsync(string mac) => StartInspectionAsync(_app, mac);

    private static async Task<Guid> StartInspectionAsync(NethraApp app, string mac)
    {
        var id = (await app.GetDeviceAsync(mac))["id"];
        Assert.Equal(HttpStatusCode.Created, (await app.Web.PostAsync($"/api/v1/devices/{id}/services/inspect", null)).StatusCode);
        return (await NethraApp.ReadAsync(await app.ClaimAsync()))["scanId"]!.GetValue<Guid>();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(_app.ConnectionString).Options);
        await db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
    }
}
