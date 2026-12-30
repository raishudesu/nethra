import type { Metadata } from "next";
import { Suspense } from "react";
import { DeviceScreen } from "@/features/devices/device-screen";

export const metadata: Metadata = { title: "Device" };

async function Device({ params }: Pick<PageProps<"/devices/[id]">, "params">) {
  return <DeviceScreen id={(await params).id} />;
}

export default function Page({ params }: PageProps<"/devices/[id]">) {
  return (
    <Suspense fallback={<p className="text-dim">Loading…</p>}>
      <Device params={params} />
    </Suspense>
  );
}
