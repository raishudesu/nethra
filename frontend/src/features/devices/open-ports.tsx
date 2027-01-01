import Link from "next/link";
import { Empty, ErrorText, Panel, QueryView, Time } from "@/components/ui";
import type { DeviceDetail, DeviceServices, Overview } from "@/lib/types";
import { useOverview } from "../overview/queries";
import { useScans } from "../scans/queries";
import { ActiveScan } from "../scans/scan-controls";
import { PortWarnings } from "../security/ports-to-check";
import { useDeviceServices, useInspectDevice } from "./queries";

function Inspect({ device, overview: { activeScan, agent } }: { device: DeviceDetail; overview: Overview }) {
  const inspect = useInspectDevice(device.id);
  const scans = useScans();
  const last = scans.data?.find((scan) => scan.scanType === "Services" && scan.targetDeviceId === device.id);

  if (activeScan?.scanType === "Services" && activeScan.targetDeviceId === device.id) {
    return <ActiveScan scan={activeScan} onCancel={inspect.reset} />;
  }
  const offline = device.status === "Offline";
  return (
    <>
      <button type="button" className="btn" disabled={offline || activeScan !== null || inspect.isPending} onClick={() => inspect.mutate()}>
        {inspect.isPending ? "Starting…" : "Inspect ports"}
      </button>
      <p className="mt-2 text-dim">
        {offline
          ? "The device is offline. Nethra can inspect it when it is online again."
          : activeScan
            ? "Another scan is active. You can inspect this device when it has finished."
            : agent?.connected
              ? "Nethra tries to connect to a short list of common ports. It sends no data to them."
              : "The agent is disconnected. An inspection waits until it is back."}
      </p>
      <div role="status">
        {last?.status === "Failed" && <p className="mt-2 text-bad wrap-anywhere">The last inspection failed. {last.error}</p>}
        {last?.status === "Cancelled" && <p className="mt-2">The last inspection was cancelled.</p>}
      </div>
      <ErrorText error={inspect.error} />
    </>
  );
}

function Results({ inspectedAt, services }: DeviceServices) {
  if (!inspectedAt) return <Empty>Nethra has not inspected the ports of this device yet.</Empty>;
  return (
    <>
      {services.length === 0 ? <Empty>None of the ports that Nethra tries was open.</Empty> : (
        <table className="data-table">
          <thead><tr><th scope="col">Port</th><th scope="col">Protocol</th><th scope="col">Usual use</th></tr></thead>
          <tbody>
            {services.map(({ port, protocol, serviceName }) => (
              <tr key={`${protocol}${port}`}>
                <td className="font-mono">{port}</td>
                <td>{protocol.toUpperCase()}</td>
                <td className="wrap-anywhere">{serviceName ? `Usually ${serviceName}` : <span className="text-dim">Not known</span>}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <PortWarnings openPorts={services.map(({ port }) => port)} />
      <p className="border-t border-line px-4 py-2 text-dim">
        Last inspected <Time iso={inspectedAt} />.
        {services.length > 0 && " The usual use comes from the port number. Nethra did not check what is running there."}
        {" "}You get an alert when a later inspection finds another open port. Nethra inspects only when you ask.
      </p>
    </>
  );
}

function Ports({ device, overview }: { device: DeviceDetail; overview: Overview }) {
  const services = useDeviceServices(device.id);
  return (
    <>
      <div className="border-b border-line p-4">
        {overview.serviceInspectionEnabled ? <Inspect device={device} overview={overview} /> : (
          <p className="text-dim">
            Port inspection is off. You can turn it on in the <Link href="/settings" className="link">settings</Link>.
          </p>
        )}
      </div>
      <QueryView query={services}>{(data) => <Results {...data} />}</QueryView>
    </>
  );
}

export function OpenPorts({ device }: { device: DeviceDetail }) {
  const overview = useOverview();
  return (
    <Panel title="Open ports" className="lg:col-span-2">
      <QueryView query={overview}>
        {(data) => data.serviceInspectionEnabled === undefined
          ? <Empty>This API version cannot inspect ports. Update the API to use this.</Empty>
          : <Ports device={device} overview={data} />}
      </QueryView>
    </Panel>
  );
}
