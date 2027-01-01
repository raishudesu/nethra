using System.Threading.RateLimiting;

namespace Nethra.Api.Features.Tools;

public enum ToolType { Ping, Traceroute, DnsLookup, WakeOnLan, Wifi }

public enum ToolStatus { Pending, Running, Completed, Failed }

public enum DnsRecordType { A, AAAA, CNAME, MX, NS, TXT }

public enum DnsOutcome { Answered, NotFound, Truncated, Failed, NoAnswer }

public record ToolHop(string? Address, double? Ms);

public record DnsAnswer(string? Server, DnsOutcome Outcome, double? Ms, List<string> Records);

public enum WifiState { Ready, Off, NoAdapter, Refused }

public enum WifiBand { Ghz2, Ghz5, Ghz6 }

public enum WifiSecurity { Unknown, Open, EnhancedOpen, Wep, Wpa, Wpa2, Wpa2Wpa3, Wpa3, Enterprise }

public record WifiConnection(
    string? Name, int? SignalDbm, WifiBand? Band, int? Channel, int? WidthMhz, double ReceiveMbps, double SendMbps, int? Generation, WifiSecurity Security);

public record WifiNetwork(
    string? Name, int SignalDbm, WifiBand Band, int Channel, int? WidthMhz, WifiSecurity Security, bool IsConnected, bool IsOwn);

public record WifiReport(WifiState State, WifiConnection? Connection, bool CarriesNetwork, DateTimeOffset? ScannedAt, List<WifiNetwork>? Nearby);

public record ToolResult(string? Address, List<double?>? Pings, List<ToolHop>? Hops, bool Reached, List<DnsAnswer>? Dns, WifiReport? Wifi);

/// <param name="Target">The name or address, the MAC address for Wake-on-LAN, or only a label for Wi-Fi.</param>
public record ToolRun(Guid Id, Guid NetworkId, string Subnet, ToolType Type, string Target, DnsRecordType? RecordType, DateTimeOffset CreatedAt)
{
    public ToolStatus Status { get; init; }
    public Guid? AgentId { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public string? Error { get; init; }
    public ToolResult? Result { get; init; }
}

public enum ToolStart { Started, Busy, TooMany }

/// <summary>
/// The requests of the tools, apart from the scans, so a running scan does not hold them up and nothing counts them as scans.
/// In memory, because the results are only worth something to the user who waits for them.
/// </summary>
public sealed class ToolQueue(TimeProvider clock, IHostApplicationLifetime lifetime) : IDisposable
{
    public static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RateWindow = TimeSpan.FromMinutes(1);

    // An agent with tools polls all the time, so a request that nobody takes means that there is none.
    private static readonly TimeSpan ClaimTimeout = TimeSpan.FromSeconds(6);
    // The agent itself stops a tool after 15 seconds.
    private static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(20);

    private readonly Lock _lock = new();
    private readonly List<ToolRun> _runs = [];
    private readonly SlidingWindowRateLimiter _starts = new(new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 20, Window = RateWindow, SegmentsPerWindow = 60,
    });
    private TaskCompletionSource _added = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>How long a poll of the agent waits for a request. Less than the 15 seconds after which the agent gives up.</summary>
    public TimeSpan HoldTime { get; set; } = TimeSpan.FromSeconds(10);

    public ToolStart TryStart(ToolRun run)
    {
        lock (_lock)
        {
            Sweep();
            if (_runs.Any(r => r.Status is ToolStatus.Pending or ToolStatus.Running))
                return ToolStart.Busy;
            if (!_starts.AttemptAcquire().IsAcquired)
                return ToolStart.TooMany;

            _runs.Add(run);
            _added.SetResult();
            _added = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            return ToolStart.Started;
        }
    }

    public ToolRun? Find(Guid id)
    {
        lock (_lock)
        {
            Sweep();
            return _runs.Find(r => r.Id == id);
        }
    }

    /// <summary>Hands the next request to an agent, or returns null when none comes within <see cref="HoldTime"/>.</summary>
    public async Task<ToolRun?> ClaimAsync(Guid agentId, Guid networkId, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.ApplicationStopping);
        limit.CancelAfter(HoldTime);
        while (true)
        {
            Task added;
            lock (_lock)
            {
                Sweep();
                var index = _runs.FindIndex(r => r.Status == ToolStatus.Pending && r.NetworkId == networkId);
                // Nobody would do a request that is handed to a connection that is gone.
                if (index >= 0 && !ct.IsCancellationRequested)
                    return _runs[index] = _runs[index] with { Status = ToolStatus.Running, AgentId = agentId, StartedAt = clock.GetUtcNow() };
                added = _added.Task;
            }

            try
            {
                await added.WaitAsync(limit.Token);
            }
            catch (OperationCanceledException)
            {
                return null;
            }
        }
    }

    /// <summary>Returns false when this agent is not, or no longer, running the request.</summary>
    public bool TryFinish(Guid id, Guid agentId, string? error, ToolResult result)
    {
        lock (_lock)
        {
            Sweep();
            var index = _runs.FindIndex(r => r.Id == id && r.Status == ToolStatus.Running && r.AgentId == agentId);
            if (index < 0)
                return false;

            _runs[index] = _runs[index] with
            {
                Status = error is null ? ToolStatus.Completed : ToolStatus.Failed, Error = error, Result = error is null ? result : null,
            };
            return true;
        }
    }

    public void Dispose() => _starts.Dispose();

    private void Sweep()
    {
        var now = clock.GetUtcNow();
        _runs.RemoveAll(r => now - r.CreatedAt > Retention);
        for (var i = 0; i < _runs.Count; i++)
        {
            var run = _runs[i];
            if (run.Status == ToolStatus.Pending && now - run.CreatedAt > ClaimTimeout)
                _runs[i] = run with { Status = ToolStatus.Failed, Error = "The scanner agent did not take the request. Update the agent if it is older than this version of Nethra. If it has just started, try again." };
            else if (run.Status == ToolStatus.Running && now - run.StartedAt > RunTimeout)
                _runs[i] = run with { Status = ToolStatus.Failed, Error = "The scanner agent did not answer in time." };
        }
    }
}
