using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nethra.Api.Features.Monitoring;
using Nethra.Tests;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(PostgresFixture))]

namespace Nethra.Tests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:17-alpine").Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>The migration at startup creates the database, so every test gets its own.</summary>
    public string NewDatabase() =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = $"test_{Guid.NewGuid():N}",
            // Every database has its own pool, and the idle connections of finished tests would use up the server's limit.
            ConnectionIdleLifetime = 2,
            ConnectionPruningInterval = 1,
        }.ConnectionString;
}

public sealed class TestClock : TimeProvider
{
    // Whole seconds, because PostgreSQL stores microseconds and .NET counts finer than that.
    // Starts now, because the cookie container and SignalR compare the session expiry with the real time.
    private DateTimeOffset _now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

    public override DateTimeOffset GetUtcNow() => _now;

    public void Advance(int seconds) => _now = _now.AddSeconds(seconds);
}

/// <summary>The real API on a real database. The clock and the monitor run only when a test says so.</summary>
public sealed class NethraApp(string connectionString, string agentKey = NethraApp.AgentKey, bool serviceInspection = false)
    : WebApplicationFactory<Program>
{
    public const string AgentKey = "test-agent-key-0123456789-0123456789";
    public const string AdminPassword = "correct horse battery";
    public const string Laptop = "B8:27:EB:00:00:01";
    public const string Phone = "DA:A1:19:00:00:02";

    private HttpClient? _agent;

    public string ConnectionString => connectionString;

    public TestClock Clock { get; } = new();
    public Guid AgentId { get; private set; }
    public Dictionary<string, string> Settings { get; } = [];

    /// <summary>Signed in. CreateClient gives a client that is not.</summary>
    public HttpClient Web => field ??= CreateWebClient();
    public HttpClient Agent => _agent ??= CreateAgentClient();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Database", connectionString);
        builder.UseSetting("Nethra:AgentApiKey", agentKey);
        builder.UseSetting("Nethra:AdminPassword", AdminPassword);
        builder.UseSetting("Nethra:DataProtectionPath", Path.Combine(AppContext.BaseDirectory, "test-keys"));
        foreach (var (name, value) in Settings)
            builder.UseSetting(name, value);
        if (serviceInspection)
            builder.UseSetting("Nethra:ServiceInspectionEnabled", "true");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.Remove(services.Single(s => s.ServiceType == typeof(IHostedService) && s.ImplementationFactory is not null
                && s.ImplementationFactory.Method.ReturnType == typeof(NetworkMonitor)));
        });
    }

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string password = AdminPassword) =>
        client.PostAsJsonAsync("/api/v1/auth/login", new { password });

    /// <summary>Signs in and returns the session as a Cookie header.</summary>
    public async Task<string> GetCookieAsync()
    {
        using var client = CreateClient();
        var response = await LoginAsync(client);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        return response.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
    }

    /// <summary>Connects a dashboard to the hub. The semaphore counts the "changed" messages.</summary>
    public async Task<(HubConnection Connection, SemaphoreSlim Changes)> ConnectHubAsync()
    {
        var cookie = await GetCookieAsync();
        var connection = new HubConnectionBuilder()
            .WithUrl("http://localhost/hubs/network", options =>
            {
                options.Headers["Cookie"] = cookie;
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => Server.CreateHandler();
            })
            .Build();
        var changes = new SemaphoreSlim(0);
        connection.On("changed", () => { changes.Release(); });
        await connection.StartAsync(TestContext.Current.CancellationToken);
        return (connection, changes);
    }

    public Task RunMonitorAsync() =>
        Services.GetRequiredService<NetworkMonitor>().RunOnceAsync(TestContext.Current.CancellationToken);

    public async Task RegisterAsync()
    {
        var response = await RegisterAsync("192.168.1.0/24");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AgentId = (await ReadAsync(response))["agentId"]!.GetValue<Guid>();
    }

    public Task<HttpResponseMessage> RegisterAsync(
        string subnet, string gatewayIp = "192.168.1.1", string? gatewayMac = "00:00:03:00:00:01", string name = "PC") =>
        Agent.PostAsJsonAsync("/api/v1/agents/register", new { name, network = new { name = "Wi-Fi", subnet, gatewayIp, gatewayMac } });

    public async Task<JsonNode> CreateScanAsync()
    {
        var response = await Web.PostAsJsonAsync("/api/v1/scans", new { scanType = "Full" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync(response);
    }

    public Task<HttpResponseMessage> ClaimAsync() => Agent.GetAsync($"/api/v1/agents/jobs/next?agentId={AgentId}");

    public async Task<Guid> StartScanAsync()
    {
        await CreateScanAsync();
        var response = await ClaimAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadAsync(response))["scanId"]!.GetValue<Guid>();
    }

    public Task<HttpResponseMessage> SubmitAsync(Guid scanId, int attempt, params (string Mac, string Ip)[] devices) =>
        Agent.PostAsJsonAsync($"/api/v1/agents/jobs/{scanId}/results", new
        {
            agentId = AgentId,
            attempt,
            observedAt = Clock.GetUtcNow(),
            devices = devices.Select(d => new
            {
                macAddress = d.Mac, ipAddress = d.Ip, hostname = (string?)null, discoverySources = new[] { "Arp" },
            }),
        });

    /// <summary>Runs one successful scan with the devices exactly as an agent would write them.</summary>
    public async Task ScanJsonAsync(string devices)
    {
        Clock.Advance(60);
        var scanId = await StartScanAsync();
        var body = $$"""{ "agentId": "{{AgentId}}", "attempt": 1, "observedAt": "{{Clock.GetUtcNow():O}}", "devices": {{devices}} }""";
        var response = await Agent.PostAsync(
            $"/api/v1/agents/jobs/{scanId}/results", new StringContent(body, Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await CompleteAsync(scanId, 1)).StatusCode);
    }

    public Task<HttpResponseMessage> SubmitServicesAsync(Guid scanId, int attempt, string mac, params int[] ports) =>
        Agent.PostAsJsonAsync($"/api/v1/agents/jobs/{scanId}/services", new
        {
            agentId = AgentId, attempt, observedAt = Clock.GetUtcNow(), macAddress = mac, openTcpPorts = ports,
        });

    public Task<HttpResponseMessage> CompleteAsync(Guid scanId, int attempt, bool succeeded = true, string? error = null) =>
        Agent.PostAsJsonAsync($"/api/v1/agents/jobs/{scanId}/complete", new { agentId = AgentId, attempt, succeeded, error });

    /// <summary>Runs one successful scan a minute after the previous one.</summary>
    public async Task ScanAsync(params (string Mac, string Ip)[] devices)
    {
        Clock.Advance(60);
        var scanId = await StartScanAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await SubmitAsync(scanId, 1, devices)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await CompleteAsync(scanId, 1)).StatusCode);
    }

    public async Task<JsonNode> GetAsync(string path) => await ReadAsync(await Web.GetAsync($"/api/v1{path}"));

    public async Task<JsonNode> GetDeviceAsync(string mac)
    {
        var device = (await GetAsync("/devices")).AsArray().Single(d => (string)d!["macAddress"]! == mac)!;
        return await GetAsync($"/devices/{device["id"]}");
    }

    public async Task<string[]> GetHistoryAsync(string mac)
    {
        var device = await GetDeviceAsync(mac);
        return [.. (await GetAsync($"/devices/{device["id"]}/history")).AsArray().Select(e => $"{e!["type"]} {e["detail"]}".Trim())];
    }

    public static async Task<JsonNode> ReadAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    private HttpClient CreateWebClient()
    {
        var client = CreateClient();
        Assert.Equal(HttpStatusCode.NoContent, Task.Run(() => LoginAsync(client)).GetAwaiter().GetResult().StatusCode);
        return client;
    }

    private HttpClient CreateAgentClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Agent-Key", AgentKey);
        return client;
    }
}
