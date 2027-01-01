using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nethra.ScannerAgent.Tests;

public sealed class AgentWorkerTests : IDisposable
{
    private const string Key = "0123456789abcdef0123456789abcdef";
    private static readonly Guid AgentId = Guid.NewGuid();
    private static readonly Guid ScanId = Guid.NewGuid();
    private static readonly LocalNetwork Home = new("Wi-Fi", IPAddress.Parse("192.168.1.5"), IPNetwork.Parse("192.168.1.0/24"), IPAddress.Parse("192.168.1.1"), "AA:BB:CC:DD:EE:FF");

    private const string Target = """{ "ipAddress": "192.168.1.9", "macAddress": "AA:BB:CC:DD:EE:01" }""";

    private readonly FakeApi _api = new();
    private readonly FakeScanner _scanner = new();
    private readonly AgentWorker _worker;

    public AgentWorkerTests()
    {
        _worker = new AgentWorker(NethraApi.Create(new AgentOptions { AgentApiKey = Key }, _api), _scanner, NullLogger<AgentWorker>.Instance)
        {
            PollInterval = TimeSpan.FromMilliseconds(10),
            HeartbeatInterval = TimeSpan.FromMilliseconds(20),
            ConnectionInterval = TimeSpan.FromMilliseconds(10),
            ToolInterval = TimeSpan.FromMilliseconds(10),
            ToolTimeout = TimeSpan.FromMilliseconds(200),
            FirstRetryDelay = TimeSpan.FromMilliseconds(5),
            BadKeyRetryDelay = TimeSpan.FromMilliseconds(30),
        };
    }

    public void Dispose()
    {
        using var noWait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        _worker.StopAsync(noWait.Token).GetAwaiter().GetResult();
        _worker.Dispose();
    }

    [Fact]
    public async Task Registers_then_heartbeats_and_polls_while_there_is_no_job()
    {
        await RunUntil(() => _api.Count("next") >= 3 && _api.Count("heartbeat") >= 3);

        Assert.Equal(1, _api.Count("register"));
        var register = _api.Body("register");
        Assert.Equal(Environment.MachineName, register.GetProperty("name").GetString());
        Assert.Equal("""{"name":"Wi-Fi","subnet":"192.168.1.0/24","gatewayIp":"192.168.1.1","gatewayMac":"AA:BB:CC:DD:EE:FF"}""", register.GetProperty("network").GetRawText());
        Assert.Equal(JsonValueKind.Null, _api.Body("heartbeat").GetProperty("currentScanId").ValueKind);
        Assert.All(_api.Requests, request => Assert.Equal(Key, request.Key));
        Assert.Contains(_api.Requests, request => request.Uri == $"http://localhost:5080/api/v1/agents/jobs/next?agentId={AgentId}");
    }

    [Fact]
    public async Task Scans_submits_and_completes()
    {
        _api.Jobs.Enqueue(Job());
        await RunUntil(() => _api.Count("complete") == 1);

        var results = _api.Body("results");
        Assert.Equal(AgentId, results.GetProperty("agentId").GetGuid());
        Assert.Equal(2, results.GetProperty("attempt").GetInt32());
        Assert.EndsWith("Z", results.GetProperty("observedAt").GetString());
        Assert.Equal("""[{"macAddress":"AA:BB:CC:DD:EE:01","ipAddress":"192.168.1.9","hostname":null,"discoverySources":["Arp","Icmp"],"advertised":{"name":"TV","model":null,"manufacturer":null,"services":["_airplay._tcp"]}}]""", results.GetProperty("devices").GetRawText());
        Assert.True(_api.Body("complete").GetProperty("succeeded").GetBoolean());
        Assert.Equal(ScanType.Full, _scanner.LastType);
        Assert.Null(_scanner.LastSources);
    }

    [Fact]
    public async Task Passes_the_chosen_sources_to_the_scanner()
    {
        _api.Jobs.Enqueue(Job(sources: """["Arp","Mdns"]"""));
        await RunUntil(() => _api.Count("complete") == 1);

        Assert.Equal([DiscoverySource.Arp, DiscoverySource.Mdns], _scanner.LastSources);
    }

    [Fact]
    public async Task Measures_the_speed_and_submits_it()
    {
        _api.Jobs.Enqueue(Job(scanType: "SpeedTest"));
        await RunUntil(() => _api.Count("complete") == 1);

        var speed = _api.Body("speed");
        Assert.Equal(["agentId", "attempt", "observedAt", "downloadMbps", "uploadMbps", "latencyMs"], speed.EnumerateObject().Select(p => p.Name));
        Assert.Equal(93.5, speed.GetProperty("downloadMbps").GetDouble());
        Assert.True(_api.Body("complete").GetProperty("succeeded").GetBoolean());
        Assert.Equal(0, _api.Count("results"));
    }

    [Fact]
    public async Task Inspects_the_target_and_submits_its_open_ports()
    {
        _api.Jobs.Enqueue(Job(scanType: "Services", target: Target));
        await RunUntil(() => _api.Count("complete") == 1);

        var services = _api.Body("services");
        Assert.Equal(["agentId", "attempt", "observedAt", "macAddress", "openTcpPorts"], services.EnumerateObject().Select(p => p.Name));
        Assert.Equal("AA:BB:CC:DD:EE:01", services.GetProperty("macAddress").GetString());
        Assert.Equal("[22,80]", services.GetProperty("openTcpPorts").GetRawText());
        Assert.Equal(new ScanTarget("192.168.1.9", "AA:BB:CC:DD:EE:01"), _scanner.LastTarget);
        Assert.True(_api.Body("complete").GetProperty("succeeded").GetBoolean());
        Assert.Equal(0, _api.Count("results"));
    }

    [Fact]
    public async Task A_port_check_can_be_cancelled_and_carries_heartbeats()
    {
        _api.Jobs.Enqueue(Job(scanType: "Services", target: Target));
        _api.CancelScans = true;
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        await RunUntil(() => _scanner.Cancelled && _api.PollsAfterClaim >= 2);

        Assert.Equal(0, _api.Count("services"));
        Assert.Equal(0, _api.Count("complete"));
    }

    [Theory]
    [InlineData("Services", "null", "no target")]
    [InlineData("DeepProbe", "null", "'DeepProbe'")]
    [InlineData("1", "null", "'1'")]
    public async Task A_job_that_cannot_be_done_is_failed_and_the_agent_continues(string scanType, string target, string reason)
    {
        _api.Jobs.Enqueue(Job(scanType: scanType, target: target));
        await RunUntil(() => _api.PollsAfterClaim >= 2);

        AssertFailed(reason);
        Assert.Equal(0, _api.Count("services"));
        Assert.Equal(0, _scanner.Scans);
        Assert.Equal(1, _api.Count("register"));
    }

    [Fact]
    public async Task Results_are_sent_again_after_a_server_error_or_a_lost_connection()
    {
        _api.Jobs.Enqueue(Job());
        _api.Override = (action, count) => (action, count) switch
        {
            ("results", 1) => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
            ("results", 2) => throw new HttpRequestException("connection lost"),
            _ => null,
        };
        await RunUntil(() => _api.Count("complete") == 1);

        Assert.Equal(3, _api.Count("results"));
        Assert.True(_api.Body("complete").GetProperty("succeeded").GetBoolean());
        Assert.Equal(1, _scanner.Scans);
    }

    [Fact]
    public async Task Heartbeats_carry_the_scan_and_a_cancel_stops_it_without_completing()
    {
        _api.Jobs.Enqueue(Job());
        _api.CancelScans = true;
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        await RunUntil(() => _scanner.Cancelled && _api.PollsAfterClaim >= 2);

        Assert.Contains(_api.Requests, r => r.Action == "heartbeat" && r.Body.Contains(ScanId.ToString()));
        Assert.Equal(0, _api.Count("results"));
        Assert.Equal(0, _api.Count("complete"));
    }

    [Fact]
    public async Task A_scan_over_its_time_limit_is_failed()
    {
        _api.Jobs.Enqueue(Job(timeoutSeconds: 1));
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        await RunUntil(() => _api.Count("complete") == 1);

        AssertFailed("within 1 seconds");
        Assert.Contains(_api.Requests, r => r.Action == "heartbeat" && r.Body.Contains(ScanId.ToString()));
    }

    [Fact]
    public async Task A_job_for_another_subnet_is_failed_without_scanning()
    {
        _api.Jobs.Enqueue(Job(subnet: "10.0.0.0/24"));
        await RunUntil(() => _api.Count("complete") == 1);

        AssertFailed("10.0.0.0/24");
        Assert.Equal(0, _scanner.Scans);
    }

    [Fact]
    public async Task A_scan_that_throws_is_failed_and_the_agent_continues()
    {
        _api.Jobs.Enqueue(Job());
        _scanner.Scan = _ => throw new InvalidOperationException("adapter went away");
        await RunUntil(() => _api.PollsAfterClaim >= 2);

        AssertFailed("adapter went away");
    }

    [Fact]
    public async Task A_network_change_during_a_scan_fails_it_and_registers_again()
    {
        _api.Jobs.Enqueue(Job());
        _scanner.Scan = _ =>
        {
            _scanner.Network = Home with { GatewayMac = "AA:BB:CC:00:00:01" };
            return Task.CompletedTask;
        };
        await RunUntil(() => _api.Count("register") == 2);

        AssertFailed("network changed");
        Assert.Contains("AA:BB:CC:00:00:01", _api.Requests.Last(r => r.Action == "register").Body);
    }

    [Theory]
    [InlineData("next")]
    [InlineData("heartbeat")]
    public async Task An_unknown_agent_registers_again(string action)
    {
        // The first heartbeat belongs to the registration itself, so the second one is the periodic one.
        _api.Override = (a, count) => a == action && count == 2 ? new HttpResponseMessage(HttpStatusCode.NotFound) : null;
        await RunUntil(() => _api.Count("register") >= 2 && _api.Count("next") >= 4);
    }

    [Fact]
    public async Task Survives_api_downtime_and_a_rejected_key()
    {
        _api.Override = (action, count) => action != "register" ? null : count switch
        {
            1 or 2 => throw new HttpRequestException("connection refused"),
            3 => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            4 => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("not json") },
            _ => null,
        };
        await RunUntil(() => _api.Count("next") >= 1);

        Assert.Equal(5, _api.Count("register"));
    }

    [Fact]
    public async Task Waits_while_there_is_no_network()
    {
        _scanner.Network = null;
        await RunUntil(() => _scanner.Detections >= 3);
        Assert.Empty(_api.Requests);

        _scanner.Network = Home;
        await WaitFor(() => _api.Count("next") >= 1);
    }

    [Fact]
    public async Task Measures_the_connection_during_a_scan_when_the_api_asks_for_it()
    {
        _api.MonitorConnection = true;
        _api.Jobs.Enqueue(Job());
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        await RunUntil(() => _scanner.Scans == 1 && _api.Count("connection") >= 3 && _api.Count("heartbeat") >= 3);

        var body = _api.Body("connection");
        Assert.Equal(AgentId, body.GetProperty("agentId").GetGuid());
        var sample = body.GetProperty("samples")[0];
        Assert.Equal(["measuredAt", "gatewaySeen", "gatewayMs", "internetMs", "dnsMs"], sample.EnumerateObject().Select(p => p.Name));
        Assert.EndsWith("Z", sample.GetProperty("measuredAt").GetString());
    }

    [Fact]
    public async Task Does_not_measure_the_connection_for_an_older_api_or_after_it_is_turned_off()
    {
        await RunUntil(() => _api.Count("heartbeat") >= 5);
        Assert.Equal(0, _scanner.Samples);

        _api.MonitorConnection = true;
        await WaitFor(() => _api.Count("connection") >= 1);
        _api.MonitorConnection = false;
        var heartbeats = _api.Count("heartbeat");
        await WaitFor(() => _api.Count("heartbeat") >= heartbeats + 3);
        var samples = _scanner.Samples;
        heartbeats = _api.Count("heartbeat");
        await WaitFor(() => _api.Count("heartbeat") >= heartbeats + 3);
        Assert.Equal(samples, _scanner.Samples);
    }

    [Fact]
    public async Task Does_not_measure_the_connection_during_a_speed_test()
    {
        _api.MonitorConnection = true;
        _api.Jobs.Enqueue(Job(scanType: "SpeedTest"));
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        await RunUntil(() => _scanner.Scans == 1);
        await Task.Delay(50);
        var sent = _api.Count("connection");
        var heartbeats = _api.Count("heartbeat");
        await WaitFor(() => _api.Count("heartbeat") >= heartbeats + 5);
        Assert.Equal(sent, _api.Count("connection"));
    }

    [Fact]
    public async Task Connection_samples_are_kept_while_the_api_is_away_and_then_sent_in_order()
    {
        _api.MonitorConnection = true;
        _api.Override = (action, count) => action == "connection" && count <= 5 ? throw new HttpRequestException("connection refused") : null;
        await RunUntil(() => _api.Count("connection") >= 7);

        var sizes = _api.Requests.Where(r => r.Action == "connection").Select(r => JsonDocument.Parse(r.Body).RootElement.GetProperty("samples")).ToList();
        Assert.Equal([1, 2, 3, 4, 5, 6, 1], sizes.Take(7).Select(s => s.GetArrayLength()));
        var times = sizes[5].EnumerateArray().Select(s => s.GetProperty("measuredAt").GetDateTime()).ToList();
        Assert.Equal(times.Order(), times);
    }

    [Fact]
    public async Task The_sample_buffer_is_bounded()
    {
        _api.MonitorConnection = true;
        _api.Override = (action, _) => action == "connection" ? throw new HttpRequestException("connection refused") : null;
        await _worker.StartAsync(CancellationToken.None);
        for (var i = 0; i < 3000 && _scanner.Samples < AgentWorker.MaxBufferedSamples + 10; i++)
            await Task.Delay(10);

        var last = JsonDocument.Parse(_api.Requests.Last(r => r.Action == "connection").Body).RootElement.GetProperty("samples");
        Assert.Equal(AgentWorker.MaxBufferedSamples, last.GetArrayLength());
    }

    [Fact]
    public async Task A_failed_sample_counts_only_while_this_pc_is_still_on_the_network()
    {
        _api.MonitorConnection = true;
        _scanner.InternetMs = null;
        await RunUntil(() => _api.Count("connection") >= 1);
        Assert.Equal(JsonValueKind.Null, _api.Body("connection").GetProperty("samples")[0].GetProperty("internetMs").ValueKind);

        // The scan keeps the worker from noticing that the adapter went away.
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        _api.Jobs.Enqueue(Job());
        await WaitFor(() => _scanner.Scans == 1);
        _scanner.Network = null;
        await Task.Delay(50);
        var sent = _api.Count("connection");
        var samples = _scanner.Samples;
        await WaitFor(() => _scanner.Samples >= samples + 3);
        Assert.Equal(sent, _api.Count("connection"));
    }

    [Fact]
    public async Task A_sample_during_which_the_pc_slept_is_dropped()
    {
        _api.MonitorConnection = true;
        _scanner.SampleTime = TimeSpan.FromMinutes(29);
        await RunUntil(() => _scanner.Samples >= 3);
        Assert.Equal(0, _api.Count("connection"));

        _scanner.SampleTime = TimeSpan.Zero;
        await WaitFor(() => _api.Count("connection") >= 1);
    }

    [Fact]
    public async Task Runs_a_tool_during_a_scan_and_goes_on_after_a_refused_result()
    {
        _api.Tools.Enqueue(Tool);
        _api.Tools.Enqueue(Tool);
        _api.Jobs.Enqueue(Job());
        _scanner.Scan = token => Task.Delay(Timeout.Infinite, token);
        _api.Override = (action, count) => action == "result" && count == 1 ? new HttpResponseMessage(HttpStatusCode.Conflict) : null;
        await RunUntil(() => _api.Count("result") == 2 && _scanner.Scans == 1);

        Assert.Equal(0, _api.Count("complete"));
        Assert.Equal(1, _api.Count("register"));
        Assert.Equal(new ToolRequest(ScanId, "Ping", "192.168.1.0/24", "1.1.1.1"), _scanner.LastTool);
        Assert.Contains($"/agents/tools/{ScanId}/result", _api.Requests.First(r => r.Action == "result").Uri);
        var body = _api.Body("result");
        Assert.Equal(AgentId, body.GetProperty("agentId").GetGuid());
        Assert.Equal(12.5, body.GetProperty("pings")[0].GetDouble());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("pings")[1].ValueKind);
    }

    [Fact]
    public async Task A_tool_that_fails_or_hangs_is_reported()
    {
        _api.Tools.Enqueue(Tool);
        _scanner.Tool = _ => throw new InvalidOperationException("10.0.0.1 is refused.");
        await RunUntil(() => _api.Count("result") == 1);
        Assert.Equal("10.0.0.1 is refused.", _api.Body("result").GetProperty("error").GetString());

        _scanner.Tool = token => Task.Delay(Timeout.Infinite, token);
        _api.Tools.Enqueue(Tool);
        await WaitFor(() => _api.Count("result") == 2);
        Assert.Contains("did not finish", _api.Requests.Last(r => r.Action == "result").Body);
    }

    [Fact]
    public async Task Does_not_ask_an_older_api_for_tools()
    {
        _api.ToolRequests = false;
        _api.Tools.Enqueue(Tool);
        await RunUntil(() => _api.Count("heartbeat") >= 5 && _api.Count("next") >= 5);
        Assert.Single(_api.Tools);
    }

    private void AssertFailed(string reason)
    {
        Assert.Equal(0, _api.Count("results"));
        Assert.False(_api.Body("complete").GetProperty("succeeded").GetBoolean());
        Assert.Contains(reason, _api.Body("complete").GetProperty("error").GetString());
    }

    private async Task RunUntil(Func<bool> condition)
    {
        await _worker.StartAsync(CancellationToken.None);
        await WaitFor(condition);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 1000 && !condition(); i++)
            await Task.Delay(10);
        Assert.True(condition(), "The expected state was not reached in time.");
    }

    private static string Job(string subnet = "192.168.1.0/24", int timeoutSeconds = 180, string scanType = "Full", string target = "null", string sources = "null") =>
        $$"""{ "scanId": "{{ScanId}}", "scanType": "{{scanType}}", "subnet": "{{subnet}}", "attempt": 2, "timeoutSeconds": {{timeoutSeconds}}, "target": {{target}}, "sources": {{sources}} }""";

    private static string Tool => $$"""{ "id": "{{ScanId}}", "type": "Ping", "subnet": "192.168.1.0/24", "target": "1.1.1.1", "recordType": null }""";

    private sealed record Request(string Action, string Uri, string? Key, string Body);

    private sealed class FakeApi : HttpMessageHandler
    {
        private int _pollsAfterClaim;
        private bool _claimed;

        public ConcurrentQueue<Request> Requests { get; } = new();
        public ConcurrentQueue<string> Jobs { get; } = new();
        public ConcurrentQueue<string> Tools { get; } = new();
        public Func<string, int, HttpResponseMessage?>? Override { get; set; }
        public bool CancelScans { get; set; }
        public volatile bool MonitorConnection;
        public volatile bool ToolRequests = true;
        public int PollsAfterClaim => Volatile.Read(ref _pollsAfterClaim);

        public int Count(string action) => Requests.Count(r => r.Action == action);

        public JsonElement Body(string action) => JsonDocument.Parse(Requests.First(r => r.Action == action).Body).RootElement;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var action = request.RequestUri!.AbsolutePath.Split('/')[^1];
            // Not in the list of requests, where "next" means the jobs.
            if (request.RequestUri.AbsolutePath.EndsWith("/tools/next"))
                return Tools.TryDequeue(out var tool) ? Ok(tool) : new HttpResponseMessage(HttpStatusCode.NoContent);
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Enqueue(new Request(action, request.RequestUri.ToString(), request.Headers.GetValues("X-Agent-Key").Single(), body));
            if (Override?.Invoke(action, Count(action)) is { } response)
                return response;

            if (action == "next" && _claimed)
                Interlocked.Increment(ref _pollsAfterClaim);
            var json = action switch
            {
                "register" => $$"""{ "agentId": "{{AgentId}}", "networkId": "{{Guid.NewGuid()}}" }""",
                "heartbeat" => $$"""{ "cancelCurrentScan": {{(CancelScans && body.Contains(ScanId.ToString()) ? "true" : "false")}}{{(MonitorConnection ? """, "monitorConnection": true""" : "")}}{{(ToolRequests ? """, "toolRequests": true""" : "")}} }""",
                "next" when Jobs.TryDequeue(out var job) => job,
                _ => null,
            };
            _claimed |= action == "next" && json is not null;
            return json is null ? new HttpResponseMessage(HttpStatusCode.NoContent) : Ok(json);
        }

        private static HttpResponseMessage Ok(string json) =>
            new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private sealed class FakeScanner : INetworkScanner
    {
        public volatile LocalNetwork? Network = Home;
        public volatile bool Cancelled;
        public volatile int Detections;
        public volatile int Scans;
        public ScanType LastType { get; private set; }
        public IReadOnlyCollection<DiscoverySource>? LastSources { get; private set; }
        public ScanTarget? LastTarget { get; private set; }
        public Func<CancellationToken, Task> Scan { get; set; } = _ => Task.CompletedTask;

        public LocalNetwork Detect()
        {
            Interlocked.Increment(ref Detections);
            return Network ?? throw new NoUsableNetworkException("No connected adapter.");
        }

        public async Task<IReadOnlyList<DiscoveredDevice>> ScanAsync(
            LocalNetwork network, ScanType type, IReadOnlyCollection<DiscoverySource>? sources, CancellationToken cancellationToken)
        {
            LastType = type;
            LastSources = sources;
            await RunAsync(cancellationToken);
            return [new DiscoveredDevice("AA:BB:CC:DD:EE:01", "192.168.1.9", null, [DiscoverySource.Arp, DiscoverySource.Icmp], new Advertised("TV", null, null, ["_airplay._tcp"]))];
        }

        public async Task<IReadOnlyList<int>> InspectAsync(LocalNetwork network, ScanTarget target, CancellationToken cancellationToken)
        {
            LastTarget = target;
            await RunAsync(cancellationToken);
            return [22, 80];
        }

        public async Task<SpeedResult> MeasureSpeedAsync(CancellationToken cancellationToken)
        {
            await RunAsync(cancellationToken);
            return new SpeedResult(93.5, 20, 12);
        }

        public volatile int Samples;
        public double? InternetMs { get; set; } = 12;
        public TimeSpan SampleTime { get; set; }

        public Task<ConnectionSample> MeasureConnectionAsync(LocalNetwork network, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Samples);
            return Task.FromResult(new ConnectionSample(DateTime.UtcNow - SampleTime, true, 2.5, InternetMs, 20));
        }

        public ToolRequest? LastTool { get; private set; }
        public Func<CancellationToken, Task> Tool { get; set; } = _ => Task.CompletedTask;

        public async Task<ToolResult> RunToolAsync(LocalNetwork network, ToolRequest request, CancellationToken cancellationToken)
        {
            LastTool = request;
            await Tool(cancellationToken);
            return new ToolResult(Address: "1.1.1.1", Pings: [12.5, null]);
        }

        private async Task RunAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Scans);
            try
            {
                await Scan(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Cancelled = true;
                throw;
            }
        }
    }
}
