import type { ConnectionHour, OutageKind } from "../../lib/types.ts";

export const outageLabels: Record<OutageKind, string> = {
  Router: "Router unreachable",
  Internet: "Internet unreachable",
  Dns: "DNS not working",
};

export const targets = [
  { name: "gateway", label: "Router" },
  { name: "internet", label: "Internet (1.1.1.1)" },
  { name: "dns", label: "DNS" },
] as const;
export type Target = (typeof targets)[number]["name"];

export const formatMs = (ms: number) => `${ms < 10 ? ms.toFixed(1) : Math.round(ms)} ms`;

/** The bars of one target. A percentage is rounded, but never down to 0 while something was lost. */
export function targetBars(hours: ConnectionHour[], target: Target) {
  return {
    latency: hours.map((hour) => {
      const ms = hour[`${target}Ms`];
      return { start: hour.start, value: ms, text: ms !== null ? formatMs(ms) : hour.samples ? "no answer" : "not measured" };
    }),
    loss: hours.map((hour) => {
      const lost = hour[`${target}Lost`];
      const percent = hour.samples ? (lost / hour.samples) * 100 : null;
      return {
        start: hour.start,
        value: percent,
        text: percent === null ? "not measured" : `${lost && Math.max(1, Math.round(percent))}% (${lost} of ${hour.samples})`,
      };
    }),
  };
}
