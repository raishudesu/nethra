import assert from "node:assert/strict";
import { test } from "node:test";
import { formatDuration, formatRelative } from "./format.ts";
import { ipToNumber, subnetRange } from "./ip.ts";

test("IP addresses compare by number, not by text", () => {
  const sorted = ["192.168.1.10", "192.168.2.1", "192.168.1.9", "10.0.0.200"].sort((a, b) => ipToNumber(a) - ipToNumber(b));
  assert.deepEqual(sorted, ["10.0.0.200", "192.168.1.9", "192.168.1.10", "192.168.2.1"]);
});

test("subnetRange gives the first address and the size", () => {
  assert.deepEqual(subnetRange("192.168.4.0/22"), { start: ipToNumber("192.168.4.0"), size: 1024 });
  assert.equal(subnetRange("10.0.0.4/30").size, 4);
});

test("formatRelative", () => {
  const now = Date.parse("2026-01-31T12:00:00Z");
  assert.equal(formatRelative("2026-01-31T12:00:20Z", now), "just now");
  assert.equal(formatRelative("2026-01-31T11:59:10Z", now), "1 min ago");
  assert.equal(formatRelative("2026-01-31T09:01:00Z", now), "2 h ago");
  assert.equal(formatRelative("2026-01-30T11:00:00Z", now), "1 day ago");
});

test("formatDuration never goes negative and carries minutes", () => {
  assert.equal(formatDuration(5000, 0), "0 s");
  assert.equal(formatDuration(0, 59_700), "1 min 0 s");
  assert.equal(formatDuration(0, 134_000), "2 min 14 s");
});
