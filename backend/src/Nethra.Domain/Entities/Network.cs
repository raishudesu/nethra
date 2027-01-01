namespace Nethra.Domain.Entities;

public class Network
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public required string Name { get; set; }
    public required string Subnet { get; set; }
    public required string GatewayIp { get; set; }

    /// <summary>The MAC address that answers for <see cref="GatewayIp"/> now, whether the user accepted it or not.</summary>
    public string? GatewayMac { get; private set; }

    /// <summary>The first router, and those that the user accepted. Several are normal when access points take turns.</summary>
    public List<string> AcceptedGatewayMacs { get; private set; } = [];
    public bool IsActive { get; set; }

    public bool IsGatewayAccepted => GatewayMac is null || AcceptedGatewayMacs.Contains(GatewayMac);

    public bool IsGateway(Device device) =>
        GatewayMac is null ? device.IpAddress == GatewayIp : device.MacAddress == GatewayMac;

    /// <summary>Returns true when the router changed to one that the user has not accepted. The first one ever is accepted.</summary>
    public bool ObserveGateway(string macAddress)
    {
        if (macAddress == GatewayMac)
            return false;
        var isFirst = GatewayMac is null;
        GatewayMac = macAddress;
        if (isFirst)
            AcceptGateway();
        return !IsGatewayAccepted;
    }

    public void AcceptGateway()
    {
        if (!IsGatewayAccepted)
            AcceptedGatewayMacs.Add(GatewayMac!);
    }
}
