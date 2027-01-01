import type { Scan } from "@/lib/types";
import { sourceLabels } from "../devices/labels";
import { TargetDevice } from "./target-device";

export function ScanLabel({ scan }: { scan: Scan }) {
  if (scan.scanType === "Services") return <>Port inspection of <TargetDevice id={scan.targetDeviceId} /></>;
  if (scan.scanType === "SpeedTest") return <>Speed test</>;
  return <>{scan.scanType} scan{scan.sources && ` with ${scan.sources.map((source) => sourceLabels[source]).join(", ")}`}</>;
}
