"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useState, type SubmitEvent } from "react";
import { ErrorText, Panel, QueryView } from "@/components/ui";
import type { WifiPasswordsStatus } from "@/lib/types";
import { disclaimer } from "./disclaimer";
import { usePrivatePost, useWifiPasswords } from "./queries";

type Pairing = { pairingCode: string; expiresAt: string };

const Command = ({ script }: { script: "install" | "uninstall" }) => (
  <code className="my-2 block font-mono wrap-anywhere">powershell -ExecutionPolicy Bypass -File deployment\wifi-helper\{script}.ps1</code>
);

function Consent({ onPaired, onCancel }: { onPaired: (pairing: Pairing) => void; onCancel: () => void }) {
  const post = usePrivatePost();
  const client = useQueryClient();
  const [accepted, setAccepted] = useState(false);
  const [adminPassword, setAdminPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  const submit = async (event: SubmitEvent) => {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      const pairing = await post<Pairing>("/wifi-passwords/enable", { adminPassword, acceptedRisks: accepted });
      await client.invalidateQueries({ queryKey: ["wifi-passwords"] });
      onPaired(pairing);
    } catch (problem) {
      setError(problem as Error);
      setBusy(false);
    }
  };
  return (
    <form onSubmit={submit} className="space-y-3">
      <h3 className="font-semibold text-warn">Read this first</h3>
      <ul className="list-disc space-y-2 pl-5">{disclaimer.map((text) => <li key={text} className="wrap-anywhere">{text}</li>)}</ul>
      <label className="flex cursor-pointer items-baseline gap-2">
        <input type="checkbox" required className="accent-accent" checked={accepted} onChange={(event) => setAccepted(event.target.checked)} />
        <span>I have read this and accept the risks.</span>
      </label>
      <label className="block max-w-md">
        <span className="mb-1 block text-dim">Your Nethra password</span>
        <input
          className="field" type="password" required autoComplete="current-password" maxLength={200}
          value={adminPassword} onChange={(event) => setAdminPassword(event.target.value)}
        />
      </label>
      <div className="flex flex-wrap gap-2">
        <button className="btn btn-primary" disabled={!accepted || !adminPassword || busy}>{busy ? "Checking…" : "Turn on and get a pairing code"}</button>
        <button type="button" className="btn" disabled={busy} onClick={onCancel}>Cancel</button>
      </div>
      <ErrorText error={error} />
    </form>
  );
}

function statusText({ paired, connected, outdated }: WifiPasswordsStatus) {
  if (!paired) return "On, but no helper is paired yet.";
  if (outdated) return "The helper does not fit this version of Nethra. Get a new pairing code and run the installer again.";
  return connected
    ? "On. The helper is running."
    : "On, but the helper does not answer. It runs only while you are signed in to Windows on the PC where you installed it.";
}

function Controls({ status }: { status: WifiPasswordsStatus }) {
  const post = usePrivatePost();
  const client = useQueryClient();
  const [asking, setAsking] = useState(false);
  const [pairing, setPairing] = useState<Pairing | null>(null);
  const [turnedOff, setTurnedOff] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  // Next.js keeps a page that the user left, with its state.
  useLayoutEffect(() => () => {
    setAsking(false);
    setPairing(null);
  }, []);

  const turnOff = async () => {
    setError(null);
    try {
      await post("/wifi-passwords/disable");
      setPairing(null);
      setTurnedOff(true);
      await client.invalidateQueries({ queryKey: ["wifi-passwords"] });
    } catch (problem) {
      setError(problem as Error);
    }
  };
  if (asking) {
    return <Consent onCancel={() => setAsking(false)} onPaired={(value) => { setPairing(value); setTurnedOff(false); setAsking(false); }} />;
  }
  return (
    <>
      <p role="status">{status.enabled ? statusText(status) : turnedOff ? "Turned off. The helper has no access any more." : "Off."}</p>
      {!status.enabled && (
        <p className="text-dim">
          Shows the password and a QR code of a Wi-Fi network that is saved on this PC, so that a phone can join. It needs a separate program that you install
          yourself. Nethra works without it.
        </p>
      )}
      {status.enabled && !status.paired && pairing && (
        <div className="space-y-2">
          <p>Your pairing code, shown only now. It works once, until {new Date(pairing.expiresAt).toLocaleTimeString(undefined, { timeStyle: "short" })}:</p>
          <p className="font-mono text-base font-semibold wrap-anywhere">{pairing.pairingCode}</p>
          <div>On the PC with the saved networks, open PowerShell in the Nethra folder, not as administrator. Run this, and enter the code when it asks:<Command script="install" /></div>
        </div>
      )}
      {(turnedOff || status.enabled) && (
        <div className="text-dim">
          {status.enabled ? "Turning this off does not remove the helper program. To remove it, run:" : "If you installed the helper program, it is still on the PC. To remove it, run:"}
          <Command script="uninstall" />
        </div>
      )}
      <div className="flex flex-wrap gap-2">
        <button type="button" className="btn" onClick={() => { setError(null); setAsking(true); }}>{status.enabled ? "Get a new pairing code" : "Turn on…"}</button>
        {status.enabled && <button type="button" className="btn" onClick={turnOff}>Turn off</button>}
      </div>
      <ErrorText error={error} />
    </>
  );
}

export function WifiPasswordsPanel() {
  const status = useWifiPasswords();
  return (
    <div id="wifi-passwords" className="mt-4">
      <Panel title="Saved Wi-Fi passwords">
        <QueryView query={status}>{(data) => <div className="max-w-prose space-y-3 p-4"><Controls status={data} /></div>}</QueryView>
      </Panel>
    </div>
  );
}
