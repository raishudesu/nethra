import Link from "next/link";
import { Empty, Panel, QueryView } from "@/components/ui";
import { deviceName } from "../devices/device";
import { useDevices } from "../devices/queries";
import { findPortWarnings, portWarnings, type PortWarning } from "./risky-ports";

const portText = (ports: number[]) => `${ports.length === 1 ? "port" : "ports"} ${ports.join(", ")}`;

function Advice({ warning: { why, step } }: { warning: PortWarning }) {
  return <p className="max-w-prose"><span className="text-dim">{why}</span> {step}</p>;
}

/** The warnings for one device. Shows nothing when there are none. */
export function PortWarnings({ openPorts }: { openPorts: number[] }) {
  const warnings = findPortWarnings(openPorts);
  if (warnings.length === 0) return null;
  return (
    <div className="border-t border-line p-4">
      <h3 className="font-semibold text-warn">Worth checking</h3>
      <ul className="mt-2 space-y-3">
        {warnings.map((warning) => (
          <li key={warning.title}>
            <p className="font-semibold">{warning.title}, {portText(warning.ports)}</p>
            <Advice warning={warning} />
          </li>
        ))}
      </ul>
    </div>
  );
}

/** The same warnings for the whole network, each with the devices it is about. */
export function PortsToCheck() {
  const devices = useDevices();
  return (
    <Panel title="Ports worth checking" className="lg:col-span-2">
      <QueryView query={devices}>
        {(all) => {
          const found = portWarnings.flatMap((warning) => {
            const open = all.flatMap((device) => {
              const match = findPortWarnings(device.openTcpPorts ?? []).find(({ title }) => title === warning.title);
              return match ? [{ device, ports: match.ports }] : [];
            });
            return open.length > 0 ? [{ warning, open }] : [];
          });
          return (
            <>
              {found.length === 0 ? <Empty>Nothing found on the devices you have inspected. Nethra tries a short list of ports only, so this does not prove that a device is safe.</Empty> : (
                <ul className="divide-y divide-line">
                  {found.map(({ warning, open }) => (
                    <li key={warning.title} className="px-4 py-3">
                      <h3 className="font-semibold">{warning.title}</h3>
                      <Advice warning={warning} />
                      <ul className="mt-1 flex flex-wrap gap-x-6 gap-y-1">
                        {open.map(({ device, ports }) => (
                          <li key={device.id} className="wrap-anywhere">
                            <Link href={`/devices/${device.id}`} className="link">{deviceName(device)}</Link> <span className="text-dim">{portText(ports)}</span>
                          </li>
                        ))}
                      </ul>
                    </li>
                  ))}
                </ul>
              )}
              <p className="border-t border-line px-4 py-2 text-dim">
                These are the ports of the last inspection of each device. An open port is not a problem in itself. Nethra inspects a device only when you ask,
                so it notices a change at the next inspection.
              </p>
            </>
          );
        }}
      </QueryView>
    </Panel>
  );
}
