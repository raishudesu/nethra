namespace Nethra.Domain.Entities;

/// <summary>One measurement of the internet connection by the agent. A time without samples is not known, not down.</summary>
public class ConnectionSample
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public Guid NetworkId { get; init; }
    public DateTimeOffset MeasuredAt { get; init; }

    /// <summary>Milliseconds until the router answered a ping. Null when it did not, as for the other two.</summary>
    public double? GatewayMs { get; init; }
    public double? InternetMs { get; init; }
    public double? DnsMs { get; init; }

    /// <summary>Whether the router answered at all. Some routers ignore pings, so the agent also asks by ARP.</summary>
    public bool GatewaySeen { get; init; }

    /// <summary>What failed, or null. An answer from the internet proves that the router works too.</summary>
    public OutageKind? Failure =>
        InternetMs is not null ? (DnsMs is null ? OutageKind.Dns : null) : GatewaySeen ? OutageKind.Internet : OutageKind.Router;
}
