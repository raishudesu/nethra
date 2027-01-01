using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Nethra.Api.Features.Monitoring;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

/// <summary>Scheduled speed tests, notes and tags, and the deletion of old history.</summary>
public sealed class SmallAdditionsTests(PostgresFixture postgres) : IAsyncLifetime
{
    private const int Hour = 3600;

    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Speed_tests_are_not_scheduled_by_default()
    {
        for (var day = 0; day < 3; day++)
        {
            Assert.Equal(["Full"], await RunDueScansAsync());
            _app.Clock.Advance(24 * Hour);
        }
    }

    [Fact]
    public async Task A_speed_test_is_scheduled_once_for_each_interval()
    {
        await ChangeSettingsAsync("speedTestHours", 24);
        Assert.Equal(["Full", "SpeedTest"], await RunDueScansAsync());
        Assert.Equal("Scheduled", (string?)(await _app.GetAsync("/speed-tests"))[0]!["trigger"]);
        _app.Clock.Advance(23 * Hour);
        Assert.Equal(["Full"], await RunDueScansAsync());
        _app.Clock.Advance(Hour);
        Assert.Equal(["Full", "SpeedTest"], await RunDueScansAsync());

        // Nothing starts while the PC sleeps, and only one test makes up for the days.
        _app.Clock.Advance(72 * Hour);
        await _app.RunMonitorAsync();
        Assert.Null((await _app.GetAsync("/overview"))["activeScan"]);
        Assert.Equal(["Full", "SpeedTest"], await RunDueScansAsync());
    }

    [Fact]
    public async Task A_failed_speed_test_waits_for_the_next_interval()
    {
        await ChangeSettingsAsync("speedTestHours", 6);
        Assert.Equal(["Full", "SpeedTest", "SpeedTest", "SpeedTest"], await RunDueScansAsync(speedWorks: false));
        _app.Clock.Advance(5 * Hour);
        Assert.Equal(["Full"], await RunDueScansAsync());
        _app.Clock.Advance(Hour);
        Assert.Equal(["Full", "SpeedTest"], await RunDueScansAsync());
    }

    [Fact]
    public async Task A_manual_speed_test_is_always_possible_and_puts_off_the_next_scheduled_one()
    {
        await ChangeSettingsAsync("speedTestHours", 6);
        await RunDueScansAsync();
        _app.Clock.Advance(5 * Hour);
        Assert.Equal(HttpStatusCode.Created, (await _app.Web.PostAsync("/api/v1/speed-tests", null)).StatusCode);
        Assert.Equal(["SpeedTest", "Full"], await RunDueScansAsync());
        Assert.Equal(["Manual", "Scheduled"], (await _app.GetAsync("/speed-tests")).AsArray().Select(t => (string)t!["trigger"]!));
        _app.Clock.Advance(5 * Hour);
        Assert.Equal(["Full"], await RunDueScansAsync());
    }

    [Theory]
    [InlineData("speedTestHours", 1)]
    [InlineData("speedTestHours", -6)]
    [InlineData("historyDays", 30)]
    [InlineData("historyDays", -1)]
    public async Task Only_the_offered_intervals_are_accepted(string name, int value)
    {
        var settings = (await _app.GetAsync("/settings")).AsObject();
        settings[name] = value;
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
        // A dashboard that is older than the API must not turn anything off by leaving it out.
        settings.Remove(name);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
    }

    [Fact]
    public async Task A_device_has_a_note_and_tags()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        var device = await EditAsync(new { note = " Line 1\nLine 2 <b> ", tags = new[] { " Work ", "work", "", "Upstairs" } });
        Assert.Equal("Line 1\nLine 2 <b>", (string?)device["note"]);
        Assert.Equal("""["Work","Upstairs"]""", device["tags"]!.ToJsonString());

        Assert.Equal("TV", (string?)(await EditAsync(new { friendlyName = "TV" }))["friendlyName"]);
        var listed = (await _app.GetAsync("/devices"))[0]!;
        Assert.Equal("Line 1\nLine 2 <b>", (string?)listed["note"]);
        Assert.Equal(2, listed["tags"]!.AsArray().Count);

        var cleared = await EditAsync(new { note = " ", tags = (string[]?)null });
        Assert.Null(cleared["note"]);
        Assert.Empty(cleared["tags"]!.AsArray());

        await EditAsync(new { note = new string('n', 1000), tags = Enumerable.Range(10, 10).Select(i => new string('t', 28) + i) });
        foreach (var body in new object[]
            {
                new { note = new string('n', 1001) }, new { tags = Enumerable.Range(0, 11).Select(i => $"t{i}") }, new { tags = new[] { new string('t', 31) } },
                new { tags = new[] { "a,b" } }, new { tags = new[] { "a\nb" } },
            })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PatchAsync(body)).StatusCode);
        }
        Assert.Equal(10, (await _app.GetDeviceAsync(NethraApp.Laptop))["tags"]!.AsArray().Count);
    }

    [Fact]
    public async Task Cleanup_deletes_old_scans_and_events_and_nothing_else()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync();
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync();
        await _app.Web.PostAsync("/api/v1/speed-tests", null);
        await RunScanAsync(speedWorks: true);
        await _app.ScanAsync();
        await _app.CreateScanAsync();
        // Everything but the last finished scan is old, also the one that still waits.
        await ExecuteAsync("""
            UPDATE "Scans" SET "CreatedAt" = "CreatedAt" - interval '100 days' WHERE "Id" <> (SELECT "Id" FROM "Scans" WHERE "Status" = 'Completed' ORDER BY "CreatedAt" DESC LIMIT 1);
            UPDATE "DeviceEvents" SET "OccurredAt" = "OccurredAt" - interval '100 days';
            """);
        var alerts = (await _app.GetAsync("/alerts")).ToJsonString();
        var device = (await _app.GetDeviceAsync(NethraApp.Laptop)).ToJsonString();

        // 365 days, then everything, then 90 days.
        await CleanUpAsync();
        Assert.Equal(11, await CountAsync("Scans"));
        await ChangeSettingsAsync("historyDays", 0);
        await CleanUpAsync();
        Assert.Equal(11, await CountAsync("Scans"));
        Assert.Equal(4, await CountAsync("DeviceEvents"));
        await ChangeSettingsAsync("historyDays", 90);
        await CleanUpAsync();

        Assert.Equal(["Full Pending", "Full Completed", "SpeedTest Completed"],
            (await _app.GetAsync("/scans")).AsArray().OrderBy(s => (string)s!["status"]! == "Completed").ThenBy(s => (string)s!["scanType"]!)
                .Select(s => $"{s!["scanType"]} {s["status"]}"));
        Assert.Single((await _app.GetAsync("/speed-tests")).AsArray());
        // The first of the two times that it went offline is gone.
        Assert.Equal(["Offline", "Online", "Discovered 192.168.1.4"], await _app.GetHistoryAsync(NethraApp.Laptop));
        Assert.Equal(device, (await _app.GetDeviceAsync(NethraApp.Laptop)).ToJsonString());
        Assert.Equal(alerts, (await _app.GetAsync("/alerts")).ToJsonString());
    }

    [Fact]
    public async Task Cleanup_does_not_give_an_early_alert_for_a_trusted_device_that_is_away()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await _app.Web.PutAsJsonAsync($"/api/v1/devices/{(await _app.GetDeviceAsync(NethraApp.Laptop))["id"]}/trust", new { trustStatus = "Trusted" });
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync();
        await ExecuteAsync("""UPDATE "DeviceEvents" SET "OccurredAt" = "OccurredAt" - interval '100 days'; UPDATE "Devices" SET "LastSeenAt" = "LastSeenAt" - interval '100 days';""");
        await ChangeSettingsAsync("historyDays", 90);
        await ChangeSettingsAsync("goneAfterHours", 8760);
        await CleanUpAsync();
        await _app.ScanAsync();
        Assert.Empty((await _app.GetAsync("/alerts")).AsArray());

        await ChangeSettingsAsync("goneAfterHours", 24 * 99);
        await _app.ScanAsync();
        Assert.Equal("DeviceGone", (string?)(await _app.GetAsync("/alerts")).AsArray().Single()!["type"]);
    }

    [Fact]
    public async Task Cleanup_works_in_batches_and_goes_on_in_the_next_run()
    {
        for (var i = 0; i < 5; i++)
            await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await ExecuteAsync("""UPDATE "Scans" SET "CreatedAt" = "CreatedAt" - interval '400 days'""");
        _app.Services.GetRequiredService<NetworkMonitor>().CleanupBatch = 2;
        var left = new List<long>();
        for (var i = 0; i < 4; i++)
        {
            await _app.RunMonitorAsync();
            left.Add(await CountAsync("Scans"));
        }
        Assert.Equal([3, 1, 0, 0], left);
    }

    [Fact]
    public async Task Upgrade_keeps_everything_and_can_be_undone()
    {
        var connectionString = postgres.NewDatabase();
        await using var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(connectionString).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("SecurityChecks", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Settings" ("Id", "QuickScanSeconds", "FullScanSeconds", "OfflineThreshold", "GoneAfterHours", "ServiceInspectionEnabled", "ConnectionMonitorEnabled")
                VALUES (1, 90, 600, 5, 48, TRUE, FALSE);
            INSERT INTO "Networks" ("Id", "Name", "Subnet", "GatewayIp", "GatewayMac", "IsActive")
                VALUES ('00000000-0000-0000-0000-000000000001', 'Wi-Fi', '192.168.1.0/24', '192.168.1.1', '00:00:03:00:00:01', TRUE);
            INSERT INTO "Devices" ("Id", "NetworkId", "MacAddress", "IpAddress", "FriendlyName", "Status", "TrustStatus", "FirstSeenAt", "LastSeenAt", "LastSeenScanId",
                "LastDiscoverySources", "MissedCycles", "CurrentIpMisses", "AdvertisedServices", "OpenTcpPorts")
                VALUES ('00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000001', 'B8:27:EB:00:00:01', '192.168.1.4', 'Mine', 'Online',
                    'Trusted', now(), now(), '00000000-0000-0000-0000-000000000003', ARRAY[0], 0, 0, ARRAY[]::text[], ARRAY[]::int[]);
            INSERT INTO "Scans" ("Id", "NetworkId", "ScanType", "Trigger", "Status", "CreatedAt", "Attempts")
                SELECT gen_random_uuid(), '00000000-0000-0000-0000-000000000001', 'Quick', 'Scheduled', 'Completed', now() - d * interval '1 day', 1 FROM generate_series(1, 360, 60) d;
            """, TestContext.Current.CancellationToken);

        await using (var app = new NethraApp(connectionString))
        {
            Assert.Equal(
                """{"quickScanSeconds":90,"fullScanSeconds":600,"offlineThreshold":5,"goneAfterHours":48,"serviceInspectionEnabled":true,"connectionMonitorEnabled":false,"speedTestHours":0,"historyDays":365}""",
                (await app.GetAsync("/settings")).ToJsonString());
            await app.RunMonitorAsync();
            Assert.Equal(6, (await app.GetAsync("/scans")).AsArray().Count);
            var device = await app.GetDeviceAsync(NethraApp.Laptop);
            Assert.Equal("Mine", (string?)device["friendlyName"]);
            Assert.Null(device["note"]);
            Assert.Empty(device["tags"]!.AsArray());
        }

        await migrator.MigrateAsync("SecurityChecks", TestContext.Current.CancellationToken);
        Assert.Equal("Mine", await db.Database.SqlQuery<string>($"""SELECT "FriendlyName" AS "Value" FROM "Devices" """).SingleAsync(TestContext.Current.CancellationToken));
    }

    private async Task ChangeSettingsAsync(string name, int value)
    {
        var settings = (await _app.GetAsync("/settings")).AsObject();
        settings[name] = value;
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
    }

    /// <summary>Runs the monitor and the agent until nothing is due, and returns the type of each attempt.</summary>
    private async Task<List<string>> RunDueScansAsync(bool speedWorks = true)
    {
        var types = new List<string>();
        while (true)
        {
            await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId });
            await _app.RunMonitorAsync();
            if (await RunScanAsync(speedWorks) is not { } type)
                return types;
            types.Add(type);
            Assert.True(types.Count < 10);
        }
    }

    private async Task<string?> RunScanAsync(bool speedWorks)
    {
        var response = await _app.ClaimAsync();
        if (response.StatusCode == HttpStatusCode.NoContent)
            return null;
        var job = await NethraApp.ReadAsync(response);
        var (scanId, attempt, type) = ((Guid)job["scanId"]!, (int)job["attempt"]!, (string)job["scanType"]!);
        if (type != "SpeedTest")
            await _app.SubmitAsync(scanId, attempt, (NethraApp.Laptop, "192.168.1.4"));
        else if (speedWorks)
        {
            await _app.Agent.PostAsJsonAsync($"/api/v1/agents/jobs/{scanId}/speed", new
            {
                agentId = _app.AgentId, attempt, observedAt = _app.Clock.GetUtcNow(), downloadMbps = 90, uploadMbps = 20, latencyMs = 12,
            });
        }
        await _app.CompleteAsync(scanId, attempt, succeeded: type != "SpeedTest" || speedWorks);
        return type;
    }

    private async Task<HttpResponseMessage> PatchAsync(object body) =>
        await _app.Web.PatchAsJsonAsync($"/api/v1/devices/{(await _app.GetDeviceAsync(NethraApp.Laptop))["id"]}", body);

    private async Task<JsonNode> EditAsync(object body)
    {
        var response = await PatchAsync(body);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await NethraApp.ReadAsync(response);
    }

    /// <summary>The cleanup runs once an hour.</summary>
    private async Task CleanUpAsync()
    {
        _app.Clock.Advance(Hour);
        await _app.RunMonitorAsync();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<NethraDbContext>().Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
    }

    private async Task<long> CountAsync(string table)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NethraDbContext>();
        return table == "Scans" ? await db.Scans.LongCountAsync(TestContext.Current.CancellationToken) : await db.DeviceEvents.LongCountAsync(TestContext.Current.CancellationToken);
    }
}
