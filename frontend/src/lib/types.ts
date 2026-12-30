// Mirrors docs/api-contracts.md.
export type DeviceStatus = "Online" | "Offline";
export type TrustStatus = "Unknown" | "Trusted" | "Untrusted";
export type ScanType = "Quick" | "Full";
export type ScanStatus = "Pending" | "Running" | "Completed" | "Failed" | "Cancelled";
export type ScanTrigger = "Scheduled" | "Manual";
export type DiscoverySource = "Arp" | "Icmp";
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
  status: DeviceStatus;
  trustStatus: TrustStatus;
  firstSeenAt: string;
  lastSeenAt: string;
};

export type DeviceDetail = Device & {
  addresses: { ipAddress: string; firstSeenAt: string; lastSeenAt: string }[];
  lastDiscoverySources: DiscoverySource[];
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
};

export type Overview = {
  totalDevices: number;
  onlineDevices: number;
  offlineDevices: number;
  unknownDevices: number;
  network: { id: string; name: string; subnet: string; gatewayIp: string } | null;
  agent: { id: string; name: string; connected: boolean; lastHeartbeatAt: string } | null;
  activeScan: Scan | null;
  recentEvents: DeviceEvent[];
};
