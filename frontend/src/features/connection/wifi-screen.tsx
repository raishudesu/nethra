"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { Empty, Panel, QueryView, Time } from "@/components/ui";
import type { WifiConnection, WifiNetwork, WifiReport } from "@/lib/types";
import { SavedNetworks } from "../wifi-passwords/saved-networks";
import { useWifi } from "./queries";
import { bandLabels, channelHints, securityLabels, signalLabel } from "./wifi";

function Refused() {
  return (
    <Panel title="Windows does not allow it">
      <div className="max-w-prose space-y-3 p-4">
        <p>Windows treats the list of Wi-Fi networks as location data, and refused it to the scanner agent. This does not mean that there are no networks.</p>
        <p>To allow it, on the PC with the scanner agent:</p>
        <ol className="list-decimal space-y-1 pl-5">
          <li>Open the Windows Settings, then Privacy &amp; security, then Location.</li>
          <li>Turn on Location services. This needs an administrator.</li>
          <li>Turn on &quot;Let apps access your location&quot; and &quot;Let desktop apps access your location&quot;.</li>
          <li>Come back here and choose Read again.</li>
        </ol>
        <p className="text-dim">
          These switches are for all desktop apps, not only for Nethra. The agent is a Windows service, and Windows can keep refusing it. Then this page
          cannot work on that PC, and you can turn the switches off again. Everything else in Nethra works without them.
        </p>
      </div>
    </Panel>
  );
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-dim">{label}</dt>
      <dd className="wrap-anywhere">{children}</dd>
    </div>
  );
}

function Current({ connection, carriesNetwork }: { connection: WifiConnection | null; carriesNetwork: boolean }) {
  if (!connection) {
    return <Empty>The PC with the scanner agent is not connected to Wi-Fi.{!carriesNetwork && " It reaches your home network in another way, such as a cable."}</Empty>;
  }
  const { name, signalDbm, band, channel, widthMhz, receiveMbps, sendMbps, generation, security } = connection;
  return (
    <div className="p-4">
      <dl className="grid grid-cols-2 gap-x-6 gap-y-3 sm:grid-cols-4">
        <Fact label="Network">{name ?? "Hidden network"}</Fact>
        <Fact label="Signal">{signalDbm === null ? "Not known" : signalLabel(signalDbm)}</Fact>
        <Fact label="Band">{band ? bandLabels[band] : "Not known"}</Fact>
        <Fact label="Channel">{channel ?? "Not known"}{channel && widthMhz && `, ${widthMhz} MHz wide`}</Fact>
        <Fact label="Link speed, receive">{Math.round(receiveMbps)} Mbps</Fact>
        <Fact label="Link speed, send">{Math.round(sendMbps)} Mbps</Fact>
        <Fact label="Standard">{generation ? `Wi-Fi ${generation}` : "Older than Wi-Fi 4, or not known"}</Fact>
        <Fact label="Security">{securityLabels[security]}</Fact>
      </dl>
      <p className="mt-3 max-w-prose text-dim">
        The link speed is between this PC and the access point. Your internet connection is measured by the <Link href="/speed-test" className="link">speed test</Link>.
        {!carriesNetwork && " Nethra reaches your home network over another adapter, such as a cable."}
      </p>
    </div>
  );
}

function Hints({ nearby }: { nearby: WifiNetwork[] }) {
  const hints = channelHints(nearby);
  return (
    <div className="max-w-prose space-y-2 p-4">
      {hints.length === 0 && <p>There is no hint, because none of the networks is known to be yours.</p>}
      {hints.map(({ own, count, better }) => (
        <p key={own.band}>
          <strong>{bandLabels[own.band]}, channel {own.channel}:</strong>{" "}
          {count === 0 ? "no other strong network uses it." : `${count} other ${count === 1 ? "network uses" : "networks use"} the same or overlapping channels.`}
          {better && ` Try ${better.label} in the settings of your router, where there ${better.count === 1 ? "is" : "are"} ${better.count || "none"}.`}
          {better && own.band === "Ghz5" && " Not every router or country allows it."}
        </p>
      ))}
      <p className="text-dim">
        This is a hint from where this PC stands. It counts networks of at least -80 dBm, but cannot see how busy they are. Your own access points are not counted.
      </p>
    </div>
  );
}

function Nearby({ nearby }: { nearby: WifiNetwork[] }) {
  if (nearby.length === 0) {
    return <Empty>The scan found no networks. If you know that there are some, check the location settings of Windows: Privacy &amp; security, Location.</Empty>;
  }
  return (
    <table className="data-table">
      <thead>
        <tr>
          <th scope="col">Network</th>
          <th scope="col">Signal</th>
          <th scope="col">Channel</th>
          <th scope="col" className="max-sm:hidden">Security</th>
        </tr>
      </thead>
      <tbody>
        {nearby.map(({ name, signalDbm, band, channel, widthMhz, security, isConnected, isOwn }, index) => (
          <tr key={index}>
            <td className="wrap-anywhere">
              <span className={isConnected || isOwn ? "font-semibold" : name ? "" : "text-dim"}>{name ?? "Hidden network"}</span>
              {(isConnected || isOwn) && <span className="block text-dim">{isConnected ? "Connected" : "Same name as yours"}</span>}
              <span className="block text-dim sm:hidden">{securityLabels[security]}</span>
            </td>
            <td>{signalLabel(signalDbm)}</td>
            <td>{channel}<span className="block text-dim">{bandLabels[band]}{widthMhz && `, ${widthMhz} MHz wide`}</span></td>
            <td className="max-sm:hidden">{securityLabels[security]}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

function Report({ report: { state, connection, carriesNetwork, scannedAt, nearby } }: { report: WifiReport }) {
  if (state === "Refused") return <Refused />;
  if (state !== "Ready") {
    return (
      <Panel title="This PC">
        <Empty>
          {state === "Off"
            ? "Wi-Fi is turned off on the PC with the scanner agent."
            : "The PC with the scanner agent has no Wi-Fi adapter, or it is disabled in Windows."}
        </Empty>
      </Panel>
    );
  }
  return (
    <div className="space-y-4">
      <Panel title="This PC"><Current connection={connection} carriesNetwork={carriesNetwork} /></Panel>
      {nearby && <Panel title="Channel hint"><Hints nearby={nearby} /></Panel>}
      <Panel title="Networks nearby" aside={scannedAt && <span className="text-dim">Scanned <Time iso={scannedAt} /></span>}>
        {nearby ? <Nearby nearby={nearby} /> : <Empty>Not scanned yet, because another measurement such as a speed test was running. Read again in a minute.</Empty>}
      </Panel>
    </div>
  );
}

export function WifiScreen() {
  const wifi = useWifi();
  return (
    <>
      <p className="mb-1"><Link href="/connection" className="link">Connection</Link></p>
      <div className="mb-4 flex flex-wrap items-center justify-between gap-x-4 gap-y-2">
        <h1 className="text-xl font-semibold">Wi-Fi</h1>
        <div className="flex items-center gap-3">
          <span role="status" className="text-dim">{wifi.isFetching && "Reading, up to 12 seconds…"}</span>
          <button type="button" className="btn" disabled={wifi.isFetching} onClick={() => wifi.refetch()}>Read again</button>
        </div>
      </div>
      <QueryView query={wifi}>{(report) => <Report report={report} />}</QueryView>
      <SavedNetworks />
      <p className="mt-4 max-w-prose text-dim">
        Everything here is what the PC with the scanner agent hears. The page reads it every 2 minutes while it is open, and scans at most once a minute.
      </p>
    </>
  );
}
