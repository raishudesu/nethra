import { Empty, Panel, QueryView } from "@/components/ui";
import { countTypes } from "../devices/device";
import { useDevices } from "../devices/queries";

export function DeviceTypes() {
  const devices = useDevices();
  return (
    <Panel title="Device types">
      <QueryView query={devices}>
        {(all) => all.length === 0 ? <Empty>No devices yet.</Empty> : (
          <ul className="space-y-2 p-4">
            {countTypes(all).map(({ label, count }) => (
              <li key={label}>
                <div className="flex justify-between gap-3">
                  <span className="min-w-0 wrap-anywhere">{label}</span>
                  <span className="font-mono">{count}</span>
                </div>
                <div aria-hidden="true" className="h-1.5 rounded-r bg-accent" style={{ width: `${(count / all.length) * 100}%` }} />
              </li>
            ))}
          </ul>
        )}
      </QueryView>
    </Panel>
  );
}
