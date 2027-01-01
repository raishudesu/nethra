import { ErrorText } from "@/components/ui";
import type { DnsAnswer, ToolRun } from "@/lib/types";
import type { useTool } from "./queries";
import { formatMs, pingSummary, sameAnswer } from "./tools";

const outcomes: Record<DnsAnswer["outcome"], string> = {
  Answered: "There are no records of this type.",
  NotFound: "This name does not exist.",
  Truncated: "The answer was too long to read completely.",
  Failed: "The server refused or could not answer.",
  NoAnswer: "The server did not answer.",
};

function DnsResult({ answers }: { answers: DnsAnswer[] }) {
  const same = sameAnswer(answers);
  return (
    <>
      <div className="grid gap-4 sm:grid-cols-2">
        {answers.map(({ server, outcome, ms, records }, index) => (
          <div key={index} className="min-w-0">
            <h3 className="font-semibold">{index === 0 ? "DNS server of the PC" : "Public resolver"}</h3>
            <p className="text-dim wrap-anywhere">
              {server ? <span className="font-mono">{server}</span> : "None is set."}{ms !== null && `, ${formatMs(ms)}`}
            </p>
            {records.length > 0 && (
              <ul className="mt-1 space-y-0.5 font-mono wrap-anywhere">{records.map((record, i) => <li key={i}>{record}</li>)}</ul>
            )}
            {(records.length === 0 || outcome !== "Answered") && <p className="mt-1">{outcomes[outcome]}</p>}
          </div>
        ))}
      </div>
      {same !== null && (
        <p className="mt-3 max-w-prose">
          {same
            ? "Both servers give the same answer."
            : "The answers differ. That is normal for large sites, which send visitors to different servers, and for a DNS filter such as an ad blocker."}
        </p>
      )}
    </>
  );
}

function Result({ run: { type, target, error, result } }: { run: ToolRun }) {
  if (error || !result) return <p className="text-bad wrap-anywhere">{error ?? "The tool gave no result."}</p>;
  if (type === "WakeOnLan") {
    return (
      <p className="max-w-prose">
        Wake-up packet sent to <span className="font-mono">{target}</span>. Nethra cannot tell whether the device received it.
        If it wakes up, it shows as online after one of the next scans.
      </p>
    );
  }
  if (type === "DnsLookup") return <DnsResult answers={result.dns ?? []} />;
  const title = (
    <p className="font-semibold wrap-anywhere">
      {type} to {target}{result.address && result.address !== target && <span className="font-normal text-dim"> ({result.address})</span>}
    </p>
  );
  if (type === "Ping") {
    const pings = result.pings ?? [];
    return (
      <>
        {title}
        <p>{pingSummary(pings)}</p>
        {pings.every((time) => time === null) && <p className="text-dim">Some devices and servers ignore pings, so it can still be online.</p>}
      </>
    );
  }
  const hops = result.hops ?? [];
  return (
    <>
      {title}
      {hops.length > 0 && (
        <div className="-mx-4 my-2">
          <table className="data-table">
            <thead><tr><th scope="col">Hop</th><th scope="col">Address</th><th scope="col" className="text-right">Time</th></tr></thead>
            <tbody>
              {hops.map(({ address, ms }, index) => (
                <tr key={index}>
                  <td>{index + 1}</td>
                  <td className={address ? "font-mono" : "text-dim"}>{address ?? "No answer"}</td>
                  <td className="text-right font-mono">{ms !== null && formatMs(ms)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <p>
        {result.reached
          ? `Reached after ${hops.length} ${hops.length === 1 ? "hop" : "hops"}.`
          : "The target did not answer. It, or a router on the way, can ignore these packets."}
      </p>
    </>
  );
}

export function ToolOutput({ tool: { run, error, busy } }: { tool: ReturnType<typeof useTool> }) {
  return (
    <>
      <div role="status" className="mt-3 empty:hidden">
        {busy ? <p className="text-dim">Running…</p> : run && !error && <Result run={run} />}
      </div>
      <ErrorText error={error} />
    </>
  );
}
