namespace Nethra.Domain.Entities;

/// <summary>Something that the user should know.</summary>
public class Alert
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid NetworkId { get; init; }

    /// <summary>Null when the alert is about the network itself.</summary>
    public Guid? DeviceId { get; init; }
    public Device? Device { get; init; }
    public AlertType Type { get; init; }

    /// <summary>The ports of NewOpenPorts as "23, 445", or the MAC address of RouterChanged. Null for other types.</summary>
    public string? Detail { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}
