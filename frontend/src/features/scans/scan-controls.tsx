"use client";

import { ErrorText } from "@/components/ui";
import type { Scan } from "@/lib/types";
import { useCancelScan, useStartScan } from "./queries";
import { ScanDuration } from "./scan-duration";

export function ScanControls({ activeScan, agentConnected, hasNetwork }: { activeScan: Scan | null; agentConnected: boolean; hasNetwork: boolean }) {
  const start = useStartScan();
  const cancel = useCancelScan();

  return (
    <>
      {activeScan ? (
        <div className="flex flex-wrap items-center justify-between gap-3">
          <p>
            <span role="status" className="block font-semibold">
              {activeScan.scanType} scan {activeScan.status === "Running" ? "is running" : "is waiting for the agent"}
            </span>
            <span className="text-dim">
              {activeScan.trigger}
              {activeScan.startedAt && <>, <ScanDuration scan={activeScan} /></>}
              {activeScan.attempts > 1 && `, attempt ${activeScan.attempts}`}
            </span>
          </p>
          <button type="button" className="btn" disabled={cancel.isPending} onClick={() => { start.reset(); cancel.mutate(activeScan.id); }}>
            {cancel.isPending ? "Cancelling…" : "Cancel scan"}
          </button>
        </div>
      ) : (
        <>
          <div className="flex flex-wrap gap-2">
            {(["Quick", "Full"] as const).map((type) => (
              <button
                key={type} type="button" className={`btn ${type === "Quick" ? "btn-primary" : ""}`} disabled={start.isPending || !hasNetwork}
                onClick={() => { cancel.reset(); start.mutate(type); }}
              >
                {type} scan
              </button>
            ))}
          </div>
          <p className="mt-2 text-dim">
            {!hasNetwork
              ? "You can scan after the scanner agent has started once."
              : agentConnected
                ? "Quick finds devices. Full also pings them and looks up their names."
                : "The agent is disconnected. A new scan waits until it is back."}
          </p>
        </>
      )}
      <ErrorText error={start.error ?? cancel.error} />
    </>
  );
}
