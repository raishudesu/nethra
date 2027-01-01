namespace Nethra.Domain.Entities;

/// <summary>The one row of settings that the dashboard can change.</summary>
public class Settings
{
    public int Id { get; init; } = 1;
    public int QuickScanSeconds { get; set; }
    public int FullScanSeconds { get; set; }

    /// <summary>The number of completed scans in a row that must miss a device before it is offline.</summary>
    public int OfflineThreshold { get; set; } = 3;

    /// <summary>The hours a trusted device must be offline before there is an alert. 0 turns these alerts off.</summary>
    public int GoneAfterHours { get; set; } = 24;
    public bool ServiceInspectionEnabled { get; set; }

    /// <summary>Whether the agent measures the internet connection all the time.</summary>
    public bool ConnectionMonitorEnabled { get; set; } = true;

    /// <summary>The hours between two speed tests. 0 means that only the user starts them, because a test uses a lot of data.</summary>
    public int SpeedTestHours { get; set; }

    /// <summary>The days after which old scans and events are deleted. 0 keeps them all.</summary>
    public int HistoryDays { get; set; } = 365;

    /// <summary>Whether the dashboard may show saved Wi-Fi passwords. Needs the separate helper program.</summary>
    public bool WifiPasswordsEnabled { get; set; }

    /// <summary>SHA-256 of the key of the paired helper. Null when none is paired.</summary>
    public string? WifiHelperKeyHash { get; set; }
}
