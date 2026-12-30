import type { Device, DeviceStatus, TrustStatus } from "../../lib/types.ts";

export const deviceName = (device: Device) => device.friendlyName ?? device.hostname ?? device.macAddress;

export type DeviceFilter = { text: string; status: DeviceStatus | ""; trust: TrustStatus | "" };

export function filterDevices(devices: Device[], { text, status, trust }: DeviceFilter): Device[] {
  const words = text.toLowerCase().split(/\s+/).filter(Boolean);
  return devices.filter((device) => {
    if (status && device.status !== status) return false;
    if (trust && device.trustStatus !== trust) return false;
    const mac = device.macAddress;
    const haystack = [
      device.friendlyName, device.hostname, device.ipAddress, device.manufacturer, device.deviceType,
      mac, mac.replaceAll(":", "-"), mac.replaceAll(":", ""),
    ].join("\n").toLowerCase();
    return words.every((word) => haystack.includes(word));
  });
}
