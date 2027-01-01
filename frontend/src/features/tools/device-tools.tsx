import { Panel } from "@/components/ui";
import type { DeviceDetail, ToolType } from "@/lib/types";
import { useTool } from "./queries";
import { ToolOutput } from "./tool-output";

export function DeviceTools({ device }: { device: DeviceDetail }) {
  const tool = useTool();
  const offline = device.status === "Offline";
  const button = (type: ToolType, label: string) => (
    <button type="button" className="btn" disabled={tool.busy} onClick={() => tool.start({ type, deviceId: device.id })}>{label}</button>
  );
  return (
    <Panel title="Tools">
      <div className="p-4">
        <div className="flex flex-wrap gap-2">
          {button("Ping", "Ping")}
          {button("Traceroute", "Traceroute")}
          {offline && button("WakeOnLan", "Send wake-up packet")}
        </div>
        {offline && (
          <>
            <p className="mt-2 text-dim">
              The wake-up packet (Wake-on-LAN) works only when the device supports it and has it turned on, which is often limited to a network cable.
            </p>
            {device.isRandomizedMac && (
              <p className="mt-2 text-warn">It will probably not work here, because this device uses a private (randomized) MAC address.</p>
            )}
            <p className="mt-2 text-dim">Another device can have the address {device.ipAddress} by now and answer a ping.</p>
          </>
        )}
        <ToolOutput tool={tool} />
      </div>
    </Panel>
  );
}
