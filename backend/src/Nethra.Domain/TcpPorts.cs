namespace Nethra.Domain;

public static class TcpPorts
{
    private static readonly Dictionary<int, string> Names = new()
    {
        [21] = "FTP",
        [22] = "SSH",
        [23] = "Telnet",
        [25] = "SMTP",
        [53] = "DNS",
        [80] = "HTTP",
        [110] = "POP3",
        [139] = "NetBIOS",
        [143] = "IMAP",
        [443] = "HTTPS",
        [445] = "SMB",
        [515] = "LPD",
        [548] = "AFP",
        [554] = "RTSP",
        [631] = "IPP",
        [1400] = "Sonos control",
        [1883] = "MQTT",
        [2049] = "NFS",
        [3306] = "MySQL",
        [3389] = "RDP",
        [5000] = "UPnP or web interface",
        [5001] = "Web interface (HTTPS)",
        [5432] = "PostgreSQL",
        [5900] = "VNC",
        [6379] = "Redis",
        [7000] = "AirPlay",
        [8008] = "Google Cast",
        [8009] = "Google Cast",
        [8080] = "HTTP (alternative)",
        [8123] = "Home Assistant",
        [8443] = "HTTPS (alternative)",
        [8883] = "MQTT (TLS)",
        [9100] = "Raw printing",
        [27017] = "MongoDB",
        [32400] = "Plex",
        [49152] = "UPnP",
        [62078] = "iPhone sync",
    };

    /// <summary>Returns the usual use of the port, or null. It says nothing about what really listens there.</summary>
    public static string? FindName(int port) => Names.GetValueOrDefault(port);
}
