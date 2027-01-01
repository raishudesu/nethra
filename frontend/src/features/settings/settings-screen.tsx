"use client";

import { useId, useState, type ReactNode, type SubmitEvent } from "react";
import { ErrorText, Panel, QueryView } from "@/components/ui";
import type { Settings } from "@/lib/types";
import { monthlyGigabytes, testMegabytes } from "../speed-test/data-use";
import { useSpeedTests } from "../speed-test/queries";
import { WifiPasswordsPanel } from "../wifi-passwords/settings-panel";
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

const speedTestChoices = [[0, "Never"], [6, "Every 6 hours"], [12, "Every 12 hours"], [24, "Every day"], [168, "Every week"]] as const;
const historyChoices = [[90, "90 days"], [180, "180 days"], [365, "1 year"], [0, "Always"]] as const;

function Choice({ label, choices, value, disabled, onChange, children }: {
  label: string; choices: readonly (readonly [number, string])[]; value: number; disabled: boolean; onChange: (value: number) => void; children: ReactNode;
}) {
  const helpId = useId();
  return (
    <div>
      <label className="block">
        <span className="mb-1 block text-dim">{label}</span>
        <select className="field" aria-describedby={helpId} disabled={disabled} value={value} onChange={(event) => onChange(Number(event.target.value))}>
          {choices.map(([choice, text]) => <option key={choice} value={choice}>{text}</option>)}
        </select>
      </label>
      <div id={helpId} className="mt-1 text-dim">{children}</div>
    </div>
  );
}

function DataUse({ hours }: { hours: number }) {
  const last = useSpeedTests().data?.[0];
  const megabytes = testMegabytes(last ?? { downloadMbps: 100, uploadMbps: 100 });
  const month = (every: number) => `${monthlyGigabytes(megabytes, every).toLocaleString(undefined, { maximumSignificantDigits: 2 })} GB a month`;
  return (
    <>
      A test uses the line fully for 16 seconds. {last ? "At the speed of your last test" : "On a line with 100 Mbps in each direction"}, that is
      about {Math.round(megabytes).toLocaleString()} MB for each test, so {hours ? month(hours) : `${month(24)} with a test every day`}. Do not use this on a
      connection with a data limit. The first test starts within minutes. A test that fails is tried 3 times, and then waits for the next turn.
    </>
  );
}

type Draft = { speedTestHours?: number; historyDays?: number } & Partial<Record<(typeof numbers)[number]["name"], string>> & Partial<Record<(typeof switches)[number]["name"], boolean>>;

function SettingsForm({ settings }: { settings: Settings }) {
  // Holds only what the user changed, so a background refetch cannot replace it.
  const [draft, setDraft] = useState<Draft>({});
  const save = useSaveSettings();
  const [asked, setAsked] = useState(false);
  const speedTestHours = draft.speedTestHours ?? settings.speedTestHours;
  const historyDays = draft.historyDays ?? settings.historyDays;
  const deletes = historyDays !== 0 && (settings.historyDays === 0 || historyDays < settings.historyDays);
  const change = (part: Draft) => {
    save.reset();
    setAsked(false);
    setDraft({ ...draft, ...part });
  };
  const dirty =
    speedTestHours !== settings.speedTestHours || historyDays !== settings.historyDays ||
    numbers.some(({ name }) => draft[name] !== undefined && draft[name] !== String(settings[name])) ||
    switches.some(({ name }) => (draft[name] ?? settings[name]) !== settings[name]);
  const submit = (event: SubmitEvent) => {
    event.preventDefault();
    if (!dirty || save.isPending) return;
    if (deletes && !asked) return setAsked(true);
    save.mutate({
      quickScanSeconds: Number(draft.quickScanSeconds ?? settings.quickScanSeconds),
      fullScanSeconds: Number(draft.fullScanSeconds ?? settings.fullScanSeconds),
      offlineThreshold: Number(draft.offlineThreshold ?? settings.offlineThreshold),
      goneAfterHours: Number(draft.goneAfterHours ?? settings.goneAfterHours),
      serviceInspectionEnabled: draft.serviceInspectionEnabled ?? settings.serviceInspectionEnabled,
      connectionMonitorEnabled: draft.connectionMonitorEnabled ?? settings.connectionMonitorEnabled,
      speedTestHours,
      historyDays,
    }, { onSuccess: () => { setDraft({}); setAsked(false); } });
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
      <Choice label="Start a speed test" choices={speedTestChoices} value={speedTestHours} disabled={save.isPending} onChange={(value) => change({ speedTestHours: value })}>
        <DataUse hours={speedTestHours} />
      </Choice>
      <Choice label="Keep scans and events for" choices={historyChoices} value={historyDays} disabled={save.isPending} onChange={(value) => change({ historyDays: value })}>
        Older scans and device events are deleted for good. Nethra keeps devices with their names, notes and tags, the latest event of each kind for each
        device, address history, alerts and speed tests.
      </Choice>
      {asked && (
        <p role="alert" className="font-semibold text-warn">
          Scans and events older than {historyDays} days will be deleted within an hour. This cannot be undone.
        </p>
      )}
      <div className="flex flex-wrap items-center gap-2">
        <button className="btn btn-primary" disabled={!dirty || save.isPending}>{save.isPending ? "Saving…" : asked ? "Save and delete" : "Save"}</button>
        {dirty && !save.isPending && <button type="button" className="btn" onClick={() => { save.reset(); setAsked(false); setDraft({}); }}>Undo changes</button>}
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
      <Panel title="Scanning, monitoring, alerts and history">
        <QueryView query={settings}>{(data) => <SettingsForm settings={data} />}</QueryView>
      </Panel>
      <WifiPasswordsPanel />
    </>
  );
}
