import assert from "node:assert/strict";
import { test } from "node:test";
import type { Device } from "../../lib/types.ts";
import { countTypes, deviceName, effectiveType, filterDevices } from "./device.ts";
import { advertisedServiceLabel } from "./services.ts";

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

test("search covers what a device advertises and its detected type", () => {
  const plug: Device = { ...bare, id: "3", advertisedName: "Hall Lamp", model: "HS100", detectedType: "SmartHome" };
  const find = (text: string) => filterDevices([base, bare, plug], { text, status: "", trust: "" }).map((device) => device.id);
  for (const text of ["hall lamp", "hs100", "smarthome", "smart home"]) assert.deepEqual(find(text), ["3"]);
  assert.deepEqual(find("undefined"), []);
});

test("effectiveType prefers the type of the user", () => {
  assert.deepEqual(effectiveType({ ...base, detectedType: "Speaker" }), { label: "TV", detected: false });
  assert.deepEqual(effectiveType({ ...bare, detectedType: "Console" }), { label: "Game console", detected: true });
  assert.equal(effectiveType(bare), null);
});

test("advertisedServiceLabel knows common types and ignores the rest", () => {
  assert.equal(advertisedServiceLabel("_googlecast._tcp.local."), "Google Cast");
  assert.equal(advertisedServiceLabel("urn:schemas-upnp-org:device:MediaRenderer:1"), "Media player (DLNA)");
  for (const text of ["constructor", "__proto__", "_made-up._tcp", ""]) assert.equal(advertisedServiceLabel(text), undefined);
});

test("deviceName falls back to advertised name, hostname, then MAC address", () => {
  assert.equal(deviceName({ ...base, friendlyName: "TV", advertisedName: "Bravia" }), "TV");
  assert.equal(deviceName({ ...base, advertisedName: "Bravia" }), "Bravia");
  assert.equal(deviceName(base), "living-tv");
  assert.equal(deviceName(bare), "02:00:00:00:00:02");
});

test("countTypes merges typed and detected types and puts unknown last", () => {
  const typed = (deviceType: string | null, detectedType: Device["detectedType"] = null): Device => ({ ...base, deviceType, detectedType });
  assert.deepEqual(countTypes([typed(null), typed(null), typed(null), typed("Phone"), typed("tv"), typed(null, "TV")]), [
    { label: "tv", count: 2 }, { label: "Phone", count: 1 }, { label: "Not known", count: 3 },
  ]);
  assert.deepEqual(countTypes([]), []);
});
