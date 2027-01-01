import type { Metadata } from "next";
import { ConnectionScreen } from "@/features/connection/connection-screen";

export const metadata: Metadata = { title: "Connection" };

export default function Page() {
  return <ConnectionScreen />;
}
