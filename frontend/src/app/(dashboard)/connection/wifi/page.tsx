import type { Metadata } from "next";
import { WifiScreen } from "@/features/connection/wifi-screen";

export const metadata: Metadata = { title: "Wi-Fi" };

export default function Page() {
  return <WifiScreen />;
}
