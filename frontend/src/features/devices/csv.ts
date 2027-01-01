import type { Device } from "../../lib/types.ts";
import { effectiveType } from "./device.ts";

const columns: [string, (device: Device) => string | null | undefined][] = [
  ["Name", (device) => device.friendlyName],
  ["Advertised name", (device) => device.advertisedName],
  ["Hostname", (device) => device.hostname],
  ["IP address", (device) => device.ipAddress],
  ["MAC address", (device) => device.macAddress],
  ["Manufacturer", (device) => device.manufacturer],
  ["Model", (device) => device.model],
  ["Type", (device) => effectiveType(device)?.label],
  ["Status", (device) => device.status],
  ["Trust", (device) => device.trustStatus],
  ["Tags", (device) => device.tags?.join(", ")],
  ["Note", (device) => device.note],
  ["Open ports", (device) => device.openTcpPorts?.join(", ")],
  ["First seen", (device) => device.firstSeenAt],
  ["Last seen", (device) => device.lastSeenAt],
];

/**
 * Any device on the network can choose its name, and a spreadsheet runs a cell that starts like a formula. An apostrophe makes it text.
 * Also after a semicolon, tab or line break, because a spreadsheet with another separator starts a new cell there, even inside quotes.
 */
const formulaStart = /(^|[;\t\r\n])(\s*[=+\-@＝＋－＠])/g;
const cell = (value: string) => `"${value.replace(formulaStart, "$1'$2").replaceAll('"', '""')}"`;

/** Starts with a byte order mark, because Excel takes the file for another encoding without it. */
export const devicesCsv = (devices: Device[]) =>
  "\uFEFF" + [columns.map(([title]) => title), ...devices.map((device) => columns.map(([, read]) => read(device) ?? ""))]
    .map((row) => `${row.map(cell).join(",")}\r\n`).join("");
