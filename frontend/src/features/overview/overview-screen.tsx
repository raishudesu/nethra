"use client";

import type { ReactNode } from "react";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import { EventList } from "../devices/event-list";
import { useDevices } from "../devices/queries";
import { UnknownDevices } from "../devices/review-list";
import { RouterNotice } from "../security/router-panel";
import { ScanControls } from "../scans/scan-controls";
import { NetworkActivity } from "./activity";
import { AddressMap } from "./address-map";
import { DeviceTypes } from "./device-types";
import { useOverview } from "./queries";

function Count({ label, value, mark }: { label: string; value: number; mark?: ReactNode }) {
  return (
    <div className="flex flex-col-reverse">
      <dt className="flex items-center gap-1.5 text-dim">{mark}{label}</dt>
      <dd className="font-mono text-3xl leading-tight">{value}</dd>
    </div>
  );
}

export function OverviewScreen() {
  const overview = useOverview();
  const devices = useDevices();

  return (
    <QueryView query={overview}>
      {({ network, agent, activeScan, recentEvents, ...counts }) => (
        <>
          {network && <RouterNotice />}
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

            <NetworkActivity />
            <DeviceTypes />

            <UnknownDevices />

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
