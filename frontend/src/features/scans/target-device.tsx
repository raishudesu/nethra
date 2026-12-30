import Link from "next/link";
import { deviceName } from "../devices/device";
import { useDevices } from "../devices/queries";

export function TargetDevice({ id }: { id: string | null | undefined }) {
  const device = useDevices().data?.find((candidate) => candidate.id === id);
  if (!id) return "a device";
  return <Link href={`/devices/${id}`} className="link wrap-anywhere">{device ? deviceName(device) : "a device"}</Link>;
}
