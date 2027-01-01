namespace Nethra.Domain.Entities;

public class Scan
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid NetworkId { get; init; }
    public ScanType ScanType { get; init; }
    public ScanTrigger Trigger { get; init; }

    /// <summary>The device to inspect. Set only for a services scan.</summary>
    public Guid? TargetDeviceId { get; init; }

    /// <summary>What a full scan uses besides the hostname lookup. Null means everything.</summary>
    public List<DiscoverySource>? Sources { get; init; }
    public ScanStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int? DeviceCount { get; private set; }
    public int Attempts { get; private set; }
    public string? Error { get; private set; }

    /// <summary>The agent that made the latest claim.</summary>
    public Guid? AgentId { get; private set; }
    public DateTimeOffset? LeaseExpiresAt { get; private set; }

    /// <summary>The attempt whose results are stored, if any.</summary>
    public int? ResultsAttempt { get; private set; }

    /// <summary>Whether it looks for all devices. Other types say nothing about which devices are present.</summary>
    public bool IsDiscovery => ScanType is ScanType.Quick or ScanType.Full;

    public bool IsActive => Status is ScanStatus.Pending or ScanStatus.Running;

    public bool IsClaimedBy(Guid agentId, int attempt) => AgentId == agentId && Attempts == attempt;

    /// <summary>The agent clock can be wrong. Keeping the time inside the scan keeps the history in order.</summary>
    public DateTimeOffset LimitObservedAt(DateTimeOffset observedAt, DateTimeOffset now) =>
        observedAt > now ? now : observedAt < StartedAt ? StartedAt.Value : observedAt.ToUniversalTime();

    public void StoreResults(int? deviceCount)
    {
        ResultsAttempt = Attempts;
        DeviceCount = deviceCount;
    }

    public void Complete(DateTimeOffset now)
    {
        Error = null;
        Finish(ScanStatus.Completed, now);
    }

    public void Cancel(DateTimeOffset now) => Finish(ScanStatus.Cancelled, now);

    /// <summary>Ends the scan without a retry.</summary>
    public void Fail(string error, DateTimeOffset now)
    {
        Error = error;
        Finish(ScanStatus.Failed, now);
    }

    public void FailAttempt(string error, DateTimeOffset now)
    {
        if (Attempts >= MaxAttempts)
        {
            Fail(error, now);
            return;
        }

        Error = error;
        Status = ScanStatus.Pending;
        StartedAt = null;
        DeviceCount = null;
        LeaseExpiresAt = null;
    }

    private void Finish(ScanStatus status, DateTimeOffset now)
    {
        Status = status;
        CompletedAt = now;
        LeaseExpiresAt = null;
    }
}
