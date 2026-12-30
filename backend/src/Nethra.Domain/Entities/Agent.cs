namespace Nethra.Domain.Entities;

public class Agent
{
    public static readonly TimeSpan ConnectedWindow = TimeSpan.FromSeconds(30);

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; init; }
    public Guid NetworkId { get; set; }
    public DateTimeOffset RegisteredAt { get; init; }
    public DateTimeOffset LastHeartbeatAt { get; set; }

    public bool IsConnected(DateTimeOffset now) => now - LastHeartbeatAt < ConnectedWindow;
}
