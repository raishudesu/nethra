namespace Nethra.Domain.Entities;

/// <summary>One scan found one device. A completed scan without a row for a device missed it.</summary>
public class DeviceObservation
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public Guid ScanId { get; init; }
    public Guid DeviceId { get; init; }
    public DateTimeOffset ObservedAt { get; init; }
}
