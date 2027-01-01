using System.ComponentModel.DataAnnotations;

namespace Nethra.Api;

public class NethraOptions
{
    public const int MaxPasswordLength = 200;

    [Required, MinLength(32)]
    public string AgentApiKey { get; set; } = "";

    [Required, MinLength(12), MaxLength(MaxPasswordLength)]
    public string AdminPassword { get; set; } = "";

    /// <summary>A host name or IPv4 address without a port. Empty when the dashboard is used only on this PC.</summary>
    [RegularExpression("[A-Za-z0-9._-]+")]
    public string? LanHost { get; set; }

    /// <summary>The directory of the keys that encrypt the session cookie. Empty means the default of the platform.</summary>
    public string? DataProtectionPath { get; set; }

    // These three only fill the settings in the database at the first start. After that the dashboard changes them.
    [Range(10, 86400)]
    public int QuickScanSeconds { get; set; }

    [Range(10, 86400)]
    public int FullScanSeconds { get; set; }

    public bool ServiceInspectionEnabled { get; set; }
}
