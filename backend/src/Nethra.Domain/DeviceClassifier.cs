using System.Text.RegularExpressions;

namespace Nethra.Domain;

public record Detection(DetectedType Type, string Reason);

/// <summary>
/// Infers the kind of a device from strong evidence only. Google Cast, AirPlay, UPnP MediaRenderer, a UPnP
/// InternetGatewayDevice that is not the gateway, and port 554 fit several kinds, so they decide nothing.
/// </summary>
public static class DeviceClassifier
{
    // In each table the first match wins.
    private static readonly (string Pattern, DetectedType Type)[] Models =
    [
        ("Chromecast Audio|Google Home|Nest (Mini|Audio)|HomePod|AudioAccessory|Soundbar|Speaker", DetectedType.Speaker),
        (@"Chromecast|Apple ?TV|BRAVIA|\bTV\b", DetectedType.TV),
        ("iPhone", DetectedType.Phone),
        (@"^(MacBook|iMac|Macmini|Mac\d)", DetectedType.Computer),
        ("PlayStation|Xbox|Nintendo", DetectedType.Console),
        ("LaserJet|OfficeJet|DeskJet|EcoTank|PIXMA", DetectedType.Printer),
        (@"DiskStation|RackStation|\bNAS\b", DetectedType.Storage),
        (@"\bCamera\b", DetectedType.Camera),
    ];

    // A trailing colon leaves the version of a UPnP type open.
    private static readonly (string Service, DetectedType Type, string Reason)[] Services =
    [
        ("_ipp._tcp", DetectedType.Printer, "Announces a printing service"),
        ("_ipps._tcp", DetectedType.Printer, "Announces a printing service"),
        ("_printer._tcp", DetectedType.Printer, "Announces a printing service"),
        ("_pdl-datastream._tcp", DetectedType.Printer, "Announces a printing service"),
        ("urn:schemas-upnp-org:device:Printer:", DetectedType.Printer, "Announces a UPnP printer"),
        ("urn:schemas-upnp-org:device:DigitalSecurityCamera:", DetectedType.Camera, "Announces a UPnP security camera"),
        ("_axis-video._tcp", DetectedType.Camera, "Announces Axis video"),
        ("_androidtvremote2._tcp", DetectedType.TV, "Announces the Android TV remote service"),
        ("urn:schemas-upnp-org:device:ZonePlayer:", DetectedType.Speaker, "Announces a Sonos player"),
        ("_hap._tcp", DetectedType.SmartHome, "Announces HomeKit"),
        ("_hue._tcp", DetectedType.SmartHome, "Announces Philips Hue"),
        ("_shelly._tcp", DetectedType.SmartHome, "Announces Shelly"),
        ("_esphomelib._tcp", DetectedType.SmartHome, "Announces ESPHome"),
    ];

    private static readonly (int Port, DetectedType Type)[] Ports =
        [(9100, DetectedType.Printer), (631, DetectedType.Printer)];

    private static readonly (string Prefix, DetectedType Type, string Reason)[] Manufacturers =
    [
        ("Nintendo", DetectedType.Console, "Made by"),
        ("Sony Interactive Entertainment", DetectedType.Console, "Made by"),
        ("Espressif", DetectedType.SmartHome, "Uses a network chip made by"),
        ("Tuya", DetectedType.SmartHome, "Uses a network chip made by"),
    ];

    public static Detection? Detect(
        bool isGateway, IReadOnlyCollection<string> services, string? model, IReadOnlyCollection<int> openTcpPorts, string? manufacturer)
    {
        if (isGateway)
            return new Detection(DetectedType.Router, "Is the network gateway");

        // The model names the product itself, while many kinds of products can share a service.
        foreach (var (pattern, type) in Models)
        {
            if (model is not null && Regex.IsMatch(model, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                return new Detection(type, $"Reports the model {model}");
        }

        foreach (var (service, type, reason) in Services)
        {
            if (services.Any(s => service.EndsWith(':')
                    ? s.StartsWith(service, StringComparison.OrdinalIgnoreCase)
                    : s.Equals(service, StringComparison.OrdinalIgnoreCase)))
                return new Detection(type, reason);
        }

        foreach (var (port, type) in Ports)
        {
            if (openTcpPorts.Contains(port))
                return new Detection(type, $"Has port {port} open ({TcpPorts.FindName(port)})");
        }

        foreach (var (prefix, type, reason) in Manufacturers)
        {
            if (manufacturer?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true)
                return new Detection(type, $"{reason} {manufacturer}");
        }

        return null;
    }
}
