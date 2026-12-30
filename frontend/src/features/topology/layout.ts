import type { Device } from "../../lib/types.ts";

export const CARD = { width: 172, height: 92 };
const GAP = { x: 16, y: 40 };
/** Below this zoom the card text is too small to read. */
export const READABLE_ZOOM = 0.85;

/** Cards per row that fit at a readable zoom. Even, so the line down the middle never runs behind a card. */
export function columnsFor(width: number): number {
  const fit = Math.floor((width - 2 * GAP.x) / READABLE_ZOOM / (CARD.width + GAP.x));
  return Math.max(2, fit - (fit % 2));
}

export type Placed = { device: Device; x: number; y: number };

/**
 * Puts the gateway at 0,0 and fills rows of devices outwards from it, below and above in turn.
 * Positions are card centres. They depend only on which devices exist, so status or address changes move nothing.
 */
export function placeDevices(devices: Device[], columns: number): { gateway: Device | undefined; placed: Placed[] } {
  // More than one device can carry the flag after a router was replaced.
  const gateways = devices.filter((device) => device.isGateway);
  const gateway = gateways.find((device) => device.status === "Online") ?? gateways[0];
  const others = devices
    .filter((device) => device !== gateway)
    // Oldest first, so a new device joins at the outside.
    .sort((a, b) => Date.parse(a.firstSeenAt) - Date.parse(b.firstSeenAt) || (a.macAddress < b.macAddress ? -1 : 1));
  const perRow = Math.min(columns, Math.ceil(others.length / 2));

  const placed = others.map((device, index) => {
    const row = Math.floor(index / perRow);
    const inRow = Math.min(perRow, others.length - row * perRow);
    const distance = Math.floor(row / 2) + 1;
    return {
      device,
      x: ((index % perRow) - (inRow - 1) / 2) * (CARD.width + GAP.x),
      y: (row % 2 ? -distance : distance) * (CARD.height + GAP.y),
    };
  });
  return { gateway, placed };
}

export const EDGE_OFFSET = GAP.y / 2;
export const ROW_HEIGHT = CARD.height + GAP.y;
