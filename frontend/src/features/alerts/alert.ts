import type { Alert, AlertType } from "../../lib/types.ts";

export const alertLabels: Record<AlertType, string> = {
  NewDevice: "New device on the network",
  UntrustedOnline: "Untrusted device is online",
  DeviceGone: "Trusted device has been gone for a long time",
  InternetDown: "The internet connection is down",
  NewOpenPorts: "New open port since the last inspection",
  RouterChanged: "Another device answers as your router",
};

/** What the alert is about: the page to open, and the text that names it. */
export const alertSubject = ({ type, deviceId, deviceName, ipAddress, detail }: Alert) => {
  if (type === "RouterChanged") return { href: "/security", text: `Router ${detail}` };
  if (deviceId === null) return { href: "/connection", text: "Connection" };
  return { href: `/devices/${deviceId}`, text: `${deviceName} (${ipAddress})${detail ? `, ${detail.includes(",") ? "ports" : "port"} ${detail}` : ""}` };
};

/** The unread alerts after a time, the newest first like the list. */
export const alertsSince = (alerts: Alert[], since: string) =>
  alerts.filter((alert) => !alert.readAt && Date.parse(alert.createdAt) > Date.parse(since));
