import type { Alert, AlertType } from "../../lib/types.ts";

export const alertLabels: Record<AlertType, string> = {
  NewDevice: "New device on the network",
  UntrustedOnline: "Untrusted device is online",
  DeviceGone: "Trusted device has been gone for a long time",
};

/** The unread alerts after a time, the newest first like the list. */
export const alertsSince = (alerts: Alert[], since: string) =>
  alerts.filter((alert) => !alert.readAt && Date.parse(alert.createdAt) > Date.parse(since));
