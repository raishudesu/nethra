namespace Nethra.Domain.Entities;

/// <summary>The result of a scan of type SpeedTest.</summary>
public class SpeedTest
{
    public Guid ScanId { get; init; }
    public DateTimeOffset MeasuredAt { get; init; }
    public double DownloadMbps { get; init; }
    public double UploadMbps { get; init; }
    public double LatencyMs { get; init; }
}
