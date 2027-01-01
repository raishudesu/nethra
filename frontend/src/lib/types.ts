// Mirrors docs/api-contracts.md. Newer fields are optional, because an older API can still be running during an upgrade.
export type DeviceStatus = "Online" | "Offline";
export type TrustStatus = "Unknown" | "Trusted" | "Untrusted";
export type DetectedType =
  | "Router" | "Phone" | "Computer" | "TV" | "Speaker" | "Printer" | "Camera" | "Console" | "Storage" | "SmartHome";
export type ScanType = "Quick" | "Full" | "Services" | "SpeedTest";
export type ScanStatus = "Pending" | "Running" | "Completed" | "Failed" | "Cancelled";
export type ScanTrigger = "Scheduled" | "Manual";
export type DiscoverySource = "Arp" | "Icmp" | "Mdns" | "Ssdp";
export type DeviceEventType = "Discovered" | "Online" | "Offline" | "IpChanged" | "TrustChanged";

export type Device = {
  id: string;
  macAddress: string;
  isRandomizedMac: boolean;
  ipAddress: string | null;
  hostname: string | null;
  friendlyName: string | null;
  manufacturer: string | null;
  deviceType: string | null;
  isGateway: boolean;
  advertisedName?: string | null;
  model?: string | null;
  detectedType?: DetectedType | null;
  openTcpPorts?: number[];
  note?: string | null;
  tags?: string[];
  status: DeviceStatus;
  trustStatus: TrustStatus;
  firstSeenAt: string;
  lastSeenAt: string;
};

export type DeviceDetail = Device & {
  addresses: { ipAddress: string; firstSeenAt: string; lastSeenAt: string }[];
  lastDiscoverySources: DiscoverySource[];
  detectedTypeReason?: string | null;
  advertisedServices?: string[];
};

export type DeviceServices = {
  inspectedAt: string | null;
  services: { port: number; protocol: string; serviceName: string | null }[];
};

export type DeviceEvent = {
  id: string;
  deviceId: string;
  deviceName: string;
  type: DeviceEventType;
  detail: string | null;
  occurredAt: string;
};

export type Scan = {
  id: string;
  scanType: ScanType;
  trigger: ScanTrigger;
  status: ScanStatus;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  deviceCount: number | null;
  attempts: number;
  error: string | null;
  targetDeviceId?: string | null;
  sources?: DiscoverySource[] | null;
};

export type Settings = {
  quickScanSeconds: number;
  fullScanSeconds: number;
  offlineThreshold: number;
  goneAfterHours: number;
  serviceInspectionEnabled: boolean;
  connectionMonitorEnabled: boolean;
  /** 0 is never. */
  speedTestHours: number;
  /** 0 keeps everything. */
  historyDays: number;
};

export type AlertType = "NewDevice" | "UntrustedOnline" | "DeviceGone" | "InternetDown" | "NewOpenPorts" | "RouterChanged";
export type Alert = {
  id: string;
  /** These three are null when the alert is about the network itself. */
  deviceId: string | null;
  deviceName: string | null;
  ipAddress: string | null;
  type: AlertType;
  /** The ports of NewOpenPorts as "23, 445", or the MAC address of RouterChanged. */
  detail?: string | null;
  createdAt: string;
  readAt: string | null;
};

/** Another network with the same address range: another place, or this home before it got a new router. */
export type EarlierNetwork = { id: string; name: string; devices: number; sharedDevices: number; lastSeenAt: string };
export type Router = {
  ipAddress: string;
  macAddress: string | null;
  isAccepted: boolean;
  acceptedMacAddresses: string[];
  earlierNetworks: EarlierNetwork[];
};

export type OutageKind = "Dns" | "Internet" | "Router";
export type Outage = { id: string; kind: OutageKind; startedAt: string; endedAt: string | null };

/** The median latency of each target in milliseconds, and how many samples got no answer. */
export type ConnectionHour = {
  start: string;
  samples: number;
  gatewayMs: number | null;
  gatewayLost: number;
  internetMs: number | null;
  internetLost: number;
  dnsMs: number | null;
  dnsLost: number;
};

export type Connection = {
  enabled: boolean;
  latest: { measuredAt: string; gatewayMs: number | null; internetMs: number | null; dnsMs: number | null; failure: OutageKind | null } | null;
  hours: ConnectionHour[];
  outages: Outage[];
};

export type SpeedTest = { scanId: string; measuredAt: string; downloadMbps: number; uploadMbps: number; latencyMs: number; trigger?: ScanTrigger };

/** One hour of completed scans. */
export type Activity = { start: string; scans: number; devices: number };
export type DeviceActivity = { start: string; scans: number; seen: number };

export type Overview = {
  totalDevices: number;
  onlineDevices: number;
  offlineDevices: number;
  unknownDevices: number;
  network: { id: string; name: string; subnet: string; gatewayIp: string } | null;
  agent: { id: string; name: string; connected: boolean; lastHeartbeatAt: string } | null;
  activeScan: Scan | null;
  serviceInspectionEnabled?: boolean;
  recentEvents: DeviceEvent[];
};

export type ToolType = "Ping" | "Traceroute" | "DnsLookup" | "WakeOnLan" | "Wifi";
export type DnsRecordType = "A" | "AAAA" | "CNAME" | "MX" | "NS" | "TXT";
/** The records come from a DNS server, so they are untrusted text. */
export type DnsAnswer = {
  server: string | null;
  outcome: "Answered" | "NotFound" | "Truncated" | "Failed" | "NoAnswer";
  ms: number | null;
  records: string[];
};
export type ToolHop = { address: string | null; ms: number | null };
export type WifiBand = "Ghz2" | "Ghz5" | "Ghz6";
export type WifiSecurity = "Unknown" | "Open" | "EnhancedOpen" | "Wep" | "Wpa" | "Wpa2" | "Wpa2Wpa3" | "Wpa3" | "Enterprise";
/** One access point. The name is untrusted text, and null for a hidden network. */
export type WifiNetwork = {
  name: string | null;
  signalDbm: number;
  band: WifiBand;
  channel: number;
  widthMhz: number | null;
  security: WifiSecurity;
  isConnected: boolean;
  /** It has the name of the network that the PC is connected to. */
  isOwn: boolean;
};
export type WifiConnection = {
  name: string | null;
  signalDbm: number | null;
  band: WifiBand | null;
  channel: number | null;
  widthMhz: number | null;
  receiveMbps: number;
  sendMbps: number;
  generation: number | null;
  security: WifiSecurity;
};
export type WifiReport = {
  state: "Ready" | "Off" | "NoAdapter" | "Refused";
  connection: WifiConnection | null;
  /** False when the PC reaches the home network in another way, such as a cable. */
  carriesNetwork: boolean;
  scannedAt: string | null;
  /** Null when the adapter could not scan yet. */
  nearby: WifiNetwork[] | null;
};
export type ToolRun = {
  id: string;
  type: ToolType;
  target: string;
  recordType: DnsRecordType | null;
  status: "Pending" | "Running" | "Completed" | "Failed";
  createdAt: string;
  error: string | null;
  /** Only the fields of the tool are set. In dns, the first answer is from the DNS server of the PC and the second from 1.1.1.1. */
  result: {
    address: string | null;
    pings: (number | null)[] | null;
    hops: ToolHop[] | null;
    reached: boolean;
    dns: DnsAnswer[] | null;
    wifi: WifiReport | null;
  } | null;
};

export type WifiPasswordsStatus = { enabled: boolean; paired: boolean; connected: boolean; outdated: boolean };

export type SavedNetwork = {
  id: string;
  name: string | null;
  /** The exact name for a QR code. Null when it is not plain text. */
  ssid: string | null;
  security: Exclude<WifiSecurity, "Wpa2Wpa3">;
  isHidden: boolean;
};
