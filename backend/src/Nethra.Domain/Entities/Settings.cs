namespace Nethra.Domain.Entities;

/// <summary>The one row of settings that the dashboard can change.</summary>
public class Settings
{
    public int Id { get; init; } = 1;
    public int QuickScanSeconds { get; set; }
    public int FullScanSeconds { get; set; }

    /// <summary>The number of completed scans in a row that must miss a device before it is offline.</summary>
    public int OfflineThreshold { get; set; } = 3;
    public bool ServiceInspectionEnabled { get; set; }
}
