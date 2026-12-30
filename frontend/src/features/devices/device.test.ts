import assert from "node:assert/strict";
import { test } from "node:test";
import type { Device } from "../../lib/types.ts";
import { deviceName, filterDevices } from "./device.ts";

const base: Device = {
  id: "1", macAddress: "AA:BB:CC:DD:EE:01", isRandomizedMac: false, ipAddress: "192.168.1.20", hostname: "living-tv",
  friendlyName: null, manufacturer: "Sony", deviceType: "TV", isGateway: false, status: "Online", trustStatus: "Trusted",
  firstSeenAt: "2026-01-01T00:00:00Z", lastSeenAt: "2026-01-01T00:00:00Z",
};
const bare: Device = {
  ...base, id: "2", macAddress: "02:00:00:00:00:02", hostname: null, manufacturer: null, deviceType: null, ipAddress: null,
  status: "Offline", trustStatus: "Unknown",
};
const ids = (filter: Partial<Parameters<typeof filterDevices>[1]>) =>
  filterDevices([base, bare], { text: "", status: "", trust: "", ...filter }).map((device) => device.id);

test("filterDevices combines text, status and trust", () => {
  assert.deepEqual(ids({}), ["1", "2"]);
  assert.deepEqual(ids({ text: " SONY  tv " }), ["1"]);
  assert.deepEqual(ids({ text: "null" }), []);
  assert.deepEqual(ids({ status: "Offline" }), ["2"]);
  assert.deepEqual(ids({ text: "sony", trust: "Unknown" }), []);
});

test("a MAC address matches with any separator", () => {
  for (const text of ["aa:bb:cc", "AA-BB-CC", "aabbcc"]) assert.deepEqual(ids({ text }), ["1"]);
});

test("deviceName falls back to hostname, then MAC address", () => {
  assert.equal(deviceName({ ...base, friendlyName: "TV" }), "TV");
  assert.equal(deviceName(base), "living-tv");
  assert.equal(deviceName(bare), "02:00:00:00:00:02");
});
