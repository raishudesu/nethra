"use client";

import { ErrorText } from "@/components/ui";
import type { Scan } from "@/lib/types";
import { useCancelScan, useStartScan } from "./queries";
import { ScanDuration } from "./scan-duration";
import { TargetDevice } from "./target-device";

export function ActiveScan({ scan, onCancel }: { scan: Scan; onCancel: () => void }) {
  const cancel = useCancelScan();
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="min-w-0">
          <span role="status" className="block font-semibold wrap-anywhere">
            {scan.scanType === "Services" ? <>Port inspection of <TargetDevice id={scan.targetDeviceId} /></> : `${scan.scanType} scan`}
            {scan.status === "Running" ? " is running" : " is waiting for the agent"}
          </span>
          <span className="text-dim">
            {scan.trigger}
            {scan.startedAt && <>, <ScanDuration scan={scan} /></>}
            {scan.attempts > 1 && `, attempt ${scan.attempts}`}
          </span>
        </p>
        <button type="button" className="btn" disabled={cancel.isPending} onClick={() => { onCancel(); cancel.mutate(scan.id); }}>
          {cancel.isPending ? "Cancelling…" : scan.scanType === "Services" ? "Cancel inspection" : "Cancel scan"}
        </button>
      </div>
      <ErrorText error={cancel.error} />
    </>
  );
}

export function ScanControls({ activeScan, agentConnected, hasNetwork }: { activeScan: Scan | null; agentConnected: boolean; hasNetwork: boolean }) {
  const start = useStartScan();
  return (
    <>
      {activeScan ? (
        <ActiveScan scan={activeScan} onCancel={start.reset} />
      ) : (
        <>
          <div className="flex flex-wrap gap-2">
            {(["Quick", "Full"] as const).map((type) => (
              <button
                key={type} type="button" className={`btn ${type === "Quick" ? "btn-primary" : ""}`} disabled={start.isPending || !hasNetwork}
                onClick={() => start.mutate(type)}
              >
                {type} scan
              </button>
            ))}
          </div>
          <p className="mt-2 text-dim">
            {!hasNetwork
              ? "You can scan after the scanner agent has started once."
              : agentConnected
                ? "Quick finds devices. Full also pings them, looks up their names and listens to what they announce."
                : "The agent is disconnected. A new scan waits until it is back."}
          </p>
        </>
      )}
      <ErrorText error={start.error} />
    </>
  );
}
