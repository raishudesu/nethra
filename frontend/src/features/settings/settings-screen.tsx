"use client";

import { useState, type SubmitEvent } from "react";
import { ErrorText, Panel, QueryView } from "@/components/ui";
import type { Settings } from "@/lib/types";
import { useSaveSettings, useSettings } from "./queries";

const numbers = [
  { name: "quickScanSeconds", label: "Quick scan every (seconds)", min: 10, max: 86400 },
  { name: "fullScanSeconds", label: "Full scan every (seconds)", min: 10, max: 86400 },
  { name: "offlineThreshold", label: "Offline after this many missed scans in a row", min: 1, max: 100 },
  { name: "goneAfterHours", label: "Alert when a trusted device is offline for this many hours (0 is never)", min: 0, max: 8760 },
] as const;

const switches = [
  {
    name: "connectionMonitorEnabled", label: "Monitor the internet connection",
    help: "Every 30 seconds, the PC with the scanner agent pings your router and 1.1.1.1 (Cloudflare), and asks its DNS server for the address of cloudflare.com.",
  },
  {
    name: "serviceInspectionEnabled", label: "Allow port inspection",
    help: "Adds an \"Inspect ports\" button to each device. Nethra then tries a short list of ports, only when you ask. Use it only on networks you own.",
  },
] as const;

type Draft = Partial<Record<(typeof numbers)[number]["name"], string>> & Partial<Record<(typeof switches)[number]["name"], boolean>>;

function SettingsForm({ settings }: { settings: Settings }) {
  // Holds only what the user changed, so a background refetch cannot replace it.
  const [draft, setDraft] = useState<Draft>({});
  const save = useSaveSettings();
  const change = (part: Draft) => {
    save.reset();
    setDraft({ ...draft, ...part });
  };
  const dirty =
    numbers.some(({ name }) => draft[name] !== undefined && draft[name] !== String(settings[name])) ||
    switches.some(({ name }) => (draft[name] ?? settings[name]) !== settings[name]);
  const submit = (event: SubmitEvent) => {
    event.preventDefault();
    if (!dirty || save.isPending) return;
    save.mutate({
      quickScanSeconds: Number(draft.quickScanSeconds ?? settings.quickScanSeconds),
      fullScanSeconds: Number(draft.fullScanSeconds ?? settings.fullScanSeconds),
      offlineThreshold: Number(draft.offlineThreshold ?? settings.offlineThreshold),
      goneAfterHours: Number(draft.goneAfterHours ?? settings.goneAfterHours),
      serviceInspectionEnabled: draft.serviceInspectionEnabled ?? settings.serviceInspectionEnabled,
      connectionMonitorEnabled: draft.connectionMonitorEnabled ?? settings.connectionMonitorEnabled,
    }, { onSuccess: () => setDraft({}) });
  };

  return (
    <form onSubmit={submit} className="max-w-md space-y-3 p-4">
      {numbers.map(({ name, label, min, max }) => (
        <label key={name} className="block">
          <span className="mb-1 block text-dim">{label}</span>
          <input
            className="field" type="number" required min={min} max={max} step={1} readOnly={save.isPending}
            value={draft[name] ?? settings[name]} onChange={(event) => change({ [name]: event.target.value })}
          />
        </label>
      ))}
      {switches.map(({ name, label, help }) => (
        <label key={name} className="flex cursor-pointer items-baseline gap-2">
          <input
            type="checkbox" className="accent-accent" disabled={save.isPending}
            checked={draft[name] ?? settings[name]} onChange={(event) => change({ [name]: event.target.checked })}
          />
          <span>
            {label}
            <span className="block text-dim">{help}</span>
          </span>
        </label>
      ))}
      <div className="flex flex-wrap items-center gap-2">
        <button className="btn btn-primary" disabled={!dirty || save.isPending}>{save.isPending ? "Saving…" : "Save"}</button>
        {dirty && !save.isPending && <button type="button" className="btn" onClick={() => { save.reset(); setDraft({}); }}>Undo changes</button>}
        <span role="status" className="text-dim">{save.isSuccess ? "Saved" : ""}</span>
      </div>
      <ErrorText error={save.error} />
    </form>
  );
}

export function SettingsScreen() {
  const settings = useSettings();
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Settings</h1>
      <Panel title="Scanning, monitoring and alerts">
        <QueryView query={settings}>{(data) => <SettingsForm settings={data} />}</QueryView>
      </Panel>
    </>
  );
}
