"use client";

import { useState } from "react";
import { ErrorText } from "@/components/ui";
import type { DiscoverySource, Scan } from "@/lib/types";
import { sourceLabels } from "../devices/labels";
import { useCancelScan, useStartScan } from "./queries";
import { ScanDuration } from "./scan-duration";
import { ScanLabel } from "./scan-label";

export function ActiveScan({ scan, onCancel }: { scan: Scan; onCancel: () => void }) {
  const cancel = useCancelScan();
  return (
    <>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="min-w-0">
          <span role="status" className="block font-semibold wrap-anywhere">
            <ScanLabel scan={scan} />
            {scan.status === "Running" ? " is running" : " is waiting for the agent"}
          </span>
          <span className="text-dim">
            {scan.trigger}
            {scan.startedAt && <>, <ScanDuration scan={scan} /></>}
            {scan.attempts > 1 && `, attempt ${scan.attempts}`}
          </span>
        </p>
        <button type="button" className="btn" disabled={cancel.isPending} onClick={() => { onCancel(); cancel.mutate(scan.id); }}>
          {cancel.isPending ? "Cancelling…" : scan.scanType === "Services" ? "Cancel inspection" : scan.scanType === "SpeedTest" ? "Cancel test" : "Cancel scan"}
        </button>
      </div>
      <ErrorText error={cancel.error} />
    </>
  );
}

const choices: DiscoverySource[] = ["Icmp", "Mdns", "Ssdp"];

export function ScanControls({ activeScan, agentConnected, hasNetwork }: { activeScan: Scan | null; agentConnected: boolean; hasNetwork: boolean }) {
  const start = useStartScan();
  const [sources, setSources] = useState(choices);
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
                onClick={() => start.mutate(type === "Full" ? { scanType: type, sources } : { scanType: type })}
              >
                {type} scan
              </button>
            ))}
          </div>
          <details className="mt-2">
            <summary className="cursor-pointer text-dim">Full scan options</summary>
            <fieldset className="mt-1 flex flex-wrap gap-x-4 gap-y-1">
              <legend className="sr-only">What a full scan uses</legend>
              {choices.map((source) => (
                <label key={source} className="flex cursor-pointer items-baseline gap-2">
                  <input
                    type="checkbox" className="accent-accent" checked={sources.includes(source)}
                    onChange={(event) => setSources(event.target.checked ? [...sources, source] : sources.filter((other) => other !== source))}
                  />
                  {sourceLabels[source]}
                </label>
              ))}
            </fieldset>
            <p className="mt-1 text-dim">ARP and the name lookup are always used. This applies to scans you start here, not to scheduled ones.</p>
          </details>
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
