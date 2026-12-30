import { formatDuration } from "@/lib/format";
import type { Scan } from "@/lib/types";
import { useNow } from "@/lib/use-now";

function Elapsed({ start }: { start: number }) {
  return formatDuration(start, useNow(1000));
}

export function ScanDuration({ scan }: { scan: Scan }) {
  if (!scan.startedAt) return "Not started";
  const start = Date.parse(scan.startedAt);
  if (scan.completedAt) return formatDuration(start, Date.parse(scan.completedAt));
  return scan.status === "Running" ? <Elapsed start={start} /> : "Not known";
}
