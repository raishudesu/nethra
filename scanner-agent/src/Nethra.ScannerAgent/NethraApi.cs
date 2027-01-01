using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nethra.ScannerAgent;

public enum ScanType { Quick, Full }

public enum DiscoverySource { Arp, Icmp, Mdns, Ssdp }

public sealed record DiscoveredDevice(string MacAddress, string IpAddress, string? Hostname, IReadOnlyList<DiscoverySource> DiscoverySources, Advertised? Advertised);

public sealed record ScanTarget(string IpAddress, string MacAddress);

/// <summary>ScanType stays text, so that a job of a type that this agent does not know can still be read and failed.</summary>
public sealed record ScanJob(Guid ScanId, string ScanType, string Subnet, int Attempt, int TimeoutSeconds, ScanTarget? Target,
    IReadOnlyList<DiscoverySource>? Sources = null);

/// <summary>The agent side of docs/api-contracts.md. Every failure to get a successful answer is an <see cref="HttpRequestException"/>.</summary>
public sealed class NethraApi(HttpClient http)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public static NethraApi Create(AgentOptions options, HttpMessageHandler handler)
    {
        var http = new HttpClient(handler)
        {
            BaseAddress = new Uri(options.ApiUrl.TrimEnd('/') + "/api/v1/"),
            Timeout = TimeSpan.FromSeconds(15),
        };
        http.DefaultRequestHeaders.Add("X-Agent-Key", options.AgentApiKey);
        return new NethraApi(http);
    }

    public async Task<Guid> RegisterAsync(string agentName, LocalNetwork network, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, "agents/register", new
        {
            name = agentName,
            network = new { name = network.Name, subnet = network.Subnet.ToString(), gatewayIp = network.Gateway.ToString(), gatewayMac = network.GatewayMac },
        }, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<RegisterResponse>(Json, cancellationToken))!.AgentId;
    }

    public async Task<HeartbeatResponse> HeartbeatAsync(Guid agentId, Guid? currentScanId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, "agents/heartbeat", new { agentId, currentScanId }, cancellationToken);
        return (await response.Content.ReadFromJsonAsync<HeartbeatResponse>(Json, cancellationToken))!;
    }

    public async Task<ScanJob?> GetNextJobAsync(Guid agentId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"agents/jobs/next?agentId={agentId}", null, cancellationToken);
        return response.StatusCode == HttpStatusCode.NoContent ? null : await response.Content.ReadFromJsonAsync<ScanJob>(Json, cancellationToken);
    }

    public async Task SubmitResultsAsync(Guid agentId, ScanJob job, DateTime observedAt, IReadOnlyList<DiscoveredDevice> devices, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"agents/jobs/{job.ScanId}/results", new { agentId, job.Attempt, observedAt, devices }, cancellationToken)).Dispose();

    public async Task SubmitServicesAsync(Guid agentId, ScanJob job, DateTime observedAt, string macAddress, IReadOnlyList<int> openTcpPorts, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"agents/jobs/{job.ScanId}/services", new { agentId, job.Attempt, observedAt, macAddress, openTcpPorts }, cancellationToken)).Dispose();

    public async Task SubmitSpeedAsync(Guid agentId, ScanJob job, DateTime observedAt, SpeedResult speed, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"agents/jobs/{job.ScanId}/speed", new { agentId, job.Attempt, observedAt, speed.DownloadMbps, speed.UploadMbps, speed.LatencyMs }, cancellationToken)).Dispose();

    public async Task SubmitConnectionAsync(Guid agentId, IReadOnlyCollection<ConnectionSample> samples, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, "agents/connection", new { agentId, samples }, cancellationToken)).Dispose();

    /// <summary>The API holds this request for some seconds until there is something to do.</summary>
    public async Task<ToolRequest?> GetNextToolAsync(Guid agentId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"agents/tools/next?agentId={agentId}", null, cancellationToken);
        return response.StatusCode == HttpStatusCode.NoContent ? null : await response.Content.ReadFromJsonAsync<ToolRequest>(Json, cancellationToken);
    }

    public async Task SubmitToolAsync(Guid agentId, Guid id, ToolResult result, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"agents/tools/{id}/result", new { agentId, result.Error, result.Address, result.Pings, result.Hops, result.Reached, result.Dns, result.Wifi }, cancellationToken)).Dispose();

    public async Task CompleteAsync(Guid agentId, ScanJob job, string? error, CancellationToken cancellationToken) =>
        (await SendAsync(HttpMethod.Post, $"agents/jobs/{job.ScanId}/complete", new { agentId, job.Attempt, succeeded = error is null, error }, cancellationToken)).Dispose();

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: Json) };
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation, which would look like a cancelled scan.
            throw new HttpRequestException("The API did not answer in time.", ex);
        }

        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"{method} {path.Split('?')[0]} returned {(int)response.StatusCode}. {detail[..Math.Min(detail.Length, 500)]}".TrimEnd(), null, response.StatusCode);
        }
    }

    private sealed record RegisterResponse(Guid AgentId, Guid NetworkId);

    /// <param name="CancelCurrentScan">The current scan must stop.</param>
    /// <param name="MonitorConnection">False from an API that is older than the connection monitor, because it leaves this out.</param>
    /// <param name="ToolRequests">The API has tool requests to poll for. Also missing from an older one.</param>
    public sealed record HeartbeatResponse(bool CancelCurrentScan, bool MonitorConnection, bool ToolRequests);
}
