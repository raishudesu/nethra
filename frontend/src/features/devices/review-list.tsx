import Link from "next/link";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import type { Device } from "@/lib/types";
import { deviceName, effectiveType } from "./device";
import { TypeLabel } from "./labels";
import { useDevices } from "./queries";

export function ReviewList({ devices }: { devices: Device[] }) {
  return (
    <ul className="divide-y divide-line">
      {devices.map((device) => (
        <li key={device.id} className="flex items-baseline justify-between gap-3 px-4 py-2">
          <div className="min-w-0">
            <Link href={`/devices/${device.id}`} className="link font-medium wrap-anywhere">{deviceName(device)}</Link>
            <p className="text-dim wrap-anywhere">
              {effectiveType(device) && <><TypeLabel device={device} />, </>}
              {device.isRandomizedMac ? "Private MAC address" : (device.manufacturer ?? "Unknown manufacturer")}, first seen <Time iso={device.firstSeenAt} />
            </p>
          </div>
          <span className="shrink-0 font-mono">{device.ipAddress ?? "No IP"}</span>
        </li>
      ))}
    </ul>
  );
}

export function UnknownDevices() {
  const devices = useDevices();
  return (
    <Panel title="Unknown devices to review" className="self-start">
      <QueryView query={devices}>
        {(all) => {
          const unknown = all
            .filter((device) => device.trustStatus === "Unknown")
            .sort((a, b) => Date.parse(b.firstSeenAt) - Date.parse(a.firstSeenAt));
          if (all.length === 0) return <Empty>No devices yet. Start the scanner agent, then run a scan.</Empty>;
          if (unknown.length === 0) return <Empty>You have reviewed every device.</Empty>;
          return (
            <>
              <ReviewList devices={unknown.slice(0, 6)} />
              {unknown.length > 6 && (
                <details className="border-t border-line">
                  <summary className="cursor-pointer px-4 py-2 font-medium">Show {unknown.length - 6} more</summary>
                  <ReviewList devices={unknown.slice(6)} />
                </details>
              )}
            </>
          );
        }}
      </QueryView>
    </Panel>
  );
}
