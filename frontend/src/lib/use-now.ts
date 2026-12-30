import { useSyncExternalStore } from "react";

/** Current time rounded down to `stepMs`, so the value is stable between ticks. */
export function useNow(stepMs = 10_000): number {
  return useSyncExternalStore(
    (onTick) => {
      const timer = setInterval(onTick, stepMs);
      return () => clearInterval(timer);
    },
    () => Math.floor(Date.now() / stepMs) * stepMs,
    () => 0,
  );
}
