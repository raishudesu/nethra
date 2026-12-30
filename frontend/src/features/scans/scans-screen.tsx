"use client";

import { Fragment } from "react";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import type { ScanStatus } from "@/lib/types";
import { useOverview } from "../overview/queries";
import { useScans } from "./queries";
import { ScanControls } from "./scan-controls";
import { ScanDuration } from "./scan-duration";
import { TargetDevice } from "./target-device";

const statusStyles: Record<ScanStatus, string> = {
  Pending: "text-warn",
  Running: "font-semibold text-accent",
  Completed: "",
  Failed: "font-semibold text-bad",
  Cancelled: "text-dim",
};

export function ScansScreen() {
  const scans = useScans();
  const overview = useOverview();

  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Scans</h1>
      <Panel title="Scan now" className="mb-4">
        <QueryView query={overview}>
          {({ activeScan, agent, network }) => (
            <div className="p-4">
              <ScanControls activeScan={activeScan} agentConnected={agent?.connected ?? false} hasNetwork={network !== null} />
            </div>
          )}
        </QueryView>
      </Panel>
      <Panel title="History" aside={<span className="text-dim">Latest 100 scans</span>}>
        <QueryView query={scans}>
          {(list) => list.length === 0 ? (
            <Empty>No scans yet. Start the scanner agent. It then scans on a schedule, or you can start a scan here.</Empty>
          ) : (
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Status</th>
                  <th scope="col">Type</th>
                  <th scope="col" className="max-sm:hidden">Trigger</th>
                  <th scope="col" className="max-sm:hidden">Requested</th>
                  <th scope="col">Duration</th>
                  <th scope="col" className="text-right">Devices</th>
                </tr>
              </thead>
              <tbody>
                {list.map((scan) => (
                  <Fragment key={scan.id}>
                    <tr>
                      <td>
                        <span className="block text-dim sm:hidden"><Time iso={scan.createdAt} /></span>
                        <span className={statusStyles[scan.status]}>{scan.status}</span>
                        {scan.attempts > 1 && <span className="text-dim max-sm:block"> {scan.attempts} attempts</span>}
                      </td>
                      <td className="wrap-anywhere">
                        {scan.scanType === "Services" ? <>Port inspection of <TargetDevice id={scan.targetDeviceId} /></> : scan.scanType}
                        <span className="block text-dim sm:hidden">{scan.trigger}</span>
                      </td>
                      <td className="max-sm:hidden">{scan.trigger}</td>
                      <td className="max-sm:hidden"><Time iso={scan.createdAt} /></td>
                      <td><ScanDuration scan={scan} /></td>
                      <td className="text-right font-mono">{scan.deviceCount ?? "-"}</td>
                    </tr>
                    {scan.error && (
                      <tr className="border-t-0!">
                        <td colSpan={6} className="pt-0! wrap-anywhere"><span className="text-dim">Error:</span> {scan.error}</td>
                      </tr>
                    )}
                  </Fragment>
                ))}
              </tbody>
            </table>
          )}
        </QueryView>
      </Panel>
    </>
  );
}
