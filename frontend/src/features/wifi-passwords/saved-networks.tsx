"use client";

import Link from "next/link";
import { useCallback, useEffect, useLayoutEffect, useState, type SubmitEvent } from "react";
import { flushSync } from "react-dom";
import { Empty, ErrorText, Panel } from "@/components/ui";
import type { SavedNetwork } from "@/lib/types";
import { securityLabels } from "../connection/wifi";
import { createBrowserKey } from "./browser-key";
import { isOpen, needsPassword, qrPath, wifiQrText } from "./qr";
import { usePrivatePost, useWifiPasswords } from "./queries";

const VISIBLE_MS = 60_000;
const HIDDEN_TAB_MS = 15_000;

type Outcome = "Done" | "NoPassword" | "NotReadable" | "Enterprise" | "UnknownNetwork" | "TooMany" | "Failed";

const refusals: Record<Exclude<Outcome, "Done">, string> = {
  NoPassword: "Windows has no password saved for this network.",
  NotReadable: "Windows does not let the helper read this password.",
  Enterprise: "This network uses a personal sign-in and not one shared password, so there is nothing to show.",
  UnknownNetwork: "The helper does not know this network any more. Load the list again.",
  TooMany: "The helper gives at most 10 passwords an hour. Try again later.",
  Failed: "The helper could not read this password.",
};

function QrCode({ text, name }: { text: string; name: string }) {
  const { size, path } = qrPath(text);
  // Always dark on white with a margin, or cameras do not find it.
  return (
    <svg viewBox={`0 0 ${size} ${size}`} role="img" aria-label={`QR code to join ${name}`} shapeRendering="crispEdges" className="w-full max-w-64">
      <rect width={size} height={size} fill="#fff" />
      <path d={path} fill="#000" />
    </svg>
  );
}

function Shown({ network, password, onHide }: { network: SavedNetwork; password: string | null; onHide: () => void }) {
  const [deadline] = useState(() => Date.now() + VISIBLE_MS);
  const [left, setLeft] = useState(VISIBLE_MS / 1000);
  useEffect(() => {
    let hiddenAt: number | null = null;
    const check = () => {
      if (Date.now() >= deadline || (hiddenAt !== null && Date.now() - hiddenAt >= HIDDEN_TAB_MS)) onHide();
      else setLeft(Math.ceil((deadline - Date.now()) / 1000));
    };
    const onVisibility = () => {
      check();
      hiddenAt = document.hidden ? Date.now() : null;
    };
    // At once, because the browser can keep this page in memory and bring it back.
    const onLeave = () => flushSync(onHide);
    const timer = setInterval(check, 1000);
    document.addEventListener("visibilitychange", onVisibility);
    window.addEventListener("pagehide", onLeave);
    return () => {
      clearInterval(timer);
      document.removeEventListener("visibilitychange", onVisibility);
      window.removeEventListener("pagehide", onLeave);
    };
  }, [deadline, onHide]);

  const text = wifiQrText(network, password);
  return (
    <div className="space-y-3">
      {password !== null && (
        <div>
          <p className="text-dim">Password</p>
          <p className="font-mono text-base whitespace-pre-wrap wrap-anywhere">{password}</p>
        </div>
      )}
      {text ? (
        <>
          <QrCode text={text} name={network.name ?? "this network"} />
          <p className="text-dim">Scan it with the camera of a phone to join.</p>
        </>
      ) : (
        <p className="text-dim">
          {network.ssid === null
            ? "There is no QR code, because the name of this network is not plain text, and a code with another name would not work."
            : network.security === "Wep"
              ? "There is no QR code, because many phones no longer join WEP networks. WEP is not safe: anyone nearby can break it."
              : "There is no QR code, because the security type of this network is not known."}
        </p>
      )}
      <div className="flex flex-wrap items-center gap-3">
        <button type="button" className="btn" onClick={onHide}>Hide</button>
        <span className="text-dim">Hides in {left} s</span>
      </div>
    </div>
  );
}

function Reveal({ network, onClose }: { network: SavedNetwork; onClose: () => void }) {
  const post = usePrivatePost();
  const [adminPassword, setAdminPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  const [password, setPassword] = useState<string | null>(null);

  const submit = async (event: SubmitEvent) => {
    event.preventDefault();
    if (busy) return;
    setBusy(true);
    setError(null);
    try {
      if (!globalThis.crypto?.subtle) throw new Error("This browser cannot receive the password safely here. Open Nethra at its https address.");
      const key = await createBrowserKey();
      const answer = await post<{ outcome: Outcome; encryptedPassword: string | null }>("/wifi-passwords/show", {
        adminPassword, networkId: network.id, publicKey: key.publicKey,
      });
      if (answer.outcome !== "Done" || !answer.encryptedPassword) throw new Error(refusals[answer.outcome === "Done" ? "Failed" : answer.outcome]);
      setPassword(await key.decrypt(answer.encryptedPassword).catch(() => { throw new Error("The answer of the helper could not be read. Try again."); }));
      setAdminPassword("");
    } catch (problem) {
      setError(problem as Error);
    }
    setBusy(false);
  };

  if (network.security === "Enterprise") return <p className="text-dim">{refusals.Enterprise}</p>;
  if (password !== null || isOpen(network)) return <Shown network={network} password={password} onHide={onClose} />;
  return (
    <form onSubmit={submit} className="max-w-md space-y-2">
      <label className="block">
        <span className="mb-1 block text-dim">Your Nethra password</span>
        <input
          className="field" type="password" required autoFocus autoComplete="current-password" maxLength={200}
          value={adminPassword} onChange={(event) => setAdminPassword(event.target.value)}
        />
      </label>
      <button className="btn btn-primary" disabled={!adminPassword || busy}>{busy ? "Asking the helper…" : needsPassword(network) ? "Show password and QR code" : "Show password"}</button>
      <ErrorText error={error} />
    </form>
  );
}

function NetworkList({ networks, openId, setOpenId }: { networks: SavedNetwork[]; openId: string | null; setOpenId: (id: string | null) => void }) {
  const close = useCallback(() => setOpenId(null), [setOpenId]);
  if (networks.length === 0) return <Empty>Windows has no saved Wi-Fi networks for this PC.</Empty>;
  return (
    <ul>
      {networks.map((network) => {
        const open = network.id === openId;
        const name = network.name ?? "Name not readable";
        return (
          <li key={network.id} className="border-t border-line px-4 py-2.5">
            <div className="flex items-center justify-between gap-3">
              <div className="min-w-0">
                <span className={`wrap-anywhere ${network.name ? "" : "text-dim"}`}>{name}</span>
                <span className="block text-dim">{securityLabels[network.security]}{network.isHidden && ", hidden"}</span>
              </div>
              <button type="button" className="btn" aria-expanded={open} aria-label={`${open ? "Close" : "Show"} ${name}`} onClick={() => setOpenId(open ? null : network.id)}>
                {open ? "Close" : "Show"}
              </button>
            </div>
            {open && <div className="mt-3"><Reveal network={network} onClose={close} /></div>}
          </li>
        );
      })}
    </ul>
  );
}

function SavedNetworksPanel() {
  const post = usePrivatePost();
  const [networks, setNetworks] = useState<SavedNetwork[] | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  // Next.js keeps a page that the user left, with its state. A password must not wait there.
  useLayoutEffect(() => () => {
    setOpenId(null);
    setNetworks(null);
  }, []);

  const load = async () => {
    setBusy(true);
    setError(null);
    try {
      const list = await post<SavedNetwork[]>("/wifi-passwords/networks");
      setOpenId(null);
      setNetworks(list.sort((a, b) => (a.name ?? "\uffff").localeCompare(b.name ?? "\uffff")));
    } catch (problem) {
      setError(problem as Error);
    }
    setBusy(false);
  };

  return (
    <Panel title="Saved networks" aside={<Link href="/settings#wifi-passwords" className="link">Settings</Link>}>
      <div className="p-4">
        <p className="mb-3 max-w-prose text-dim">The networks that are saved on the PC with the helper program, with their passwords.</p>
        <button type="button" className="btn" disabled={busy} onClick={load}>{busy ? "Asking the helper…" : networks ? "Load again" : "Load the list"}</button>
        <ErrorText error={error} />
      </div>
      {networks && <NetworkList networks={networks} openId={openId} setOpenId={setOpenId} />}
    </Panel>
  );
}

/** One line for everyone who did not turn the feature on. */
export function SavedNetworks() {
  const enabled = useWifiPasswords().data?.enabled;
  if (enabled === undefined) return null;
  return (
    <div className="mt-4">
      {enabled ? <SavedNetworksPanel /> : (
        <p className="text-dim">Nethra can show saved Wi-Fi passwords as a QR code. This is off. <Link href="/settings#wifi-passwords" className="link">Settings</Link></p>
      )}
    </div>
  );
}
