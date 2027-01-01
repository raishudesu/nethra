import { HourBars } from "@/components/hour-bars";
import { Empty, Panel, QueryView } from "@/components/ui";
import { useActivity } from "./queries";

export function NetworkActivity() {
  const activity = useActivity();
  return (
    <Panel title="Devices seen per hour" aside={<span className="text-dim">Last 24 hours</span>} className="lg:col-span-2">
      <QueryView query={activity}>
        {(hours) => hours.every((hour) => hour.scans === 0) ? <Empty>No scans in the last 24 hours.</Empty> : (
          <HourBars
            label="Devices seen per hour" idle="Point at a bar to read it." max={Math.max(1, ...hours.map((hour) => hour.devices))}
            bars={hours.map(({ start, scans, devices }) => ({
              start,
              value: scans ? devices : null,
              text: scans ? `${devices} ${devices === 1 ? "device" : "devices"}` : "no scans",
            }))}
          />
        )}
      </QueryView>
    </Panel>
  );
}
