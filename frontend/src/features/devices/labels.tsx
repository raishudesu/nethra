import type { Device, DeviceStatus, DiscoverySource, TrustStatus } from "@/lib/types";
import { effectiveType } from "./device";

export const sourceLabels: Record<DiscoverySource, string> = { Arp: "ARP", Icmp: "ICMP (ping)", Mdns: "mDNS (Bonjour)", Ssdp: "SSDP (UPnP)" };

export function StatusLabel({ status }: { status: DeviceStatus }) {
  const online = status === "Online";
  return (
    <span className={`inline-flex items-center gap-1.5 whitespace-nowrap ${online ? "" : "text-dim"}`}>
      <span aria-hidden="true" className={`size-2.5 ${online ? "bg-accent" : "border-2 border-dim"}`} />
      {status}
    </span>
  );
}

const trustStyles = {
  Trusted: "text-dim",
  Unknown: "font-semibold text-warn",
  Untrusted: "font-semibold text-bad",
};

export function TrustLabel({ trust }: { trust: TrustStatus }) {
  return <span className={trustStyles[trust]}>{trust}</span>;
}

export function TypeLabel({ device }: { device: Device }) {
  const type = effectiveType(device);
  if (!type) return <span className="text-dim">Not set</span>;
  return <>{type.label}{type.detected && <span className="text-dim"> (detected)</span>}</>;
}
