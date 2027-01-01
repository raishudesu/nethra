using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Nethra.Domain;
using Nethra.Domain.Entities;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

public sealed class OutageTests
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("....", "")]
    [InlineData("xx.xx.", "")] // too short
    [InlineData("xxx", "Internet 0-")]
    [InlineData(".xxx.", "Internet 1-4")]
    [InlineData("ddd..", "Dns 0-3")]
    [InlineData("dddxd.", "Dns 0-5")] // one lost ping does not change the kind
    [InlineData("dddxrx.", "Internet 0-6")] // the worst one that lasts counts
    [InlineData("drrr.", "Router 0-4")]
    [InlineData("xx     x.", "")] // a long time without samples is not known
    [InlineData("xxx     .", "Internet 0-2")]
    [InlineData("xxx     xxx.", "Internet 0-2, Internet 8-11")]
    [InlineData("xx xx.", "Internet 0-5")] // one missing sample, as during a speed test
    public void Outages_are_found_in_any_batch_size(string pattern, string expected)
    {
        var samples = pattern.Select((c, i) => (c, i)).Where(x => x.c != ' ').Select(x => Sample(x.c, x.i)).ToList();
        for (var size = 1; size <= samples.Count; size++)
        {
            var outages = new List<Outage>();
            for (var i = 0; i < samples.Count; i += size)
            {
                outages.AddRange(Outage.Track(
                    outages.SingleOrDefault(o => o.EndedAt is null), samples.Take(i).TakeLast(2), samples.Skip(i).Take(size)));
            }

            Assert.Equal(expected, string.Join(", ", outages.Select(o => $"{o.Kind} {Index(o.StartedAt)}-{(o.EndedAt is { } end ? Index(end) : "")}")));
        }
    }

    [Fact]
    public void An_outage_without_new_samples_does_not_go_on()
    {
        var outage = Outage.Track(null, [], "xxx".Select(Sample)).Single();
        Assert.Null(outage.GetEnd(outage.LastFailedAt.AddSeconds(30)));
        Assert.Equal(outage.LastFailedAt, outage.GetEnd(outage.LastFailedAt.AddMinutes(3)));
    }

    private static int Index(DateTimeOffset at) => (int)((at - Start).TotalSeconds / 30);

    private static ConnectionSample Sample(char c, int index) => new()
    {
        MeasuredAt = Start.AddSeconds(30 * index),
        InternetMs = c is '.' or 'd' ? 10 : null,
        DnsMs = c == '.' ? 10 : null,
        GatewaySeen = c != 'r',
    };
}

public sealed class ConnectionTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Samples_become_hours_and_a_repeat_changes_nothing()
    {
        Assert.Null((await _app.GetAsync("/connection"))["latest"]);
        // Early in an hour, so that all samples share one.
        var now = _app.Clock.GetUtcNow();
        _app.Clock.Advance(3600 + 600 - now.Minute * 60 - now.Second);
        object[] samples = [Sample(90, 2, 10, 20), Sample(60, 4, 30, 20), Sample(30, null, 20, 60), Sample(0, 3, null, null)];
        for (var i = 0; i < 2; i++)
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(samples)).StatusCode);

        var connection = await _app.GetAsync("/connection");
        Assert.True((bool)connection["enabled"]!);
        var hours = connection["hours"]!.AsArray();
        Assert.Equal(24, hours.Count);
        var hour = hours[23]!.AsObject();
        hour.Remove("start");
        Assert.Equal(
            """{"samples":4,"gatewayMs":3,"gatewayLost":1,"internetMs":20,"internetLost":1,"dnsMs":20,"dnsLost":1}""", hour.ToJsonString());
        Assert.Equal(0, (int)hours[22]!["samples"]!);
        Assert.Null(hours[22]!["internetMs"]);
        Assert.Equal("Internet", (string?)connection["latest"]!["failure"]);
        Assert.Empty(connection["outages"]!.AsArray());

        _app.Clock.Advance(121);
        Assert.Null((await _app.GetAsync("/connection"))["latest"]);
    }

    [Fact]
    public async Task An_outage_gives_one_alert_without_a_device()
    {
        var (connection, changes) = await _app.ConnectHubAsync();
        await using var _ = connection;
        for (var i = 0; i < 2; i++)
            await TickAsync(3, null, null);
        Assert.Empty(await AlertsAsync());
        for (var i = 0; i < 3; i++)
            await TickAsync(3, null, null);

        var alert = Assert.Single(await AlertsAsync())!;
        Assert.Equal("InternetDown", (string?)alert["type"]);
        Assert.Null(alert["deviceId"]);
        Assert.Null(alert["deviceName"]);
        Assert.Null(alert["ipAddress"]);
        Assert.True(await changes.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        var outage = Assert.Single((await _app.GetAsync("/connection"))["outages"]!.AsArray())!;
        Assert.Equal("Internet", (string?)outage["kind"]);
        Assert.Null(outage["endedAt"]);

        await TickAsync(3, 10, 10);
        outage = Assert.Single((await _app.GetAsync("/connection"))["outages"]!.AsArray())!;
        Assert.Equal(150, (outage["endedAt"]!.GetValue<DateTimeOffset>() - outage["startedAt"]!.GetValue<DateTimeOffset>()).TotalSeconds);

        await _app.Web.PostAsJsonAsync("/api/v1/alerts/read", new { until = alert["createdAt"] });
        Assert.NotNull((await AlertsAsync())[0]!["readAt"]);

        // Alerts and samples belong to one network.
        await _app.RegisterAsync("192.168.7.0/24", "192.168.7.1", "00:00:03:00:00:99");
        Assert.Empty(await AlertsAsync());
        Assert.Empty((await _app.GetAsync("/connection"))["outages"]!.AsArray());
    }

    [Fact]
    public async Task Dns_alone_gives_no_alert_until_the_internet_fails_too()
    {
        for (var i = 0; i < 4; i++)
            await TickAsync(3, 10, null);
        Assert.Equal("Dns", (string?)(await _app.GetAsync("/connection"))["outages"]![0]!["kind"]);
        Assert.Empty(await AlertsAsync());

        for (var i = 0; i < 2; i++)
            await TickAsync(null, null, null);
        Assert.Empty(await AlertsAsync());
        await TickAsync(null, null, null);
        Assert.Equal("Router", (string?)(await _app.GetAsync("/connection"))["outages"]!.AsArray().Single()!["kind"]);
        Assert.Single(await AlertsAsync());
    }

    [Fact]
    public async Task A_past_outage_that_arrives_late_is_stored_without_an_alert()
    {
        var samples = Enumerable.Range(0, 20).Select(i => Sample(3600 - 30 * i, 3, i < 15 ? null : 10, 10)).ToArray();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(samples)).StatusCode);

        var outage = Assert.Single((await _app.GetAsync("/connection"))["outages"]!.AsArray())!;
        Assert.NotNull(outage["endedAt"]);
        Assert.Empty(await AlertsAsync());
    }

    [Fact]
    public async Task Invalid_samples_are_rejected_and_times_far_off_are_ignored()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync([Sample(0, -1, 10, 10)])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync([Sample(0, 1, 60_001, 10)])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync([null!])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync([.. Enumerable.Range(0, 501).Select(i => Sample(i, 1, 1, 1))])).StatusCode);
        Assert.Equal(
            HttpStatusCode.NotFound,
            (await _app.Agent.PostAsJsonAsync("/api/v1/agents/connection", new { agentId = Guid.NewGuid(), samples = new[] { Sample(0, 1, 1, 1) } })).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync([Sample(-7200, 1, 1, 1), Sample(2 * 86400, 1, 1, 1)])).StatusCode);
        Assert.Equal(0, await CountAsync("ConnectionSamples"));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync([])).StatusCode);
    }

    [Fact]
    public async Task Old_samples_and_outages_are_deleted()
    {
        for (var i = 0; i < 3; i++)
            await TickAsync(3, null, null);
        await _app.RunMonitorAsync();
        Assert.Equal((3, 1), (await CountAsync("ConnectionSamples"), await CountAsync("Outages")));
        _app.Clock.Advance(31 * 86400);
        await _app.RunMonitorAsync();
        Assert.Equal((0, 0), (await CountAsync("ConnectionSamples"), await CountAsync("Outages")));
    }

    [Fact]
    public async Task The_agent_hears_about_the_setting_in_its_heartbeat()
    {
        async Task<bool> HeartbeatAsync()
        {
            var response = await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId });
            return (bool)(await NethraApp.ReadAsync(response))["monitorConnection"]!;
        }

        Assert.True(await HeartbeatAsync());
        var settings = await _app.GetAsync("/settings");
        settings["connectionMonitorEnabled"] = false;
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
        Assert.False(await HeartbeatAsync());
        Assert.False((bool)(await _app.GetAsync("/connection"))["enabled"]!);
    }

    [Fact]
    public async Task Upgrade_keeps_alerts_and_turns_the_monitor_on()
    {
        var connectionString = postgres.NewDatabase();
        await using (var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(connectionString).Options))
        {
            await db.GetService<IMigrator>().MigrateAsync("Alerts");
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Networks" VALUES ('00000000-0000-0000-0000-000000000001', 'Wi-Fi', '192.168.1.0/24', '192.168.1.1', NULL, TRUE);
                INSERT INTO "Devices" ("Id", "NetworkId", "MacAddress", "IpAddress", "FriendlyName", "Status", "TrustStatus", "FirstSeenAt",
                    "LastSeenAt", "LastSeenScanId", "LastDiscoverySources", "MissedCycles", "CurrentIpMisses", "AdvertisedServices", "OpenTcpPorts")
                VALUES ('00000000-0000-0000-0000-000000000002', '00000000-0000-0000-0000-000000000001', '00:4B:12:00:00:01', '192.168.1.7',
                    'Lamp', 'Online', 'Trusted', now(), now(), '00000000-0000-0000-0000-000000000003', ARRAY[0], 0, 0, ARRAY[]::text[], ARRAY[]::int[]);
                INSERT INTO "Alerts" ("Id", "DeviceId", "Type", "CreatedAt")
                VALUES ('00000000-0000-0000-0000-000000000004', '00000000-0000-0000-0000-000000000002', 'NewDevice', now());
                INSERT INTO "Settings" ("Id", "QuickScanSeconds", "FullScanSeconds", "OfflineThreshold", "ServiceInspectionEnabled", "GoneAfterHours")
                VALUES (1, 60, 300, 3, FALSE, 24);
                """);
        }

        await using var app = new NethraApp(connectionString);
        Assert.Equal("Lamp", (string?)(await app.GetAsync("/alerts")).AsArray().Single()!["deviceName"]);
        Assert.True((bool)(await app.GetAsync("/settings"))["connectionMonitorEnabled"]!);
    }

    private async Task<JsonArray> AlertsAsync() => (await _app.GetAsync("/alerts")).AsArray();

    private async Task TickAsync(double? gateway, double? internet, double? dns)
    {
        _app.Clock.Advance(30);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync([Sample(0, gateway, internet, dns)])).StatusCode);
    }

    private object Sample(int secondsAgo, double? gateway, double? internet, double? dns) => new
    {
        measuredAt = _app.Clock.GetUtcNow().AddSeconds(-secondsAgo), gatewaySeen = gateway is not null,
        gatewayMs = gateway, internetMs = internet, dnsMs = dns,
    };

    private Task<HttpResponseMessage> SendAsync(object[] samples) =>
        _app.Agent.PostAsJsonAsync("/api/v1/agents/connection", new { agentId = _app.AgentId, samples });

    private async Task<long> CountAsync(string table)
    {
        await using var connection = new Npgsql.NpgsqlConnection(_app.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand($"SELECT count(*) FROM \"{table}\"", connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
