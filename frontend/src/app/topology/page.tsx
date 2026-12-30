import type { Metadata } from "next";
import { TopologyScreen } from "@/features/topology/topology-screen";

export const metadata: Metadata = { title: "Topology" };

export default function Page() {
  return <TopologyScreen />;
}
