import Link from "next/link";
import { Time } from "@/components/ui";
import type { DeviceEvent, DeviceEventType } from "@/lib/types";

const labels: Record<DeviceEventType, string> = {
  Discovered: "Discovered",
  Online: "Came online",
  Offline: "Went offline",
  IpChanged: "IP changed",
  TrustChanged: "Trust changed",
};

export function EventList({ events, showDevice = false }: { events: DeviceEvent[]; showDevice?: boolean }) {
  return (
    <ul className="divide-y divide-line">
      {events.map((event) => (
        <li key={event.id} className="grid grid-cols-[6.5rem_1fr] gap-x-3 px-4 py-1.5">
          <span className="text-dim"><Time iso={event.occurredAt} /></span>
          <span className="flex min-w-0 flex-wrap gap-x-3">
            {showDevice && <Link href={`/devices/${event.deviceId}`} className="link font-medium wrap-anywhere">{event.deviceName}</Link>}
            <span>{labels[event.type]}</span>
            {event.detail && <span className="font-mono text-dim wrap-anywhere">{event.detail}</span>}
          </span>
        </li>
      ))}
    </ul>
  );
}
