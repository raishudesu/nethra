"use client";

import Link from "next/link";
import { HourBars } from "@/components/hour-bars";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import { formatDateTime, formatDuration } from "@/lib/format";
import type { Connection, Outage } from "@/lib/types";
import { useNow } from "@/lib/use-now";
import { useOverview } from "../overview/queries";
import { formatMs, outageLabels, targetBars, targets, type Target } from "./connection";
import { useConnection } from "./queries";

function State({ connection: { enabled, latest, outages } }: { connection: Connection }) {
  const overview = useOverview();
  const current = outages.find((outage) => outage.endedAt === null);
  if (!latest) {
    return (
      <p>
        <strong>Not known.</strong>{" "}
        {!enabled
          ? <>The connection monitor is off. You can turn it on in the <Link href="/settings" className="link">settings</Link>.</>
          : overview.data?.agent?.connected
            ? "There is no recent measurement. The first one takes about a minute. If none appears, update the scanner agent."
            : "The scanner agent is not connected, so nothing is measured."}
      </p>
    );
  }
  return (
    <>
      <p role="status" className={`text-base font-semibold ${current ? "text-bad" : ""}`}>
        {current ? <>{outageLabels[current.kind]} since {formatDateTime(current.startedAt)}</> : latest.failure ? "The last check got no answer" : "Working"}
      </p>
      <dl className="mt-3 flex flex-wrap gap-x-8 gap-y-3">
        {targets.map(({ name, label }) => {
          const ms = latest[`${name}Ms`];
          return (
            <div key={name} className="flex flex-col-reverse">
              <dt className="text-dim">{label}</dt>
              <dd className="font-mono text-xl">{ms === null ? "No answer" : formatMs(ms)}</dd>
            </div>
          );
        })}
      </dl>
      <p className="mt-3 text-dim">Measured <Time iso={latest.measuredAt} /></p>
    </>
  );
}

function TargetPanel({ target, label, hours }: { target: Target; label: string; hours: Connection["hours"] }) {
  const { latency, loss } = targetBars(hours, target);
  const highest = (bars: { value: number | null }[]) => Math.max(0, ...bars.map(({ value }) => value ?? 0));
  const silentRouter = target === "gateway" && highest(latency) === 0 && hours.some((hour) => hour.internetMs !== null);
  return (
    <Panel title={label} aside={<span className="text-dim">Last 24 hours</span>}>
      {hours.every((hour) => hour.samples === 0) ? <Empty>No measurements in the last 24 hours.</Empty>
        : silentRouter ? <Empty>Your router does not answer pings, so there is nothing to show. Outages are still found.</Empty> : (
          <>
            <h3 className="px-4 pt-3 font-semibold">Latency, ms</h3>
            <HourBars label={`${label}: latency`} bars={latency} max={Math.max(1, Math.ceil(highest(latency)))} idle="The median of each hour." />
            <h3 className="border-t border-line px-4 pt-3 font-semibold">Lost, %</h3>
            <HourBars label={`${label}: lost`} bars={loss} max={Math.max(5, Math.ceil(highest(loss)))} idle="Checks without an answer." />
          </>
        )}
    </Panel>
  );
}

function OutageRow({ outage: { kind, startedAt, endedAt } }: { outage: Outage }) {
  const now = useNow();
  return (
    <tr>
      <td className={endedAt ? "" : "font-semibold text-bad"}>{outageLabels[kind]}</td>
      <td>{formatDateTime(startedAt)}</td>
      <td className="max-sm:hidden">{endedAt ? formatDateTime(endedAt) : "Still going on"}</td>
      <td className="text-right">{formatDuration(Date.parse(startedAt), endedAt ? Date.parse(endedAt) : now)}</td>
    </tr>
  );
}

export function ConnectionScreen() {
  const connection = useConnection();
  return (
    <>
      <div className="mb-4 flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1">
        <h1 className="text-xl font-semibold">Connection</h1>
        <Link href="/connection/wifi" className="link">Wi-Fi signal and channels</Link>
      </div>
      <QueryView query={connection}>
        {(data) => (
          <div className="space-y-4">
            <Panel title="Now">
              <div className="p-4">
                <State connection={data} />
                <p className="mt-2 max-w-prose text-dim">
                  Every 30 seconds, the PC with the scanner agent pings your router and 1.1.1.1 (Cloudflare), and asks its DNS server for the
                  address of cloudflare.com. It pauses during a speed test.
                </p>
              </div>
            </Panel>
            <div className="grid items-start gap-4 lg:grid-cols-3">
              {targets.map(({ name, label }) => <TargetPanel key={name} target={name} label={label} hours={data.hours} />)}
            </div>
            <Panel title="Outages" aside={<span className="text-dim">Last 30 days, at most 50</span>}>
              {data.outages.length === 0 ? <Empty>No outages found. An outage is listed after 3 failed checks in a row.</Empty> : (
                <table className="data-table">
                  <thead>
                    <tr>
                      <th scope="col">What failed</th>
                      <th scope="col">Start</th>
                      <th scope="col" className="max-sm:hidden">End</th>
                      <th scope="col" className="text-right">Duration</th>
                    </tr>
                  </thead>
                  <tbody>{data.outages.map((outage) => <OutageRow key={outage.id} outage={outage} />)}</tbody>
                </table>
              )}
            </Panel>
          </div>
        )}
      </QueryView>
    </>
  );
}
