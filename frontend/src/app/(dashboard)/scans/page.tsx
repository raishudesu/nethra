import type { Metadata } from "next";
import { ScansScreen } from "@/features/scans/scans-screen";

export const metadata: Metadata = { title: "Scans" };

export default function Page() {
  return <ScansScreen />;
}
