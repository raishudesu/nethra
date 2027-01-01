namespace Nethra.Domain.Entities;

/// <summary>Something about a device that the user should know.</summary>
public class Alert
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid DeviceId { get; init; }
    public Device Device { get; init; } = null!;
    public AlertType Type { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
}
