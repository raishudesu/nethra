using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nethra.Api.Features.WifiPasswords;
using Nethra.Infrastructure.Persistence;

namespace Nethra.Tests;

public sealed class WifiPasswordTests(PostgresFixture postgres) : IAsyncDisposable
{
    private const string Api = "/api/v1/wifi-passwords";
    private const string Next = "/api/v1/helper/requests/next?protocol=1";
    private const string Cipher = "c2VjcmV0LWNpcGhlcg==";

    private readonly NethraApp _app = new(postgres.NewDatabase()) { Settings = { ["Nethra:LanHost"] = "192.168.1.5" } };

    public ValueTask DisposeAsync() => _app.DisposeAsync();

    private WifiHelper Queue => _app.Services.GetRequiredService<WifiHelper>();

    [Fact]
    public async Task Is_off_until_the_risks_are_accepted_with_the_password()
    {
        Assert.Equal("""{"enabled":false,"paired":false,"connected":false,"outdated":false}""", (await _app.GetAsync("/wifi-passwords")).ToJsonString());
        await AssertProblemAsync(await _app.Web.PostAsync($"{Api}/networks", null), HttpStatusCode.Conflict, "turned off");
        await AssertProblemAsync(await ShowAsync(), HttpStatusCode.Conflict, "turned off");

        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(accepted: false)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await EnableAsync(password: "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _app.Web.PostAsJsonAsync($"{Api}/enable", new { adminPassword = NethraApp.AdminPassword })).StatusCode);
        // The general settings cannot turn it on either.
        var settings = (await _app.GetAsync("/settings")).AsObject();
        Assert.False(settings.ContainsKey("wifiPasswordsEnabled"));
        settings["wifiPasswordsEnabled"] = true;
        Assert.Equal(HttpStatusCode.OK, (await _app.Web.PutAsJsonAsync("/api/v1/settings", settings)).StatusCode);
        Assert.False((bool)(await _app.GetAsync("/wifi-passwords"))["enabled"]!);

        Assert.Equal(HttpStatusCode.OK, (await EnableAsync()).StatusCode);
        Assert.True((bool)(await _app.GetAsync("/wifi-passwords"))["enabled"]!);
        await AssertProblemAsync(await _app.Web.PostAsync($"{Api}/networks", null), HttpStatusCode.Conflict, "No helper is paired");
    }

    [Fact]
    public async Task A_pairing_code_works_once_and_for_ten_minutes()
    {
        var code = await GetCodeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await PairAsync("0000-0000")).StatusCode);
        var paired = await PairAsync(code);
        Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
        Assert.True(paired.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PairAsync(code)).StatusCode);

        code = await GetCodeAsync();
        _app.Clock.Advance(600);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PairAsync(code)).StatusCode);

        code = await GetCodeAsync();
        await _app.Web.PostAsync($"{Api}/disable", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PairAsync(code)).StatusCode);
    }

    [Fact]
    public async Task The_keys_of_the_agent_and_the_helper_are_separate()
    {
        using var helper = await PairedAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await _app.Agent.GetAsync(Next)).StatusCode);
        using var mixed = _app.CreateClient();
        mixed.DefaultRequestHeaders.Add("X-Helper-Key", NethraApp.AgentKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await mixed.GetAsync(Next)).StatusCode);
        mixed.DefaultRequestHeaders.Add("X-Agent-Key", helper.DefaultRequestHeaders.GetValues("X-Helper-Key"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await mixed.GetAsync("/api/v1/agents/jobs/next")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await helper.GetAsync("/api/v1/wifi-passwords")).StatusCode);
    }

    [Fact]
    public async Task Turning_it_off_or_pairing_again_ends_the_old_access_at_once()
    {
        using var helper = await PairedAsync();
        Queue.HoldTime = TimeSpan.FromSeconds(30);
        var poll = helper.GetAsync(Next);
        await WaitForHelperAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await _app.Web.PostAsync($"{Api}/disable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await poll.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await helper.GetAsync(Next)).StatusCode);

        using var second = await PairedAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await helper.GetAsync(Next)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await EnableAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await second.GetAsync(Next)).StatusCode);
    }

    [Fact]
    public async Task An_answer_goes_to_the_waiting_browser_and_nowhere_else()
    {
        var logs = new ListLogger();
        _app.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        using var helper = await PairedAsync();
        var networkId = Guid.NewGuid();

        var list = _app.Web.PostAsync($"{Api}/networks", null);
        var request = await ClaimAsync(helper);
        Assert.Equal("List", (string?)request["kind"]);
        Assert.Equal(HttpStatusCode.NoContent, (await AnswerAsync(helper, request, new
        {
            outcome = "Done",
            networks = new object[]
            {
                new { id = networkId, security = "Wpa2", isHidden = true, ssid = " Demo\u202E " },
                new { id = Guid.NewGuid(), security = "Open", isHidden = false },
            },
        })).StatusCode);
        var networks = (await NethraApp.ReadAsync(await list)).AsArray();
        // The exact name is for the QR code, the clean one for the eye.
        Assert.Equal(("Demo", " Demo\u202E ", true), ((string?)networks[0]!["name"], (string?)networks[0]!["ssid"], (bool)networks[0]!["isHidden"]!));
        Assert.Null(networks[1]!["ssid"]);

        var show = ShowAsync(networkId);
        request = await ClaimAsync(helper);
        Assert.Equal(("Show", networkId, "AAAA"), ((string?)request["kind"], (Guid)request["networkId"]!, (string?)request["publicKey"]));
        // It is handed out once.
        Queue.HoldTime = TimeSpan.FromMilliseconds(50);
        Assert.Equal(HttpStatusCode.NoContent, (await helper.GetAsync(Next)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AnswerAsync(helper, request, new { outcome = "Done", encryptedPassword = Cipher })).StatusCode);
        var shown = await show;
        Assert.True(shown.Headers.CacheControl!.NoStore);
        Assert.Equal($$"""{"outcome":"Done","encryptedPassword":"{{Cipher}}"}""", (await NethraApp.ReadAsync(shown)).ToJsonString());
        // A second answer finds nobody.
        Assert.Equal(HttpStatusCode.Conflict, (await AnswerAsync(helper, request, new { outcome = "Done", encryptedPassword = Cipher })).StatusCode);

        var key = helper.DefaultRequestHeaders.GetValues("X-Helper-Key").Single();
        Assert.Contains(logs.Lines, line => line.Contains("saved Wi-Fi password was requested: Done"));
        foreach (var secret in new[] { Cipher, key, NethraApp.AdminPassword, "Demo" })
        {
            Assert.DoesNotContain(logs.Lines, line => line.Contains(secret));
            Assert.DoesNotContain(secret, await ReadSettingsRowAsync());
        }
    }

    [Fact]
    public async Task Says_what_is_wrong_with_the_helper()
    {
        using var helper = await PairedAsync();
        Queue.AnswerTime = TimeSpan.FromMilliseconds(100);
        await AssertProblemAsync(await _app.Web.PostAsync($"{Api}/networks", null), HttpStatusCode.Conflict, "did not answer in time");
        _app.Clock.Advance(15);
        await AssertProblemAsync(await _app.Web.PostAsync($"{Api}/networks", null), HttpStatusCode.Conflict, "signed in to Windows");
        Assert.Equal(HttpStatusCode.NoContent, (await helper.GetAsync(Next.Replace("=1", "=0"))).StatusCode);
        await AssertProblemAsync(await ShowAsync(), HttpStatusCode.Conflict, "does not fit this version");
        Assert.True((bool)(await _app.GetAsync("/wifi-passwords"))["outdated"]!);
    }

    [Fact]
    public async Task Showing_a_password_needs_the_admin_password_each_time()
    {
        using var helper = await PairedAsync();
        for (var i = 0; i < 10; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await ShowAsync(password: "wrong")).StatusCode);
        var blocked = await ShowAsync();
        Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
        Assert.Equal(TimeSpan.FromMinutes(1), blocked.Headers.RetryAfter?.Delta);
        // The same limit as for signing in, so nobody gets extra attempts here.
        using var client = _app.CreateClient();
        Assert.Equal(HttpStatusCode.TooManyRequests, (await NethraApp.LoginAsync(client)).StatusCode);
        // None of them reached the helper.
        Assert.Equal(HttpStatusCode.NoContent, (await helper.GetAsync(Next)).StatusCode);
    }

    [Theory]
    [InlineData("192.168.1.5:3443", null, false)]
    [InlineData("192.168.1.5:3443", "https", true)]
    [InlineData("localhost:3000", null, true)]
    public async Task Needs_https_or_this_pc(string host, string? proto, bool allowed)
    {
        using var client = _app.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Api}/enable")
        {
            Headers = { Host = host }, Content = JsonContent.Create(new { adminPassword = NethraApp.AdminPassword, acceptedRisks = true }),
        };
        request.Headers.Add("Cookie", await _app.GetCookieAsync());
        if (proto is not null)
            request.Headers.Add("X-Forwarded-Proto", proto);
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Upgrade_leaves_it_off_and_can_be_undone()
    {
        var connectionString = postgres.NewDatabase();
        await using var db = new NethraDbContext(new DbContextOptionsBuilder<NethraDbContext>().UseNpgsql(connectionString).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("SmallAdditions", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "Settings" ("Id", "QuickScanSeconds", "FullScanSeconds", "OfflineThreshold", "GoneAfterHours", "ServiceInspectionEnabled", "ConnectionMonitorEnabled", "SpeedTestHours", "HistoryDays")
                VALUES (1, 90, 600, 5, 48, TRUE, FALSE, 24, 90);
            """, TestContext.Current.CancellationToken);
        await using (var app = new NethraApp(connectionString))
        {
            Assert.False((bool)(await app.GetAsync("/wifi-passwords"))["enabled"]!);
            Assert.Equal(90, (int)(await app.GetAsync("/settings"))["historyDays"]!);
        }

        await migrator.MigrateAsync("SmallAdditions", TestContext.Current.CancellationToken);
        Assert.Equal(90, await db.Database.SqlQuery<int>($"""SELECT "HistoryDays" AS "Value" FROM "Settings" """).SingleAsync(TestContext.Current.CancellationToken));
    }

    private Task<HttpResponseMessage> EnableAsync(string password = NethraApp.AdminPassword, bool accepted = true) =>
        _app.Web.PostAsJsonAsync($"{Api}/enable", new { adminPassword = password, acceptedRisks = accepted });

    private Task<HttpResponseMessage> ShowAsync(Guid networkId = default, string password = NethraApp.AdminPassword) =>
        _app.Web.PostAsJsonAsync($"{Api}/show", new { adminPassword = password, networkId, publicKey = "AAAA" });

    private async Task<string> GetCodeAsync() => (string)(await NethraApp.ReadAsync(await EnableAsync()))["pairingCode"]!;

    private async Task<HttpResponseMessage> PairAsync(string code)
    {
        using var client = _app.CreateClient();
        return await client.PostAsJsonAsync("/api/v1/helper/pair", new { code });
    }

    /// <summary>A helper that has polled once.</summary>
    private async Task<HttpClient> PairedAsync()
    {
        var helper = _app.CreateClient();
        helper.DefaultRequestHeaders.Add("X-Helper-Key", (string)(await NethraApp.ReadAsync(await PairAsync(await GetCodeAsync())))["key"]!);
        Queue.HoldTime = TimeSpan.FromMilliseconds(50);
        Assert.Equal(HttpStatusCode.NoContent, (await helper.GetAsync(Next)).StatusCode);
        Queue.HoldTime = TimeSpan.FromSeconds(10);
        return helper;
    }

    private async Task WaitForHelperAsync()
    {
        // The poll has arrived when the time of the last one moves on.
        _app.Clock.Advance(20);
        while (!Queue.IsConnected)
            await Task.Delay(10, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonNode> ClaimAsync(HttpClient helper)
    {
        var response = await helper.GetAsync(Next);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await NethraApp.ReadAsync(response);
    }

    private static Task<HttpResponseMessage> AnswerAsync(HttpClient helper, JsonNode request, object answer) =>
        helper.PostAsJsonAsync($"/api/v1/helper/requests/{request["id"]}/answer", answer);

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string detail)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Contains(detail, (string?)(await NethraApp.ReadAsync(response))["detail"]);
    }

    private async Task<string> ReadSettingsRowAsync()
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<NethraDbContext>().Database
            .SqlQuery<string>($"""SELECT s::text AS "Value" FROM "Settings" s""").SingleAsync(TestContext.Current.CancellationToken);
    }

    private sealed class ListLogger : ILoggerProvider, ILogger
    {
        private readonly List<string> _lines = [];
        public string[] Lines { get { lock (_lines) return [.. _lines]; } }

        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_lines)
                _lines.Add($"{formatter(state, exception)} {exception}");
        }

        public void Dispose() { }
    }
}
