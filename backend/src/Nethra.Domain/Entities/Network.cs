namespace Nethra.Domain.Entities;

public class Network
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public required string Subnet { get; set; }
    public required string GatewayIp { get; set; }
    public string? GatewayMac { get; set; }
    public bool IsActive { get; set; }

    public bool IsGateway(Device device) =>
        GatewayMac is null ? device.IpAddress == GatewayIp : device.MacAddress == GatewayMac;
}
