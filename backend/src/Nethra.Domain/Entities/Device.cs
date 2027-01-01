namespace Nethra.Domain.Entities;

public class Device
{
    public const int MissesBeforeIpChange = 3;

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid NetworkId { get; init; }
    public required string MacAddress { get; init; }
    public required string IpAddress { get; set; }
    public string? Hostname { get; set; }
    public string? FriendlyName { get; set; }
    public string? DeviceType { get; set; }
    public string? Note { get; set; }
    public List<string> Tags { get; set; } = [];
    public string? AdvertisedName { get; private set; }
    public string? Model { get; private set; }
    public string? AdvertisedManufacturer { get; private set; }

    /// <summary>The mDNS service types and SSDP device types it announces.</summary>
    public List<string> AdvertisedServices { get; private set; } = [];
    public List<int> OpenTcpPorts { get; private set; } = [];
    public DateTimeOffset? ServicesInspectedAt { get; private set; }

    /// <summary>The open ports of the latest inspection that completed. Null before the first one.</summary>
    public List<int>? BaselineTcpPorts { get; private set; }
    public DeviceStatus Status { get; private set; }
    public TrustStatus TrustStatus { get; private set; }
    public DateTimeOffset FirstSeenAt { get; init; }
    public DateTimeOffset LastSeenAt { get; private set; }
    public Guid LastSeenScanId { get; private set; }
    public List<DiscoverySource> LastDiscoverySources { get; private set; } = [];
    public int MissedCycles { get; private set; }
    public int CurrentIpMisses { get; private set; }
    public List<DeviceAddress> Addresses { get; } = [];
    public List<DeviceEvent> Events { get; } = [];

    public static Device Discover(Guid networkId, string macAddress, string ipAddress, DateTimeOffset at)
    {
        var device = new Device { NetworkId = networkId, MacAddress = macAddress, IpAddress = ipAddress, FirstSeenAt = at };
        device.Addresses.Add(new DeviceAddress { IpAddress = ipAddress, FirstSeenAt = at, LastSeenAt = at });
        device.AddEvent(DeviceEventType.Discovered, ipAddress, at);
        return device;
    }

    /// <summary>Records a sighting. Needs <see cref="Addresses"/> loaded.</summary>
    public void Observe(
        Guid scanId, IReadOnlyList<string> ipAddresses, string? hostname, List<DiscoverySource> sources, DateTimeOffset at)
    {
        if (Status == DeviceStatus.Offline)
        {
            Status = DeviceStatus.Online;
            AddEvent(DeviceEventType.Online, null, at);
        }

        LastSeenAt = at;
        LastSeenScanId = scanId;
        LastDiscoverySources = sources;
        MissedCycles = 0;
        Hostname = hostname ?? Hostname;
        ObserveAddresses(ipAddresses, at);
    }

    /// <summary>Stores what the device says about itself. Discovery often misses an answer, so nothing missing erases a stored value.</summary>
    public void StoreAdvertised(string? name, string? model, string? manufacturer, List<string> services)
    {
        AdvertisedName = name ?? AdvertisedName;
        Model = model ?? Model;
        AdvertisedManufacturer = manufacturer ?? AdvertisedManufacturer;
        if (services.Count > 0)
            AdvertisedServices = services;
    }

    public void StoreServices(List<int> openTcpPorts, DateTimeOffset at)
    {
        OpenTcpPorts = openTcpPorts;
        ServicesInspectedAt = at;
    }

    /// <summary>Makes the stored ports the new baseline, and returns those that the old one did not have. The first inspection has none.</summary>
    public List<int> CompleteInspection()
    {
        List<int> added = BaselineTcpPorts is null ? [] : [.. OpenTcpPorts.Except(BaselineTcpPorts).Order()];
        BaselineTcpPorts = [.. OpenTcpPorts];
        return added;
    }

    /// <summary>Counts one completed scan that did not find this device.</summary>
    public void MissCycle(DateTimeOffset now, int offlineThreshold)
    {
        if (Status == DeviceStatus.Online && ++MissedCycles >= offlineThreshold)
        {
            Status = DeviceStatus.Offline;
            AddEvent(DeviceEventType.Offline, null, now);
        }
    }

    public void SetTrust(TrustStatus trustStatus, DateTimeOffset now)
    {
        if (trustStatus == TrustStatus)
            return;

        AddEvent(DeviceEventType.TrustChanged, $"{TrustStatus} -> {trustStatus}", now);
        TrustStatus = trustStatus;
    }

    private void ObserveAddresses(IReadOnlyList<string> ipAddresses, DateTimeOffset at)
    {
        var current = LatestStay(IpAddress)!;
        string? newAddress = null;
        foreach (var ip in ipAddresses)
        {
            // An address last seen before the current one appeared was given up, so this is a new stay.
            // Otherwise the device holds both addresses at once.
            if (LatestStay(ip) is { } stay && stay.LastSeenAt >= current.FirstSeenAt)
            {
                stay.LastSeenAt = at;
                continue;
            }

            Addresses.Add(new DeviceAddress { IpAddress = ip, FirstSeenAt = at, LastSeenAt = at });
            newAddress ??= ip;
        }

        if (ipAddresses.Contains(IpAddress))
        {
            CurrentIpMisses = 0;
        }
        // A scan can miss one address of a multi-address device. Only a brand new address proves a change
        // at once; falling back to another held address takes several scans, or the two would alternate.
        else if (newAddress is not null || ++CurrentIpMisses >= MissesBeforeIpChange)
        {
            var next = newAddress ?? ipAddresses[0];
            AddEvent(DeviceEventType.IpChanged, $"{IpAddress} -> {next}", at);
            IpAddress = next;
            CurrentIpMisses = 0;
        }
    }

    private DeviceAddress? LatestStay(string ipAddress) =>
        Addresses.Where(a => a.IpAddress == ipAddress).MaxBy(a => a.LastSeenAt);

    private void AddEvent(DeviceEventType type, string? detail, DateTimeOffset at) =>
        Events.Add(new DeviceEvent { DeviceId = Id, Type = type, Detail = detail, OccurredAt = at });
}
