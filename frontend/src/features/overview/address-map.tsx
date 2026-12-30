import { ipToNumber, subnetRange } from "@/lib/ip";
import type { Device } from "@/lib/types";
import { deviceName } from "../devices/device";

/** One cell per address in the subnet. The device table holds the same data for screen readers. */
export function AddressMap({ subnet, devices }: { subnet: string; devices: Device[] }) {
  const { start, size } = subnetRange(subnet);
  const used = new Map<number, Device>();
  for (const device of devices) {
    if (!device.ipAddress) continue;
    const offset = ipToNumber(device.ipAddress) - start;
    // An address can be reused: the online device owns it now.
    if (used.get(offset)?.status !== "Online") used.set(offset, device);
  }

  return (
    <div
      role="img"
      aria-label={`Map of the addresses in ${subnet}. The Devices page lists the same devices.`}
      className="grid gap-px sm:gap-0.5"
      style={{ gridTemplateColumns: `repeat(${Math.min(size, 32)}, minmax(0, 1fr))` }}
    >
      {Array.from({ length: size }, (_, offset) => {
        const device = used.get(offset);
        return (
          <span
            key={offset}
            title={device && `${device.ipAddress} ${deviceName(device)}, ${device.status.toLowerCase()}`}
            className={`h-2.5 sm:h-4 ${
              !device ? "bg-line/45" : device.status === "Online" ? "bg-accent" : "border-2 border-dim"
            }`}
          />
        );
      })}
    </div>
  );
}
