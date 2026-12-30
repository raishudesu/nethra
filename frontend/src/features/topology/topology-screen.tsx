"use client";

import dynamic from "next/dynamic";
import { Empty, QueryView } from "@/components/ui";
import { useDevices } from "../devices/queries";
import { useOverview } from "../overview/queries";

const loading = () => <p className="px-4 py-6 text-dim" role="status">Loading…</p>;
// React Flow is large. A plain import would also reach other pages, which prefetch this route.
const TopologyMap = dynamic(() => import("./topology-map"), { ssr: false, loading });

export function TopologyScreen() {
  const devices = useDevices();
  const network = useOverview().data?.network;
  return (
    <>
      <h1 className="text-xl font-semibold">Topology</h1>
      <p className="mt-1 mb-4 max-w-prose text-dim">
        A line only means that a device shares a subnet with the gateway: switches, access points and wired or wireless links are not known.
      </p>
      <section aria-label="Network map" className="panel">
        <QueryView query={devices}>
          {(list) => list.length === 0 ? (
            <Empty>No devices yet. Start the scanner agent on a Windows PC in your home network. Its first scan fills this map.</Empty>
          ) : (
            <TopologyMap devices={list} gatewayIp={network?.gatewayIp} />
          )}
        </QueryView>
      </section>
    </>
  );
}
