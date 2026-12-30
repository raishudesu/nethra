namespace Nethra.Domain.Entities;

public class Scan
{
    public const int MaxAttempts = 3;
    public static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(60);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid NetworkId { get; init; }
    public ScanType ScanType { get; init; }
    public ScanTrigger Trigger { get; init; }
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

    public bool IsActive => Status is ScanStatus.Pending or ScanStatus.Running;

    public bool IsClaimedBy(Guid agentId, int attempt) => AgentId == agentId && Attempts == attempt;

    public void StoreResults(int deviceCount)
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

    public void FailAttempt(string error, DateTimeOffset now)
    {
        Error = error;
        if (Attempts >= MaxAttempts)
        {
            Finish(ScanStatus.Failed, now);
            return;
        }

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
