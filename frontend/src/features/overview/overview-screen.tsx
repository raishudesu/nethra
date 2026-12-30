"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import type { Device } from "@/lib/types";
import { deviceName, effectiveType } from "../devices/device";
import { EventList } from "../devices/event-list";
import { TypeLabel } from "../devices/labels";
import { useDevices } from "../devices/queries";
import { ScanControls } from "../scans/scan-controls";
import { AddressMap } from "./address-map";
import { useOverview } from "./queries";

function Count({ label, value, mark }: { label: string; value: number; mark?: ReactNode }) {
  return (
    <div className="flex flex-col-reverse">
      <dt className="flex items-center gap-1.5 text-dim">{mark}{label}</dt>
      <dd className="font-mono text-3xl leading-tight">{value}</dd>
    </div>
  );
}

function ReviewList({ devices }: { devices: Device[] }) {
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

export function OverviewScreen() {
  const overview = useOverview();
  const devices = useDevices();

  return (
    <QueryView query={overview}>
      {({ network, agent, activeScan, recentEvents, ...counts }) => (
        <>
          <div className="mb-4 flex flex-wrap items-baseline gap-x-4 gap-y-1">
            <h1 className="text-xl font-semibold wrap-anywhere">{network?.name ?? "Overview"}</h1>
            {network && (
              <p className="text-dim">
                <span className="font-mono">{network.subnet}</span>, gateway <span className="font-mono">{network.gatewayIp}</span>
              </p>
            )}
          </div>

          <div className="grid gap-4 lg:grid-cols-3">
            <section aria-label="Address space" className="panel min-w-0 p-4 lg:col-span-2">
              <dl className="flex flex-wrap gap-x-6 gap-y-3 sm:gap-x-8">
                <Count label="Online" value={counts.onlineDevices} mark={<span className="size-2.5 bg-accent" />} />
                <Count label="Offline" value={counts.offlineDevices} mark={<span className="size-2.5 border-2 border-dim" />} />
                <Count label="Total" value={counts.totalDevices} />
                <Count label="Unknown" value={counts.unknownDevices} />
              </dl>
              {network && devices.data && (
                <div className="mt-4">
                  <AddressMap subnet={network.subnet} devices={devices.data} />
                  <p className="mt-2 text-dim">Each cell is one address in <span className="font-mono">{network.subnet}</span>.</p>
                </div>
              )}
            </section>

            <Panel title="Scan">
              <div className="p-4">
                <ScanControls activeScan={activeScan} agentConnected={agent?.connected ?? false} hasNetwork={network !== null} />
                <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 border-t border-line pt-3">
                  <dt className="text-dim">Agent</dt>
                  <dd className="wrap-anywhere">{agent?.name ?? "Not registered"}</dd>
                  {agent && (
                    <>
                      <dt className="text-dim">State</dt>
                      <dd className={agent.connected ? "" : "font-semibold text-warn"}>{agent.connected ? "Connected" : "Disconnected"}</dd>
                      <dt className="text-dim">Last contact</dt>
                      <dd><Time iso={agent.lastHeartbeatAt} /></dd>
                    </>
                  )}
                </dl>
              </div>
            </Panel>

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

            <Panel title="Recent events" className="self-start lg:col-span-2">
              {recentEvents.length === 0 ? (
                <Empty>No events yet. New devices and changes appear here.</Empty>
              ) : (
                <EventList events={recentEvents} showDevice />
              )}
            </Panel>
          </div>
        </>
      )}
    </QueryView>
  );
}
