import type { Metadata } from "next";
import { SpeedTestScreen } from "@/features/speed-test/speed-test-screen";

export const metadata: Metadata = { title: "Speed test" };

export default function Page() {
  return <SpeedTestScreen />;
}
