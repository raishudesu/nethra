namespace Nethra.Domain.Entities;

public class Outage
{
    private const int FailuresNeeded = 3;

    /// <summary>A longer time without samples is not known, so it ends an outage and a row of failures.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(2);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid NetworkId { get; init; }

    /// <summary>The worst failure that lasted for 3 samples in a row, so one lost ping does not turn a DNS problem into another.</summary>
    public OutageKind Kind { get; private set; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset LastFailedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }

    /// <summary>The end, also when the samples stopped during the outage. Null while it lasts.</summary>
    public DateTimeOffset? GetEnd(DateTimeOffset now) => EndedAt ?? (now - LastFailedAt > MaxGap ? LastFailedAt : null);

    /// <summary>Continues the open outage with new samples in order of time, and returns the outages that started in them.</summary>
    /// <param name="previous">The latest samples before the new ones. Two are enough.</param>
    public static List<Outage> Track(Outage? open, IEnumerable<ConnectionSample> previous, IEnumerable<ConnectionSample> added)
    {
        var started = new List<Outage>();
        var failures = new List<ConnectionSample>();
        foreach (var sample in previous)
            CountFailure(sample);

        foreach (var sample in added)
        {
            if (open is not null && sample.MeasuredAt - open.LastFailedAt > MaxGap)
            {
                open.EndedAt = open.LastFailedAt;
                open = null;
            }

            CountFailure(sample);
            if (open is not null)
            {
                if (sample.Failure is not null)
                    open.Extend(failures);
                else
                    (open.EndedAt, open) = (sample.MeasuredAt, null);
            }
            else if (failures.Count >= FailuresNeeded)
            {
                open = new Outage { NetworkId = sample.NetworkId, StartedAt = failures[0].MeasuredAt };
                open.Extend(failures);
                started.Add(open);
            }
        }

        return started;

        void CountFailure(ConnectionSample sample)
        {
            if (sample.Failure is null || (failures.Count > 0 && sample.MeasuredAt - failures[^1].MeasuredAt > MaxGap))
                failures.Clear();
            if (sample.Failure is not null)
                failures.Add(sample);
        }
    }

    private void Extend(List<ConnectionSample> failures)
    {
        LastFailedAt = failures[^1].MeasuredAt;
        if (failures.Count < FailuresNeeded)
            return;
        var lasting = failures.TakeLast(FailuresNeeded).Min(f => f.Failure!.Value);
        Kind = lasting > Kind ? lasting : Kind;
    }
}
