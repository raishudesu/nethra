import type { DnsAnswer } from "@/lib/types";

const ms = (value: number) => `${value < 10 ? value.toFixed(1) : Math.round(value)} ms`;

export const formatMs = (value: number | null) => (value === null ? "No answer" : ms(value));

export function pingSummary(pings: (number | null)[]): string {
  const times = pings.filter((time) => time !== null);
  const counts = `${times.length} of ${pings.length} pings answered.`;
  if (times.length === 0) return counts;
  const average = times.reduce((sum, time) => sum + time, 0) / times.length;
  return `${counts} Average ${ms(average)}, fastest ${ms(Math.min(...times))}, slowest ${ms(Math.max(...times))}.`;
}

/** Whether two servers say the same, in any order. Null when one of them gave no complete answer. */
export function sameAnswer([a, b]: DnsAnswer[]): boolean | null {
  const complete = ({ outcome }: DnsAnswer) => outcome === "Answered" || outcome === "NotFound";
  if (!a || !b || !complete(a) || !complete(b)) return null;
  const key = ({ outcome, records }: DnsAnswer) => JSON.stringify([outcome, records.map((record) => record.toLowerCase()).sort()]);
  return key(a) === key(b);
}
