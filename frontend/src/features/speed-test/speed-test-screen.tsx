"use client";

import Link from "next/link";
import { Empty, ErrorText, Panel, QueryView, Time } from "@/components/ui";
import type { Overview } from "@/lib/types";
import { useOverview } from "../overview/queries";
import { useScans } from "../scans/queries";
import { ActiveScan } from "../scans/scan-controls";
import { useSpeedTests, useStartSpeedTest } from "./queries";

const format = (value: number) => value.toLocaleString(undefined, { maximumFractionDigits: value < 10 ? 1 : 0 });

function Start({ overview: { activeScan, agent, network } }: { overview: Overview }) {
  const start = useStartSpeedTest();
  const scans = useScans();
  const last = scans.data?.find((scan) => scan.scanType === "SpeedTest");
  if (activeScan?.scanType === "SpeedTest") return <ActiveScan scan={activeScan} onCancel={start.reset} />;
  return (
    <>
      <button type="button" className="btn btn-primary" disabled={!network || activeScan !== null || start.isPending} onClick={() => start.mutate()}>
        {start.isPending ? "Starting…" : "Start speed test"}
      </button>
      <p className="mt-2 max-w-prose text-dim">
        {!network
          ? "You can test after the scanner agent has started once."
          : activeScan
            ? "A scan is active. You can test when it has finished."
            : agent?.connected
              ? "Takes about 20 seconds and uses the connection fully, which can be several hundred megabytes on a fast line."
              : "The agent is disconnected. A test waits until it is back."}
      </p>
      <p className="mt-2 max-w-prose text-dim">
        The PC with the scanner agent exchanges test data with speed.cloudflare.com, so Cloudflare sees your public IP address. You can let Nethra start tests by itself in the <Link href="/settings" className="link">settings</Link>.
      </p>
      <div role="status">
        {last?.status === "Failed" && <p className="mt-2 text-bad wrap-anywhere">The last test failed. {last.error}</p>}
        {last?.status === "Cancelled" && <p className="mt-2">The last test was cancelled.</p>}
      </div>
      <ErrorText error={start.error} />
    </>
  );
}

export function SpeedTestScreen() {
  const overview = useOverview();
  const tests = useSpeedTests();
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Speed test</h1>
      <Panel title="Test now" className="mb-4">
        <QueryView query={overview}>{(data) => <div className="p-4"><Start overview={data} /></div>}</QueryView>
      </Panel>
      <Panel title="Results" aside={<span className="text-dim">Latest 100 tests</span>}>
        <QueryView query={tests}>
          {(list) => list.length === 0 ? <Empty>No results yet.</Empty> : (
            <table className="data-table">
              <thead>
                <tr>
                  <th scope="col">Measured</th>
                  <th scope="col" className="text-right">Download, Mbps</th>
                  <th scope="col" className="text-right">Upload, Mbps</th>
                  <th scope="col" className="text-right">Latency, ms</th>
                </tr>
              </thead>
              <tbody>
                {list.map((test) => (
                  <tr key={test.scanId}>
                    <td><Time iso={test.measuredAt} />{test.trigger === "Scheduled" && <span className="text-dim"> Scheduled</span>}</td>
                    <td className="text-right font-mono">{format(test.downloadMbps)}</td>
                    <td className="text-right font-mono">{format(test.uploadMbps)}</td>
                    <td className="text-right font-mono">{format(test.latencyMs)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </QueryView>
      </Panel>
    </>
  );
}
