namespace Nethra.ScannerAgent;

public sealed class AgentOptions
{
    public string ApiUrl { get; set; } = "http://localhost:5080";
    public string? AgentApiKey { get; set; }
    public string? AdapterName { get; set; }

    /// <summary>Returns what is wrong with the API settings, or null. The message never contains the key.</summary>
    public string? Validate()
    {
        if (!Uri.TryCreate(ApiUrl, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return "Nethra:ApiUrl must be an absolute http or https URL.";
        if (uri.Scheme != Uri.UriSchemeHttps && !uri.IsLoopback)
            return "Nethra:ApiUrl must use https unless the API runs on this PC, because the agent key is sent with every request.";
        if (string.IsNullOrWhiteSpace(AgentApiKey) || AgentApiKey.Length < 32)
            return "Nethra:AgentApiKey is missing or shorter than 32 characters. Set it in appsettings.Local.json or in the Nethra__AgentApiKey environment variable.";
        return null;
    }
}
