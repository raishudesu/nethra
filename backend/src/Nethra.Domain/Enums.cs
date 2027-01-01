namespace Nethra.Domain;

public enum DeviceStatus { Online, Offline }

public enum TrustStatus { Unknown, Trusted, Untrusted }

public enum DetectedType { Router, Phone, Computer, TV, Speaker, Printer, Camera, Console, Storage, SmartHome }

public enum ScanType { Quick, Full, Services, SpeedTest }

public enum ScanStatus { Pending, Running, Completed, Failed, Cancelled }

public enum ScanTrigger { Scheduled, Manual }

public enum DiscoverySource { Arp, Icmp, Mdns, Ssdp }

public enum AlertType { NewDevice, UntrustedOnline, DeviceGone, InternetDown, NewOpenPorts, RouterChanged }

/// <summary>The part of the connection that failed, from the mildest to the worst.</summary>
public enum OutageKind { Dns, Internet, Router }

public enum DeviceEventType { Discovered, Online, Offline, IpChanged, TrustChanged }
