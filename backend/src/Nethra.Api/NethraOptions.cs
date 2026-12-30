using System.ComponentModel.DataAnnotations;

namespace Nethra.Api;

public class NethraOptions
{
    [Required, MinLength(32)]
    public string AgentApiKey { get; set; } = "";

    [Required, Url]
    public string FrontendOrigin { get; set; } = "";

    // A browser treats localhost and 127.0.0.1 as different origins, but both are the same dashboard.
    public string[] FrontendOrigins => [FrontendOrigin, FrontendOrigin.Replace("://localhost", "://127.0.0.1")];

    [Range(10, 86400)]
    public int QuickScanSeconds { get; set; }

    [Range(10, 86400)]
    public int FullScanSeconds { get; set; }

    public bool ServiceInspectionEnabled { get; set; }
}
