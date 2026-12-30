namespace Nethra.Domain;

public enum DeviceStatus { Online, Offline }

public enum TrustStatus { Unknown, Trusted, Untrusted }

public enum ScanType { Quick, Full }

public enum ScanStatus { Pending, Running, Completed, Failed, Cancelled }

public enum ScanTrigger { Scheduled, Manual }

public enum DiscoverySource { Arp, Icmp }

public enum DeviceEventType { Discovered, Online, Offline, IpChanged, TrustChanged }
