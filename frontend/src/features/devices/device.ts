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

/** The number of devices of each type, the largest first. Devices without a type come last. */
export function countTypes(devices: Device[]): { label: string; count: number }[] {
  const counts = new Map<string, { label: string; count: number }>();
  let unknown = 0;
  for (const device of devices) {
    const label = effectiveType(device)?.label;
    if (!label) {
      unknown++;
      continue;
    }
    // A typed "tv" is the same type as a detected "TV".
    const entry = counts.get(label.toLowerCase()) ?? { label, count: 0 };
    entry.count++;
    counts.set(label.toLowerCase(), entry);
  }
  const types = [...counts.values()].sort((a, b) => b.count - a.count || a.label.localeCompare(b.label));
  return unknown ? [...types, { label: "Not known", count: unknown }] : types;
}

export type DeviceFilter = { text: string; status: DeviceStatus | ""; trust: TrustStatus | ""; tag: string };

/** Every tag in use, once for each spelling, in order. */
export const allTags = (devices: Device[]): string[] =>
  [...new Set(devices.flatMap((device) => device.tags ?? []))].sort((a, b) => a.localeCompare(b));

export const splitTags = (text: string): string[] => text.split(",").map((tag) => tag.trim()).filter(Boolean);

export function filterDevices(devices: Device[], { text, status, trust, tag }: DeviceFilter): Device[] {
  const words = text.toLowerCase().split(/\s+/).filter(Boolean);
  return devices.filter((device) => {
    if (status && device.status !== status) return false;
    if (trust && device.trustStatus !== trust) return false;
    if (tag && !device.tags?.some((own) => own.toLowerCase() === tag.toLowerCase())) return false;
    const mac = device.macAddress;
    const haystack = [
      device.friendlyName, device.advertisedName, device.hostname, device.ipAddress, device.manufacturer, device.model,
      device.deviceType, device.detectedType, device.detectedType && detectedTypeLabel(device.detectedType),
      mac, mac.replaceAll(":", "-"), mac.replaceAll(":", ""),
      device.note, ...(device.tags ?? []),
    ].join("\n").toLowerCase();
    return words.every((word) => haystack.includes(word));
  });
}
