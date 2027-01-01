import type { Metadata } from "next";
import { ToolsScreen } from "@/features/tools/tools-screen";

export const metadata: Metadata = { title: "Tools" };

export default function Page() {
  return <ToolsScreen />;
}
