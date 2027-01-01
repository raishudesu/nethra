import { HourBars } from "@/components/hour-bars";
import { Empty, Panel, QueryView } from "@/components/ui";
import { useDeviceActivity } from "./queries";

export function DeviceActivityPanel({ id }: { id: string }) {
  const activity = useDeviceActivity(id);
  return (
    <Panel title="Scans that found this device, in %" aside={<span className="text-dim">Last 7 days</span>} className="lg:col-span-3">
      <QueryView query={activity}>
        {(hours) => hours.every((hour) => hour.scans === 0) ? <Empty>No scans since this device was found, or none in the last 7 days.</Empty> : (
          <HourBars
            label="Scans that found this device, in percent" max={100} idle="Each bar is one hour. A sleeping device can miss scans."
            bars={hours.map(({ start, scans, seen }) => ({
              start,
              value: scans ? (seen / scans) * 100 : null,
              text: scans ? `found by ${seen} of ${scans} scans` : "no scans",
            }))}
          />
        )}
      </QueryView>
    </Panel>
  );
}
