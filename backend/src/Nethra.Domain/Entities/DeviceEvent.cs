namespace Nethra.Domain.Entities;

public class DeviceEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid DeviceId { get; init; }
    public Device Device { get; init; } = null!;
    public DeviceEventType Type { get; init; }
    public string? Detail { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
}
