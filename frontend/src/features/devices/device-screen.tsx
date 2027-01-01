"use client";

import Link from "next/link";
import { useId, useState, type ReactNode, type SubmitEvent } from "react";
import { Empty, ErrorText, Panel, QueryView, Time } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { formatDateTime } from "@/lib/format";
import type { DeviceDetail, TrustStatus } from "@/lib/types";
import { DeviceTools } from "../tools/device-tools";
import { detectedTypeLabel, deviceName, splitTags } from "./device";
import { DeviceActivityPanel } from "./device-activity";
import { EventList } from "./event-list";
import { StatusLabel, TrustLabel, TypeLabel, sourceLabels } from "./labels";
import { OpenPorts } from "./open-ports";
import { useDevice, useDeviceHistory, useEditDevice, useSetTrust, type DeviceEdit } from "./queries";
import { advertisedServiceLabel } from "./services";

const typeIdeas = ["Phone", "Tablet", "Computer", "Laptop", "Desktop", "TV", "Speaker", "Camera", "Printer", "Router", "Storage", "Smart home", "Game console"];

/** The tags stay text while the user types, or a comma at the end would disappear. */
type Draft = Omit<DeviceEdit, "tags"> & { tags?: string };

function EditForm({ device }: { device: DeviceDetail }) {
  // Holds only what the user typed, so a background refetch cannot replace it.
  const [draft, setDraft] = useState<Draft>({});
  const edit = useEditDevice(device.id);
  const typeListId = useId();
  const tags = device.tags?.join(", ") ?? "";
  const dirty =
    (draft.note ?? device.note ?? "") !== (device.note ?? "") ||
    (draft.tags ?? tags) !== tags ||
    (draft.friendlyName ?? device.friendlyName ?? "") !== (device.friendlyName ?? "") ||
    (draft.deviceType ?? device.deviceType ?? "") !== (device.deviceType ?? "");

  const change = (part: Draft) => {
    edit.reset();
    setDraft({ ...draft, ...part });
  };
  const acceptDetected = (deviceType: string) => {
    if (!edit.isPending) edit.mutate({ deviceType }, { onSuccess: () => setDraft((rest) => ({ ...rest, deviceType: undefined })) });
  };
  const submit = (event: SubmitEvent) => {
    event.preventDefault();
    if (dirty && !edit.isPending) edit.mutate({ ...draft, tags: draft.tags === undefined ? undefined : splitTags(draft.tags) }, { onSuccess: () => setDraft({}) });
  };

  return (
    <form onSubmit={submit} className="p-4">
      <label className="block">
        <span className="mb-1 block text-dim">Friendly name</span>
        <input
          className="field" maxLength={100} autoComplete="off" readOnly={edit.isPending} placeholder={device.advertisedName ?? device.hostname ?? undefined}
          value={draft.friendlyName ?? device.friendlyName ?? ""} onChange={(event) => change({ friendlyName: event.target.value })}
        />
      </label>
      <label className="mt-3 block">
        <span className="mb-1 block text-dim">Type</span>
        <input
          className="field" maxLength={50} autoComplete="off" readOnly={edit.isPending} list={typeListId}
          value={draft.deviceType ?? device.deviceType ?? ""} onChange={(event) => change({ deviceType: event.target.value })}
        />
      </label>
      {device.detectedType && !device.deviceType && (
        <button type="button" className="btn mt-2" disabled={edit.isPending} onClick={() => acceptDetected(detectedTypeLabel(device.detectedType!))}>
          Use detected type: {detectedTypeLabel(device.detectedType)}
        </button>
      )}
      <datalist id={typeListId}>{typeIdeas.map((type) => <option key={type} value={type} />)}</datalist>
      <label className="mt-3 block">
        <span className="mb-1 block text-dim">Tags, separated by commas (at most 10)</span>
        <input
          className="field" autoComplete="off" readOnly={edit.isPending} placeholder="Work, Living room"
          value={draft.tags ?? tags} onChange={(event) => change({ tags: event.target.value })}
        />
      </label>
      <label className="mt-3 block">
        <span className="mb-1 block text-dim">Note</span>
        <textarea
          className="field" rows={3} maxLength={1000} readOnly={edit.isPending}
          value={draft.note ?? device.note ?? ""} onChange={(event) => change({ note: event.target.value })}
        />
      </label>
      <div className="mt-3 flex flex-wrap items-center gap-2">
        <button className="btn btn-primary" disabled={!dirty || edit.isPending}>{edit.isPending ? "Saving…" : "Save"}</button>
        {dirty && !edit.isPending && <button type="button" className="btn" onClick={() => { edit.reset(); setDraft({}); }}>Undo changes</button>}
        <span role="status" className="text-dim">{edit.isSuccess ? "Saved" : ""}</span>
      </div>
      <ErrorText error={edit.error} />
    </form>
  );
}

const trustOptions: { value: TrustStatus; help: string }[] = [
  { value: "Unknown", help: "You have not reviewed it yet." },
  { value: "Trusted", help: "You know this device." },
  { value: "Untrusted", help: "It should not be here." },
];

function TrustForm({ device }: { device: DeviceDetail }) {
  const setTrust = useSetTrust(device.id);
  const current = setTrust.isPending ? setTrust.variables : device.trustStatus;
  return (
    <fieldset className="border-t border-line p-4">
      <legend className="float-left mb-2 w-full font-semibold">Trust</legend>
      <div className="clear-both space-y-1.5">
        {trustOptions.map(({ value, help }) => (
          <label key={value} className="flex cursor-pointer items-baseline gap-2">
            <input
              type="radio" name={`trust-${device.id}`} className="accent-accent" checked={current === value}
              onChange={() => { if (!setTrust.isPending) setTrust.mutate(value); }}
            />
            <span><TrustLabel trust={value} />: <span className="text-dim">{help}</span></span>
          </label>
        ))}
      </div>
      <p className="mt-2 text-dim">This is a label only. It does not block the device.</p>
      <ErrorText error={setTrust.error} />
    </fieldset>
  );
}

function Fact({ label, mono, children }: { label: string; mono?: boolean; children: ReactNode }) {
  return (
    <div className="grid gap-x-4 px-4 py-1.5 sm:grid-cols-[9rem_1fr]">
      <dt className="text-dim">{label}</dt>
      <dd className={`min-w-0 wrap-anywhere ${mono ? "font-mono" : ""}`}>{children}</dd>
    </div>
  );
}

function Detail({ device }: { device: DeviceDetail }) {
  const history = useDeviceHistory(device.id);
  return (
    <>
      <div className="mb-4 flex flex-wrap items-baseline gap-x-4 gap-y-1">
        <h1 className="text-xl font-semibold wrap-anywhere">{deviceName(device)}</h1>
        <StatusLabel status={device.status} />
        <span>Trust: <TrustLabel trust={device.trustStatus} /></span>
        {device.isGateway && <span>Gateway</span>}
      </div>
      <div className="grid items-start gap-4 lg:grid-cols-3">
        <Panel title="Details" className="lg:col-span-2">
          <dl className="divide-y divide-line">
            <Fact label="IP address" mono>{device.ipAddress ?? "None"}</Fact>
            <Fact label="MAC address" mono>
              {device.macAddress}
              {device.isRandomizedMac && (
                <span className="block font-sans text-dim">
                  Private (randomized) address. The device made it up to avoid tracking, so the manufacturer is not known.
                  If the device changes it, it appears here as a new device.
                </span>
              )}
            </Fact>
            <Fact label="Manufacturer">{device.manufacturer ?? "Not known"}</Fact>
            <Fact label="Model">{device.model ?? "Not known"}</Fact>
            <Fact label="Type">
              <TypeLabel device={device} />
              {device.detectedType && (
                <span className="block text-dim">
                  {device.deviceType && `Detected: ${detectedTypeLabel(device.detectedType)}. `}
                  {device.detectedTypeReason && `Reason: ${device.detectedTypeReason}`}
                </span>
              )}
            </Fact>
            <Fact label="Advertised name">{device.advertisedName ?? "None"}</Fact>
            <Fact label="Hostname">{device.hostname ?? "Not known"}</Fact>
            <Fact label="Network gateway">{device.isGateway ? "Yes, this is the router" : "No"}</Fact>
            <Fact label="First seen">{formatDateTime(device.firstSeenAt)}</Fact>
            <Fact label="Last seen">{formatDateTime(device.lastSeenAt)} (<Time iso={device.lastSeenAt} />)</Fact>
            <Fact label="Last found by">{device.lastDiscoverySources.map((source) => sourceLabels[source]).join(", ") || "Not known"}</Fact>
            <Fact label="Advertised services">
              {device.advertisedServices?.length ? (
                <ul className="space-y-1">
                  {device.advertisedServices.map((service, index) => {
                    const label = advertisedServiceLabel(service);
                    return <li key={index}>{label && `${label} `}<span className="font-mono text-dim">{service}</span></li>;
                  })}
                </ul>
              ) : "None"}
            </Fact>
            <Fact label="Device ID" mono>{device.id}</Fact>
          </dl>
        </Panel>
        <Panel title="Name, type and notes">
          <EditForm device={device} />
          <TrustForm device={device} />
        </Panel>
        <DeviceActivityPanel id={device.id} />
        <OpenPorts device={device} />
        <DeviceTools device={device} />
        <Panel title="Events" className="lg:col-span-2">
          <QueryView query={history}>
            {(events) => events.length === 0 ? <Empty>No events for this device yet.</Empty> : <EventList events={events} />}
          </QueryView>
        </Panel>
        <Panel title="Address history">
          {device.addresses.length === 0 ? <Empty>No addresses recorded.</Empty> : (
            <table className="data-table">
              <thead><tr><th scope="col">IP address</th><th scope="col">First seen</th><th scope="col">Last seen</th></tr></thead>
              <tbody>
                {device.addresses.map((address) => (
                  <tr key={address.ipAddress + address.firstSeenAt}>
                    <td className="font-mono">{address.ipAddress}</td>
                    <td><Time iso={address.firstSeenAt} /></td>
                    <td><Time iso={address.lastSeenAt} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </Panel>
      </div>
    </>
  );
}

export function DeviceScreen({ id }: { id: string }) {
  const device = useDevice(id);
  const missing = device.error instanceof ApiError && device.error.status === 404;
  return (
    <>
      <p className="mb-2"><Link href="/devices" className="link">All devices</Link></p>
      {missing ? (
        <>
          <h1 className="text-xl font-semibold">Device not found</h1>
          <p className="mt-1 text-dim">Nethra has no device with this ID.</p>
        </>
      ) : (
        <QueryView query={device}>{(data) => <Detail device={data} />}</QueryView>
      )}
    </>
  );
}
