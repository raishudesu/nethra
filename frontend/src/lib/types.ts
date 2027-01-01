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
};

export type AlertType = "NewDevice" | "UntrustedOnline" | "DeviceGone";
export type Alert = {
  id: string;
  deviceId: string;
  deviceName: string;
  ipAddress: string;
  type: AlertType;
  createdAt: string;
  readAt: string | null;
};

export type SpeedTest = { scanId: string; measuredAt: string; downloadMbps: number; uploadMbps: number; latencyMs: number };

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
