import assert from "node:assert/strict";
import { test } from "node:test";
import type { Device } from "../../lib/types.ts";
import { CARD, columnsFor, placeDevices } from "./layout.ts";

const device = (n: number, more: Partial<Device> = {}): Device => ({
  id: String(n), macAddress: `AA:BB:CC:DD:EE:${n.toString(16).padStart(2, "0")}`, isRandomizedMac: false, ipAddress: null, hostname: null,
  friendlyName: null, manufacturer: null, deviceType: null, isGateway: n === 0, status: "Online", trustStatus: "Unknown",
  firstSeenAt: "2026-01-01T00:00:00Z", lastSeenAt: "2026-01-01T00:00:00Z", ...more,
});
const list = (count: number) => Array.from({ length: count }, (_, n) => device(n));

test("cards never overlap each other, the gateway, or the line down the middle", () => {
  for (const count of [1, 2, 3, 11, 100]) {
    for (const columns of [2, 6]) {
      const { gateway, placed } = placeDevices(list(count), columns);
      assert.equal(gateway?.id, "0");
      assert.equal(placed.length, count - 1);
      const all = [{ x: 0, y: 0 }, ...placed];
      all.forEach((a, i) => all.slice(i + 1).forEach((b) =>
        assert.ok(Math.abs(a.x - b.x) >= CARD.width || Math.abs(a.y - b.y) >= CARD.height, `${count} devices, ${columns} columns`)));
      for (const { x, y } of placed) {
        const hasRowBehind = placed.some((other) => other.y * y > 0 && Math.abs(other.y) > Math.abs(y));
        if (hasRowBehind) assert.ok(Math.abs(x) > CARD.width / 2);
      }
    }
  }
});

test("order, status and address do not move a device, and a new device joins at the end", () => {
  const spots = (devices: Device[]) => new Map(placeDevices(devices, 6).placed.map(({ device: { id }, x, y }) => [id, `${x},${y}`]));
  const before = spots(list(31));
  assert.deepEqual(spots(list(31).reverse().map((d) => ({ ...d, status: "Offline", ipAddress: "10.0.0.9" }))), before);
  const after = spots([device(99, { macAddress: "00:00:00:00:00:00", firstSeenAt: "2026-02-01T00:00:00Z" }), ...list(31)]);
  for (const [id, spot] of before) assert.equal(after.get(id), spot);
});

test("no gateway is reported when none is known", () => {
  const { gateway, placed } = placeDevices([device(1)], 6);
  assert.equal(gateway, undefined);
  assert.deepEqual([placed[0].x, placed[0].y > 0], [0, true]);
});

test("columnsFor gives an even count, at least two", () => {
  assert.equal(columnsFor(326), 2);
  assert.equal(columnsFor(1214), 6);
});
