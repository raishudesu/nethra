"use client";

import {
  createColumnHelper, createSortedRowModel, rowSortingFeature, tableFeatures, useTable, type SortFn,
} from "@tanstack/react-table";
import Link from "next/link";
import { useMemo, useState } from "react";
import { Empty, ErrorText, QueryView, Time } from "@/components/ui";
import { useOverview } from "@/features/overview/queries";
import { useStartScan } from "@/features/scans/queries";
import { ApiError } from "@/lib/api";
import { ipToNumber } from "@/lib/ip";
import type { Device } from "@/lib/types";
import { devicesCsv } from "./csv";
import { allTags, deviceName, effectiveType, filterDevices, type DeviceFilter } from "./device";
import { StatusLabel, TrustLabel, TypeLabel } from "./labels";
import { useDevices } from "./queries";

const features = tableFeatures({ rowSortingFeature, sortedRowModel: createSortedRowModel() });
const helper = createColumnHelper<typeof features, Device>();

const collator = new Intl.Collator(undefined, { numeric: true, sensitivity: "base" });
const byValue: SortFn<typeof features, Device> = (a, b, column) => {
  const [x, y] = [a.getValue(column), b.getValue(column)];
  return typeof x === "number" && typeof y === "number" ? x - y : collator.compare(String(x), String(y));
};
const sorting = { sortFn: byValue, sortUndefined: "last", sortDescFirst: false } as const;

const columns = helper.columns([
  helper.accessor(deviceName, {
    id: "name", header: "Name", ...sorting,
    cell: ({ row: { original: device } }) => (
      <>
        {/* The link covers the whole row. */}
        <Link href={`/devices/${device.id}`} className="font-medium wrap-anywhere after:absolute after:inset-0 hover:text-accent hover:underline">
          {deviceName(device)}
        </Link>
        {device.isGateway && <span className="text-dim"> Gateway</span>}
        <span className="block text-dim md:hidden">Trust: <TrustLabel trust={device.trustStatus} /></span>
        {effectiveType(device) && <span className="block wrap-anywhere lg:hidden"><TypeLabel device={device} /></span>}
        {device.tags && device.tags.length > 0 && <span className="block text-dim wrap-anywhere">{device.tags.join(", ")}</span>}
        {device.manufacturer && <span className="block text-dim wrap-anywhere max-md:hidden lg:hidden">{device.manufacturer}</span>}
      </>
    ),
  }),
  helper.accessor((device) => (device.ipAddress ? ipToNumber(device.ipAddress) : undefined), {
    id: "ip", header: "IP address", ...sorting,
    cell: ({ row }) => <span className="font-mono whitespace-nowrap">{row.original.ipAddress ?? "None"}</span>,
  }),
  helper.accessor("macAddress", {
    id: "mac", header: "MAC address", ...sorting,
    cell: ({ row }) => <span className="font-mono whitespace-nowrap">{row.original.macAddress}</span>,
  }),
  helper.accessor((device) => device.manufacturer ?? undefined, {
    id: "manufacturer", header: "Manufacturer", ...sorting,
    cell: ({ row: { original: device } }) =>
      device.manufacturer
        ? <span className="wrap-anywhere">{device.manufacturer}</span>
        : <span className="text-dim">{device.isRandomizedMac ? "Private MAC" : "Not known"}</span>,
  }),
  helper.accessor((device) => effectiveType(device)?.label, {
    id: "type", header: "Type", ...sorting,
    cell: ({ row }) => <span className="wrap-anywhere"><TypeLabel device={row.original} /></span>,
  }),
  helper.accessor("status", { id: "status", header: "Status", ...sorting, cell: ({ row }) => <StatusLabel status={row.original.status} /> }),
  helper.accessor("trustStatus", { id: "trust", header: "Trust", ...sorting, cell: ({ row }) => <TrustLabel trust={row.original.trustStatus} /> }),
  helper.accessor((device) => Date.parse(device.lastSeenAt), {
    id: "lastSeen", header: "Last seen", ...sorting, sortDescFirst: true,
    cell: ({ row }) => <Time iso={row.original.lastSeenAt} />,
  }),
]);

const visibility: Record<string, string> = {
  mac: "max-md:hidden",
  trust: "max-md:hidden",
  lastSeen: "max-md:hidden",
  manufacturer: "max-lg:hidden",
  type: "max-lg:hidden min-w-28",
};

const noFilter: DeviceFilter = { text: "", status: "", trust: "", tag: "" };

function download(csv: string) {
  const link = document.createElement("a");
  link.href = URL.createObjectURL(new Blob([csv], { type: "text/csv;charset=utf-8" }));
  link.download = `nethra-devices-${new Date().toISOString().slice(0, 10)}.csv`;
  link.click();
  // The browser can still be reading it right after the click.
  setTimeout(() => URL.revokeObjectURL(link.href), 60_000);
}

function DeviceTable({ devices }: { devices: Device[] }) {
  const [filter, setFilter] = useState(noFilter);
  const data = useMemo(() => filterDevices(devices, filter), [devices, filter]);
  // A chosen tag stays in the list after its last device lost it, or the filter would be on without showing.
  const tags = useMemo(() => [...new Set([...allTags(devices), ...(filter.tag ? [filter.tag] : [])])], [devices, filter.tag]);
  const table = useTable({
    features, columns, data,
    initialState: { sorting: [{ id: "ip", desc: false }] },
    getRowId: (device) => device.id,
    enableSortingRemoval: false,
  });

  return (
    <>
      <div className="flex flex-wrap items-end gap-3 border-b border-line p-4">
        <label className="w-full sm:w-72">
          <span className="mb-1 block text-dim">Search</span>
          <input
            type="search" className="field" placeholder="Name, IP, MAC, type, tag or note"
            value={filter.text} onChange={(event) => setFilter({ ...filter, text: event.target.value })}
          />
        </label>
        <label className="flex-1 sm:max-w-36">
          <span className="mb-1 block text-dim">Status</span>
          <select className="field" value={filter.status} onChange={(event) => setFilter({ ...filter, status: event.target.value as DeviceFilter["status"] })}>
            <option value="">All</option>
            <option>Online</option>
            <option>Offline</option>
          </select>
        </label>
        <label className="flex-1 sm:max-w-36">
          <span className="mb-1 block text-dim">Trust</span>
          <select className="field" value={filter.trust} onChange={(event) => setFilter({ ...filter, trust: event.target.value as DeviceFilter["trust"] })}>
            <option value="">All</option>
            <option>Unknown</option>
            <option>Trusted</option>
            <option>Untrusted</option>
          </select>
        </label>
        {tags.length > 0 && (
          <label className="flex-1 sm:max-w-36">
            <span className="mb-1 block text-dim">Tag</span>
            <select className="field" value={filter.tag} onChange={(event) => setFilter({ ...filter, tag: event.target.value })}>
              <option value="">All</option>
              {tags.map((tag) => <option key={tag}>{tag}</option>)}
            </select>
          </label>
        )}
        <div className="flex w-full items-center justify-between gap-3 sm:ml-auto sm:w-auto">
          <p role="status" className="text-dim">{data.length} of {devices.length} shown</p>
          <button type="button" className="btn" disabled={data.length === 0} onClick={() => download(devicesCsv(table.getRowModel().rows.map((row) => row.original)))}>
            Export shown as CSV
          </button>
        </div>
      </div>
      {data.length === 0 ? (
        <div className="px-4 py-6">
          <p className="mb-3">No device matches these filters.</p>
          <button type="button" className="btn" onClick={() => setFilter(noFilter)}>Clear filters</button>
        </div>
      ) : (
        <table className="data-table">
          <thead>
            {table.getHeaderGroups().map((group) => (
              <tr key={group.id}>
                {group.headers.map((header) => {
                  const sorted = header.column.getIsSorted();
                  return (
                    <th
                      key={header.id} scope="col" className={visibility[header.column.id]}
                      aria-sort={sorted ? (sorted === "asc" ? "ascending" : "descending") : undefined}
                    >
                      <button type="button" className={`cursor-pointer whitespace-nowrap hover:text-ink ${sorted ? "text-ink" : ""}`} onClick={header.column.getToggleSortingHandler()}>
                        <table.FlexRender header={header} />
                        <span aria-hidden="true" className="ml-1 inline-block w-3">{sorted ? (sorted === "asc" ? "↑" : "↓") : ""}</span>
                      </button>
                    </th>
                  );
                })}
              </tr>
            ))}
          </thead>
          <tbody>
            {table.getRowModel().rows.map((row) => (
              <tr key={row.id} className="relative hover:bg-bg/60">
                {row.getAllCells().map((cell) => (
                  <td key={cell.id} className={visibility[cell.column.id]}><table.FlexRender cell={cell} /></td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  );
}

function DevicesHeader({ devices }: { devices: ReturnType<typeof useDevices> }) {
  const overview = useOverview();
  const start = useStartScan();
  const activeScan = overview.data?.activeScan;
  // Until the overview is newer than the click, it cannot show the new scan yet.
  const scanning = start.isPending || (start.isSuccess && (activeScan?.id === start.data.id || overview.dataUpdatedAt < start.submittedAt));

  const refresh = () => {
    start.reset();
    if (overview.data?.agent?.connected && !activeScan) start.mutate({ scanType: "Quick" });
    else {
      void devices.refetch();
      void overview.refetch();
    }
  };

  return (
    <div className="mb-4">
      <div className="flex flex-wrap items-center gap-x-4 gap-y-2">
        <h1 className="mr-auto text-xl font-semibold">Devices</h1>
        {devices.data && <span className="text-sm text-dim">List loaded <Time iso={new Date(devices.dataUpdatedAt).toISOString()} /></span>}
        <button type="button" className="btn" disabled={scanning} onClick={refresh}>Refresh</button>
      </div>
      <p role="status" className="text-sm text-dim">{scanning && "Scanning the network. New results appear here."}</p>
      {/* A 409 means that another scan just started, and that one updates the list too. */}
      <ErrorText error={start.error instanceof ApiError && start.error.status === 409 ? null : start.error} />
    </div>
  );
}

export function DevicesScreen() {
  const devices = useDevices();
  return (
    <>
      <DevicesHeader devices={devices} />
      <section aria-label="Device list" className="panel">
        <QueryView query={devices}>
          {(list) => list.length === 0 ? (
            <Empty>No devices yet. Start the scanner agent on a Windows PC in your home network. Its first scan fills this list.</Empty>
          ) : (
            <DeviceTable devices={list} />
          )}
        </QueryView>
      </section>
    </>
  );
}
