using System.Net;
using System.Net.Http.Json;

namespace Nethra.Tests;

public sealed class AlertTests(PostgresFixture postgres) : IAsyncLifetime
{
    private static readonly (string, string) Laptop = (NethraApp.Laptop, "192.168.1.4");
    private static readonly (string, string) Phone = (NethraApp.Phone, "192.168.1.5");

    private readonly NethraApp _app = new(postgres.NewDatabase());

    public async ValueTask InitializeAsync() => await _app.RegisterAsync();

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    [Fact]
    public async Task A_new_device_gives_one_alert_but_the_first_scan_gives_none()
    {
        await _app.ScanAsync(Laptop);
        Assert.Empty(await AlertsAsync());

        await _app.ScanAsync(Laptop, Phone);
        await _app.ScanAsync(Laptop, Phone);
        Assert.Equal([$"NewDevice {NethraApp.Phone}"], await AlertsAsync());
    }

    [Fact]
    public async Task An_untrusted_device_gives_an_alert_each_time_it_comes_back()
    {
        await _app.ScanAsync(Laptop, Phone);
        await TrustAsync(NethraApp.Phone, "Untrusted");
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync(Laptop);
        Assert.Empty(await AlertsAsync());

        await _app.ScanAsync(Laptop, Phone);
        await _app.ScanAsync(Laptop, Phone);
        Assert.Equal([$"UntrustedOnline {NethraApp.Phone}"], await AlertsAsync());
    }

    [Fact]
    public async Task A_trusted_device_that_stays_away_gives_one_alert_for_each_absence()
    {
        await _app.ScanAsync(Laptop, Phone);
        await TrustAsync(NethraApp.Laptop, "Trusted");

        // This PC was off for two days. That alone does not make a device gone.
        _app.Clock.Advance(2 * 86400);
        for (var i = 0; i < 4; i++)
            await _app.ScanAsync();
        Assert.Empty(await AlertsAsync());

        _app.Clock.Advance(86400);
        await _app.ScanAsync();
        await _app.ScanAsync();
        Assert.Equal([$"DeviceGone {NethraApp.Laptop}"], await AlertsAsync());

        await _app.ScanAsync(Laptop);
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync();
        _app.Clock.Advance(86400);
        await _app.ScanAsync(Laptop);
        Assert.Single(await AlertsAsync());
    }

    [Fact]
    public async Task Gone_alerts_can_be_turned_off()
    {
        var settings = await _app.GetAsync("/settings");
        settings["goneAfterHours"] = 0;
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
        await _app.ScanAsync(Laptop);
        await TrustAsync(NethraApp.Laptop, "Trusted");
        for (var i = 0; i < 3; i++)
            await _app.ScanAsync();
        _app.Clock.Advance(3 * 86400);
        await _app.ScanAsync();
        Assert.Empty(await AlertsAsync());
    }

    [Fact]
    public async Task Reading_leaves_later_alerts_unread()
    {
        await _app.ScanAsync(Laptop);
        await _app.ScanAsync(Laptop, Phone);
        var until = (await _app.GetAsync("/alerts"))[0]!["createdAt"];
        await _app.ScanAsync(Laptop, Phone, ("02:00:00:00:00:07", "192.168.1.7"));

        Assert.Equal(HttpStatusCode.NoContent, (await _app.Web.PostAsJsonAsync("/api/v1/alerts/read", new { until })).StatusCode);
        var alerts = (await _app.GetAsync("/alerts")).AsArray();
        Assert.Null(alerts[0]!["readAt"]);
        Assert.NotNull(alerts[1]!["readAt"]);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PostAsJsonAsync("/api/v1/alerts/read", new { })).StatusCode);

        // Another network has its own alerts.
        await _app.RegisterAsync("192.168.7.0/24", "192.168.7.1", "00:00:03:00:00:99");
        Assert.Empty(await AlertsAsync());
    }

    private async Task<string[]> AlertsAsync() =>
        [.. (await _app.GetAsync("/alerts")).AsArray().Select(a => $"{a!["type"]} {a["deviceName"]}")];

    private async Task TrustAsync(string mac, string trustStatus)
    {
        var id = (await _app.GetDeviceAsync(mac))["id"];
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.PutAsJsonAsync($"/api/v1/devices/{id}/trust", new { trustStatus })).StatusCode);
    }
}
