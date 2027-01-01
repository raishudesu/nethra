"use client";

import { useState } from "react";
import { formatHour } from "@/lib/format";

export type HourBar = { start: string; /** Null when nothing was measured. */ value: number | null; text: string };

/** One bar for each hour. Pointing at a bar, or the arrow keys, show its text above the chart. */
export function HourBars({ label, bars, max, idle }: { label: string; bars: HourBar[]; max: number; idle: string }) {
  const [active, setActive] = useState<number | null>(null);
  const current = active === null ? undefined : bars[active];
  const move = (step: number) => setActive((index) => Math.min(bars.length - 1, Math.max(0, (index ?? bars.length) + step)));

  return (
    <div className="p-4">
      <p className="mb-2 flex justify-between gap-4 text-dim">
        <span role="status">{current ? <><span className="text-ink">{formatHour(current.start)}</span>: {current.text}</> : idle}</span>
        <span aria-hidden="true" className="font-mono">{max}</span>
      </p>
      <div
        role="group" aria-label={`${label}. Use the left and right arrow keys to read each hour.`} tabIndex={0}
        className={`flex h-28 items-stretch border-y border-line ${bars.length > 48 ? "" : "gap-0.5"}`}
        onMouseLeave={() => setActive(null)} onBlur={() => setActive(null)}
        onKeyDown={(event) => {
          if (event.key !== "ArrowLeft" && event.key !== "ArrowRight") return;
          event.preventDefault();
          move(event.key === "ArrowLeft" ? -1 : 1);
        }}
      >
        {bars.map(({ start, value }, index) => (
          <div
            key={start} className={`flex min-w-0 flex-1 flex-col justify-end ${index === active ? "bg-line" : ""}`}
            onMouseEnter={() => setActive(index)} onClick={() => setActive(index)}
          >
            {value !== null && value > 0 && (
              <div className={`bg-accent ${bars.length > 48 ? "" : "rounded-t"}`} style={{ height: `${Math.max(2, (value / max) * 100)}%` }} />
            )}
          </div>
        ))}
      </div>
      <p aria-hidden="true" className="mt-1 flex justify-between gap-4 text-dim">
        <span>{formatHour(bars[0].start)}</span>
        <span>Now</span>
      </p>
    </div>
  );
}
