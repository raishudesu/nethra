import assert from "node:assert/strict";
import { test } from "node:test";
import type { ConnectionHour } from "../../lib/types.ts";
import { targetBars } from "./connection.ts";

test("targetBars tells lost samples from hours without samples", () => {
  const hour = (samples: number, internetMs: number | null, internetLost: number): ConnectionHour =>
    ({ start: "s", samples, internetMs, internetLost, gatewayMs: 1, gatewayLost: 0, dnsMs: 1, dnsLost: 0 });
  const { latency, loss } = targetBars([hour(0, null, 0), hour(120, null, 120), hour(400, 9.96, 1), hour(120, 20.4, 0)], "internet");
  assert.deepEqual(latency.map(({ text }) => text), ["not measured", "no answer", "10.0 ms", "20 ms"]);
  assert.deepEqual(loss.map(({ value }) => value), [null, 100, 0.25, 0]);
  assert.deepEqual(loss.map(({ text }) => text), ["not measured", "100% (120 of 120)", "1% (1 of 400)", "0% (0 of 120)"]);
});
