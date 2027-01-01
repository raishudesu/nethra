"use client";

import Link from "next/link";
import { Empty, Panel, QueryView } from "@/components/ui";
import { deviceName } from "../devices/device";
import { StatusLabel, TrustLabel } from "../devices/labels";
import { useDevices } from "../devices/queries";
import { ReviewList, UnknownDevices } from "../devices/review-list";
import { PortsToCheck } from "./ports-to-check";
import { RouterPanel } from "./router-panel";

export function SecurityScreen() {
  const devices = useDevices();
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Security</h1>
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <Panel title="Untrusted devices">
          <QueryView query={devices}>
            {(all) => {
              const untrusted = all.filter((device) => device.trustStatus === "Untrusted");
              return untrusted.length === 0
                ? <Empty>You have marked no device as untrusted.</Empty>
                : <ReviewList devices={untrusted} />;
            }}
          </QueryView>
        </Panel>
        <UnknownDevices />
        <RouterPanel />
        <PortsToCheck />
        <Panel title="Open ports" className="lg:col-span-2">
          <QueryView query={devices}>
            {(all) => {
              const open = all.filter((device) => device.openTcpPorts?.length);
              if (open.length === 0) return <Empty>No open ports found. Nethra only knows the ports of devices you have inspected from their own page.</Empty>;
              return (
                <table className="data-table">
                  <thead><tr><th scope="col">Device</th><th scope="col">Status</th><th scope="col">Trust</th><th scope="col">Open TCP ports</th></tr></thead>
                  <tbody>
                    {open.map((device) => (
                      <tr key={device.id}>
                        <td className="wrap-anywhere"><Link href={`/devices/${device.id}`} className="link">{deviceName(device)}</Link></td>
                        <td><StatusLabel status={device.status} /></td>
                        <td><TrustLabel trust={device.trustStatus} /></td>
                        <td className="font-mono">{device.openTcpPorts!.join(", ")}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              );
            }}
          </QueryView>
        </Panel>
      </div>
    </>
  );
}
