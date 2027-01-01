using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Nethra.Tests;

public sealed class SettingsAndActivityTests(PostgresFixture postgres) : IAsyncLifetime
{
    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task Settings_start_with_the_environment_and_then_belong_to_the_dashboard()
    {
        var connectionString = postgres.NewDatabase();
        await using (var first = new NethraApp(connectionString) { Settings = { ["Nethra:QuickScanSeconds"] = "90" } })
        {
            Assert.Equal(
                """{"quickScanSeconds":90,"fullScanSeconds":300,"offlineThreshold":3,"goneAfterHours":24,"serviceInspectionEnabled":false,"connectionMonitorEnabled":true,"speedTestHours":0,"historyDays":365}""",
                (await first.GetAsync("/settings")).ToJsonString());
            Assert.Equal(HttpStatusCode.OK, (await PutAsync(first, 120, 600, 5, true)).StatusCode);
        }

        await using var second = new NethraApp(connectionString);
        Assert.Equal(
            """{"quickScanSeconds":120,"fullScanSeconds":600,"offlineThreshold":5,"goneAfterHours":24,"serviceInspectionEnabled":true,"connectionMonitorEnabled":true,"speedTestHours":0,"historyDays":365}""",
            (await second.GetAsync("/settings")).ToJsonString());
        Assert.True((bool)(await second.GetAsync("/overview"))["serviceInspectionEnabled"]!);
    }

    [Theory]
    [InlineData(9, 300, 3)]
    [InlineData(60, 86401, 3)]
    [InlineData(60, 300, 0)]
    public async Task Invalid_settings_are_rejected(int quick, int full, int threshold)
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(_app, quick, full, threshold, true)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PutAsJsonAsync("/api/v1/settings", new { quickScanSeconds = 60 })).StatusCode);
        Assert.False((bool)(await _app.GetAsync("/settings"))["serviceInspectionEnabled"]!);
    }

    [Fact]
    public async Task The_offline_threshold_and_the_intervals_are_used()
    {
        await PutAsync(_app, 200, 3600, 1, false);
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await _app.ScanAsync();
        Assert.Equal("Offline", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);

        _app.Clock.Advance(199);
        await HeartbeatAndMonitorAsync();
        Assert.Null((await _app.GetAsync("/overview"))["activeScan"]);
        _app.Clock.Advance(1);
        await HeartbeatAndMonitorAsync();
        Assert.Equal("Quick", (string?)(await _app.GetAsync("/overview"))["activeScan"]!["scanType"]);
    }

    [Fact]
    public async Task Activity_counts_devices_per_hour_and_scans_that_missed_a_device()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        // In the middle of an hour, so that the scans below share one.
        var now = _app.Clock.GetUtcNow();
        _app.Clock.Advance(7200 + 600 - now.Minute * 60 - now.Second);
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"), (NethraApp.Phone, "192.168.1.5"));
        await _app.ScanAsync((NethraApp.Phone, "192.168.1.5"));
        await _app.ScanAsync();

        // A failed attempt with stored results must not count, and the next attempt must be able to store its own.
        var retried = await _app.StartScanAsync();
        await _app.SubmitAsync(retried, 1, (NethraApp.Laptop, "192.168.1.4"));
        await _app.CompleteAsync(retried, 1, succeeded: false);
        await _app.ClaimAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _app.SubmitAsync(retried, 2, (NethraApp.Phone, "192.168.1.5"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(retried, 2)).StatusCode);

        var network = (await _app.GetAsync("/activity")).AsArray();
        Assert.Equal(24, network.Count);
        Assert.Equal((4, 2), Hour(network[23]!, "devices"));
        Assert.Equal((0, 0), Hour(network[22]!, "devices"));
        Assert.Equal((1, 1), Hour(network.Last(h => (int)h!["scans"]! == 1)!, "devices"));

        var laptop = (await _app.GetAsync($"/devices/{(await _app.GetDeviceAsync(NethraApp.Laptop))["id"]}/activity")).AsArray();
        Assert.Equal(168, laptop.Count);
        Assert.Equal((4, 1), Hour(laptop[167]!, "seen"));
        // The first scan is older than the phone.
        var phone = (await _app.GetAsync($"/devices/{(await _app.GetDeviceAsync(NethraApp.Phone))["id"]}/activity")).AsArray();
        Assert.Equal((4, 3), Hour(phone[167]!, "seen"));
        Assert.Equal(4, phone.Sum(h => (int)h!["scans"]!));
        Assert.Equal(HttpStatusCode.NotFound, (await _app.Web.GetAsync($"/api/v1/devices/{Guid.NewGuid()}/activity")).StatusCode);
    }

    [Fact]
    public async Task Old_observations_are_deleted()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await _app.RunMonitorAsync();
        Assert.Equal(1, await CountObservationsAsync());
        _app.Clock.Advance(31 * 86400);
        await _app.RunMonitorAsync();
        Assert.Equal(0, await CountObservationsAsync());
    }

    [Fact]
    public async Task A_full_scan_can_leave_sources_out()
    {
        async Task<JsonNode> JobAsync(object body)
        {
            var created = await _app.Web.PostAsJsonAsync("/api/v1/scans", body);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var job = await NethraApp.ReadAsync(await _app.ClaimAsync());
            await _app.Web.PostAsync($"/api/v1/scans/{job["scanId"]}/cancel", null);
            return job;
        }

        Assert.Null((await JobAsync(new { scanType = "Full", sources = new[] { "Ssdp", "Icmp", "Mdns" } }))["sources"]);
        Assert.Equal("""["Arp"]""", (await JobAsync(new { scanType = "Full", sources = Array.Empty<string>() }))["sources"]!.ToJsonString());
        _app.Clock.Advance(301);
        Assert.Equal(
            """["Arp","Mdns"]""", (await JobAsync(new { scanType = "Full", sources = new[] { "Mdns", "Mdns" } }))["sources"]!.ToJsonString());

        foreach (var body in new object[]
            { new { scanType = "Quick", sources = new[] { "Mdns" } }, new { scanType = "Full", sources = new[] { "Dns" } }, new { scanType = "SpeedTest" } })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PostAsJsonAsync("/api/v1/scans", body)).StatusCode);
        }

        // A partial scan does not put off the next complete one.
        await HeartbeatAndMonitorAsync();
        var scheduled = (await _app.GetAsync("/overview"))["activeScan"]!;
        Assert.Equal("Full", (string?)scheduled["scanType"]);
        Assert.Null(scheduled["sources"]);
    }

    [Fact]
    public async Task Speed_is_measured_by_the_agent_and_changes_nothing_else()
    {
        await _app.ScanAsync((NethraApp.Laptop, "192.168.1.4"));
        await PutAsync(_app, 60, 300, 1, false);

        Assert.Equal(HttpStatusCode.Created, (await _app.Web.PostAsync("/api/v1/speed-tests", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.Web.PostAsync("/api/v1/speed-tests", null)).StatusCode);
        var job = await NethraApp.ReadAsync(await _app.ClaimAsync());
        Assert.Equal("SpeedTest", (string?)job["scanType"]);
        var scanId = job["scanId"]!.GetValue<Guid>();

        Assert.Equal(HttpStatusCode.Conflict, (await _app.SubmitAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _app.CompleteAsync(scanId, 1)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SubmitSpeedAsync(scanId, 1, -1)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SubmitSpeedAsync(scanId, 1, 10)).StatusCode);
        await _app.CompleteAsync(scanId, 1, succeeded: false);
        await _app.ClaimAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await SubmitSpeedAsync(scanId, 2, 93.5)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _app.CompleteAsync(scanId, 2)).StatusCode);

        var result = (await _app.GetAsync("/speed-tests")).AsArray().Single()!;
        Assert.Equal(93.5, (double)result["downloadMbps"]!);
        Assert.Equal("Online", (string?)(await _app.GetDeviceAsync(NethraApp.Laptop))["status"]);
        Assert.Equal(1, (await _app.GetAsync("/activity")).AsArray().Sum(h => (int)h!["scans"]!));

        var full = await _app.StartScanAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await SubmitSpeedAsync(full, 1, 10)).StatusCode);
    }

    private static (int Scans, int Count) Hour(JsonNode hour, string count) => ((int)hour["scans"]!, (int)hour[count]!);

    private static Task<HttpResponseMessage> PutAsync(NethraApp app, int quick, int full, int threshold, bool inspection) =>
        app.Web.PutAsJsonAsync("/api/v1/settings", new
        {
            quickScanSeconds = quick, fullScanSeconds = full, offlineThreshold = threshold, goneAfterHours = 24, serviceInspectionEnabled = inspection,
            connectionMonitorEnabled = true, speedTestHours = 0, historyDays = 365,
        });

    private Task<HttpResponseMessage> SubmitSpeedAsync(Guid scanId, int attempt, double download) =>
        _app.Agent.PostAsJsonAsync($"/api/v1/agents/jobs/{scanId}/speed", new
        {
            agentId = _app.AgentId, attempt, observedAt = _app.Clock.GetUtcNow(), downloadMbps = download, uploadMbps = 20, latencyMs = 12,
        });

    private async Task HeartbeatAndMonitorAsync()
    {
        await _app.Agent.PostAsJsonAsync("/api/v1/agents/heartbeat", new { agentId = _app.AgentId });
        await _app.RunMonitorAsync();
    }

    private async Task<long> CountObservationsAsync()
    {
        await using var connection = new Npgsql.NpgsqlConnection(_app.ConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new Npgsql.NpgsqlCommand("""SELECT count(*) FROM "DeviceObservations" """, connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
