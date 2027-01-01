"use client";

import Link from "next/link";
import { useState } from "react";
import { ErrorText, Panel, QueryView, Time } from "@/components/ui";
import type { EarlierNetwork, Router } from "@/lib/types";
import { deviceName } from "../devices/device";
import { useDevices } from "../devices/queries";
import { useAcceptRouter, useJoinNetwork, useRouterInfo } from "./queries";

/** A banner for the overview while an unknown router answers. */
export function RouterNotice() {
  const { data } = useRouterInfo();
  if (!data || data.isAccepted) return null;
  return (
    <div className="notice" role="alert">
      <p><strong>Another router answers on your network.</strong> This is normal after you replaced it. If you did not, check it.</p>
      <Link href="/security" className="btn">Check the router</Link>
    </div>
  );
}

function Changed({ router }: { router: Router }) {
  const accept = useAcceptRouter();
  return (
    <div className="space-y-3 border-b border-line p-4 [&>*]:max-w-prose">
      <p className="font-semibold text-warn">Another device now answers as your router.</p>
      <p>
        Usually this is harmless: you have a new router, or a system with several access points takes turns. But a device can also pretend to be the
        router to read or change your traffic. This is called ARP spoofing.
      </p>
      <ol className="list-decimal space-y-1 pl-5">
        <li>Look for the MAC address on the label of your router, or in its settings. Its last digits can differ a little from the label.</li>
        <li>If it matches the address below, accept it.</li>
        <li>If you do not know it, do not sign in to anything important on this network. Restart the router, and look for an unknown device in the <Link href="/devices" className="link">device list</Link>.</li>
      </ol>
      <div>
        <button type="button" className="btn" disabled={accept.isPending} onClick={() => accept.mutate(router.macAddress!)}>This is my router</button>
        <ErrorText error={accept.error} />
      </div>
    </div>
  );
}

function Earlier({ network: { id, name, devices, sharedDevices, lastSeenAt } }: { network: EarlierNetwork }) {
  const [asked, setAsked] = useState(false);
  const join = useJoinNetwork();
  return (
    <li>
      <p>
        <strong className="wrap-anywhere">{name}</strong>, last seen <Time iso={lastSeenAt} />, with {devices} {devices === 1 ? "device" : "devices"}.{" "}
        {sharedDevices === 0 ? "None of them is here now." : `${sharedDevices} of them ${sharedDevices === 1 ? "is" : "are"} here too.`}
      </p>
      {asked ? (
        <div className="mt-2 space-y-2">
          <p>Nethra then treats both as one network and joins their history. This cannot be undone.</p>
          <div className="flex flex-wrap gap-2">
            <button type="button" className="btn btn-primary" disabled={join.isPending} onClick={() => join.mutate(id)}>{join.isPending ? "Joining…" : "Join them"}</button>
            <button type="button" className="btn" disabled={join.isPending} onClick={() => setAsked(false)}>Cancel</button>
          </div>
        </div>
      ) : <button type="button" className="btn mt-2" onClick={() => setAsked(true)}>This is the same home</button>}
      <ErrorText error={join.error} />
    </li>
  );
}

export function RouterPanel() {
  const router = useRouterInfo();
  const devices = useDevices();
  const name = (macAddress: string) => {
    const device = devices.data?.find((candidate) => candidate.macAddress === macAddress);
    return device && <> (<Link href={`/devices/${device.id}`} className="link wrap-anywhere">{deviceName(device)}</Link>)</>;
  };
  return (
    <Panel title="Router" className="lg:col-span-2">
      <QueryView query={router}>
        {(data) => (
          <>
            {!data.isAccepted && <Changed router={data} />}
            <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1 p-4">
              <dt className="text-dim">Answers now</dt>
              <dd className="min-w-0">{data.macAddress ? <><span className="font-mono">{data.macAddress}</span>{name(data.macAddress)}</> : "Not known yet"}</dd>
              <dt className="text-dim">Accepted</dt>
              <dd className="min-w-0">
                {data.acceptedMacAddresses.length === 0 ? "None yet" : (
                  <ul>{data.acceptedMacAddresses.map((mac) => <li key={mac}><span className="font-mono">{mac}</span>{name(mac)}</li>)}</ul>
                )}
              </dd>
            </dl>
            <p className="max-w-prose px-4 pb-4 text-dim">
              Nethra compares the router with the accepted ones in each scan, and alerts you when another one answers. It notices this from the PC with the
              scanner agent only.
            </p>
            {data.earlierNetworks.length > 0 && (
              <div className="space-y-3 border-t border-line p-4 [&>*]:max-w-prose">
                <h3 className="font-semibold">Did you replace your router, and are devices missing?</h3>
                <p>
                  Nethra knows {data.earlierNetworks.length === 1 ? "another network" : "other networks"} with the same address range. That can be another place,
                  or this home before it got a new router.
                </p>
                <ul className="space-y-3">{data.earlierNetworks.map((network) => <Earlier key={network.id} network={network} />)}</ul>
              </div>
            )}
          </>
        )}
      </QueryView>
    </Panel>
  );
}
