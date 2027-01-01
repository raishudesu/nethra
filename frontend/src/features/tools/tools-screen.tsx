"use client";

import { useState, type SubmitEvent } from "react";
import { Panel } from "@/components/ui";
import type { DnsRecordType } from "@/lib/types";
import { useOverview } from "../overview/queries";
import { useTool } from "./queries";
import { ToolOutput } from "./tool-output";

const recordTypes: Record<DnsRecordType, string> = {
  A: "A (IPv4 address)",
  AAAA: "AAAA (IPv6 address)",
  CNAME: "CNAME (other name)",
  MX: "MX (mail server)",
  NS: "NS (name server)",
  TXT: "TXT (text)",
};

function Reach() {
  const tool = useTool();
  const [target, setTarget] = useState("");
  const subnet = useOverview().data?.network?.subnet;
  const run = (type: "Ping" | "Traceroute") => {
    if (!tool.busy && target.trim()) tool.start({ type, target: target.trim() });
  };
  return (
    <Panel title="Ping and traceroute">
      <form className="p-4" onSubmit={(event: SubmitEvent) => { event.preventDefault(); run("Ping"); }}>
        <label className="block">
          <span className="mb-1 block text-dim">Host name or IPv4 address</span>
          <input className="field" maxLength={253} autoComplete="off" autoCapitalize="none" spellCheck={false} placeholder="example.com"
            value={target} onChange={(event) => setTarget(event.target.value)} />
        </label>
        <div className="mt-3 flex flex-wrap gap-2">
          <button className="btn btn-primary" disabled={tool.busy || !target.trim()}>Ping</button>
          <button type="button" className="btn" disabled={tool.busy || !target.trim()} onClick={() => run("Traceroute")}>Traceroute</button>
        </div>
        <p className="mt-2 max-w-prose text-dim">
          The PC with the scanner agent sends the packets, so a target on the internet sees your public IP address. Public addresses and the home network
          {subnet && ` (${subnet})`} are allowed, other private networks are not.
        </p>
        <ToolOutput tool={tool} />
      </form>
    </Panel>
  );
}

function DnsLookup() {
  const tool = useTool();
  const [name, setName] = useState("");
  const [recordType, setRecordType] = useState<DnsRecordType>("A");
  const submit = (event: SubmitEvent) => {
    event.preventDefault();
    if (!tool.busy && name.trim()) tool.start({ type: "DnsLookup", target: name.trim(), recordType });
  };
  return (
    <Panel title="DNS lookup">
      <form className="p-4" onSubmit={submit}>
        <div className="grid gap-3 sm:grid-cols-[1fr_auto]">
          <label className="block min-w-0">
            <span className="mb-1 block text-dim">Name</span>
            <input className="field" maxLength={253} autoComplete="off" autoCapitalize="none" spellCheck={false} placeholder="example.com"
              value={name} onChange={(event) => setName(event.target.value)} />
          </label>
          <label className="block">
            <span className="mb-1 block text-dim">Record type</span>
            <select className="field" value={recordType} onChange={(event) => setRecordType(event.target.value as DnsRecordType)}>
              {Object.entries(recordTypes).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
            </select>
          </label>
        </div>
        <button className="btn btn-primary mt-3" disabled={tool.busy || !name.trim()}>Look up</button>
        <p className="mt-2 max-w-prose text-dim">
          Asks the DNS server of the PC with the scanner agent, and 1.1.1.1 to compare. That one belongs to Cloudflare, which sees the name.
        </p>
        <ToolOutput tool={tool} />
      </form>
    </Panel>
  );
}

export function ToolsScreen() {
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Tools</h1>
      <div className="grid items-start gap-4 lg:grid-cols-2">
        <Reach />
        <DnsLookup />
      </div>
    </>
  );
}
