import assert from "node:assert/strict";
import { test } from "node:test";
import type { WifiBand, WifiNetwork } from "@/lib/types";
import { channelHints, overlaps } from "./wifi.ts";

const place = (band: WifiBand, channel: number, widthMhz: number | null = 20) => ({ band, channel, widthMhz });
const network = (band: WifiBand, channel: number, widthMhz: number | null = 20, rest: Partial<WifiNetwork> = {}): WifiNetwork => ({
  name: "x", signalDbm: -60, band, channel, widthMhz, security: "Wpa2", isConnected: false, isOwn: false, ...rest,
});
const own = { isConnected: true, isOwn: true };

test("at 2.4 GHz only channels 5 apart are free of each other", () => {
  assert.equal(overlaps(place("Ghz2", 1), place("Ghz2", 6)), false);
  assert.equal(overlaps(place("Ghz2", 1), place("Ghz2", 5)), true);
  assert.equal(overlaps(place("Ghz2", 1, 40), place("Ghz2", 6)), true);
});

test("at 5 and 6 GHz a wide channel covers its whole block", () => {
  assert.equal(overlaps(place("Ghz5", 36, 80), place("Ghz5", 48)), true);
  assert.equal(overlaps(place("Ghz5", 36, 80), place("Ghz5", 52)), false);
  assert.equal(overlaps(place("Ghz5", 100, 160), place("Ghz5", 128)), true);
  assert.equal(overlaps(place("Ghz5", 149, 80), place("Ghz5", 161)), true);
  assert.equal(overlaps(place("Ghz5", 36), place("Ghz5", 40)), false);
  assert.equal(overlaps(place("Ghz6", 1, 80), place("Ghz6", 13)), true);
  assert.equal(overlaps(place("Ghz6", 1, 80), place("Ghz6", 17)), false);
  assert.equal(overlaps(place("Ghz5", 149), place("Ghz6", 149)), false);
});

test("a clearly emptier channel is suggested, out of 1, 6 and 11", () => {
  const crowd = [network("Ghz2", 1), network("Ghz2", 2), network("Ghz2", 3), network("Ghz2", 6)];
  const [hint] = channelHints([network("Ghz2", 1, 20, own), ...crowd]);
  assert.equal(hint.count, 3);
  assert.deepEqual(hint.better, { label: "channel 11", count: 0 });
});

test("nothing is suggested for a small gain, for weak networks, or without an own network", () => {
  assert.equal(channelHints([network("Ghz2", 1, 20, own), network("Ghz2", 1)])[0].better, null);
  const weak = Array.from({ length: 4 }, () => network("Ghz2", 1, 20, { signalDbm: -85 }));
  assert.equal(channelHints([network("Ghz2", 1, 20, own), ...weak])[0].count, 0);
  assert.deepEqual(channelHints([network("Ghz2", 1)]), []);
});

test("the own access points are not counted, and each band has its own hint", () => {
  const mesh = network("Ghz2", 1, 20, { isOwn: true });
  const hints = channelHints([network("Ghz5", 36, 80, own), network("Ghz5", 40, 20, { isOwn: true }), mesh]);
  assert.deepEqual(hints.map(({ own, count }) => [own.band, count]), [["Ghz2", 0], ["Ghz5", 0]]);
});

test("at 5 GHz only blocks without radar checks are suggested, and never for an unknown or 160 MHz width", () => {
  const crowd = Array.from({ length: 3 }, () => network("Ghz5", 100, 80));
  const better = (widthMhz: number | null) => channelHints([network("Ghz5", 100, widthMhz, own), ...crowd])[0].better?.label;
  assert.equal(better(80), "channels 36 to 48");
  assert.equal(better(160), undefined);
  assert.equal(better(null), undefined);
  const six = Array.from({ length: 5 }, () => network("Ghz6", 1, 80));
  assert.equal(channelHints([network("Ghz6", 1, 80, own), ...six])[0].better, null);
});
