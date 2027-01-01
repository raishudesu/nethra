using Nethra.Domain;
using Nethra.Domain.Entities;

namespace Nethra.Api.Features.Scans;

public record ScanResponse(
    Guid Id, ScanType ScanType, ScanTrigger Trigger, ScanStatus Status, DateTimeOffset CreatedAt, DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt, int? DeviceCount, int Attempts, string? Error,
    Guid? TargetDeviceId, List<DiscoverySource>? Sources)
{
    public ScanResponse(Scan scan) : this(
        scan.Id, scan.ScanType, scan.Trigger, scan.Status, scan.CreatedAt, scan.StartedAt, scan.CompletedAt, scan.DeviceCount,
        scan.Attempts, scan.Error, scan.TargetDeviceId, scan.Sources)
    {
    }
}
