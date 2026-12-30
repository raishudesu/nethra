namespace Nethra.Domain.Entities;

/// <summary>One stay of a device on an address. Returning to an old address later adds a new row.</summary>
public class DeviceAddress
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid DeviceId { get; init; }
    public required string IpAddress { get; init; }
    public DateTimeOffset FirstSeenAt { get; init; }
    public DateTimeOffset LastSeenAt { get; set; }
}
