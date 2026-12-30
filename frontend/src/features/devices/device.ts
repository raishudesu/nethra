import type { DetectedType, Device, DeviceStatus, TrustStatus } from "../../lib/types.ts";

export const deviceName = (device: Device) =>
  device.friendlyName ?? device.advertisedName ?? device.hostname ?? device.macAddress;

const detectedTypeLabels: Partial<Record<DetectedType, string>> = { Console: "Game console", SmartHome: "Smart home" };
export const detectedTypeLabel = (type: DetectedType) => detectedTypeLabels[type] ?? type;

/** What the user typed wins over what the API detected. */
export function effectiveType(device: Device): { label: string; detected: boolean } | null {
  if (device.deviceType) return { label: device.deviceType, detected: false };
  return device.detectedType ? { label: detectedTypeLabel(device.detectedType), detected: true } : null;
}

export type DeviceFilter = { text: string; status: DeviceStatus | ""; trust: TrustStatus | "" };

export function filterDevices(devices: Device[], { text, status, trust }: DeviceFilter): Device[] {
  const words = text.toLowerCase().split(/\s+/).filter(Boolean);
  return devices.filter((device) => {
    if (status && device.status !== status) return false;
    if (trust && device.trustStatus !== trust) return false;
    const mac = device.macAddress;
    const haystack = [
      device.friendlyName, device.advertisedName, device.hostname, device.ipAddress, device.manufacturer, device.model,
      device.deviceType, device.detectedType, device.detectedType && detectedTypeLabel(device.detectedType),
      mac, mac.replaceAll(":", "-"), mac.replaceAll(":", ""),
    ].join("\n").toLowerCase();
    return words.every((word) => haystack.includes(word));
  });
}
