import assert from "node:assert/strict";
import { test } from "node:test";
import type { DnsAnswer } from "@/lib/types";
import { pingSummary, sameAnswer } from "./tools.ts";

test("ping summary counts lost pings but leaves them out of the times", () => {
  assert.equal(pingSummary([4, null, 20, 12]), "3 of 4 pings answered. Average 12 ms, fastest 4.0 ms, slowest 20 ms.");
  assert.equal(pingSummary([null, null]), "0 of 2 pings answered.");
});

test("DNS answers are compared without their order, and only when both are complete", () => {
  const answer = (outcome: DnsAnswer["outcome"], ...records: string[]): DnsAnswer => ({ server: "1.1.1.1", outcome, ms: 1, records });
  assert.equal(sameAnswer([answer("Answered", "1.1.1.1", "1.0.0.1"), answer("Answered", "1.0.0.1", "1.1.1.1")]), true);
  assert.equal(sameAnswer([answer("Answered", "0.0.0.0"), answer("Answered", "1.0.0.1")]), false);
  assert.equal(sameAnswer([answer("NotFound"), answer("Answered")]), false);
  assert.equal(sameAnswer([answer("NotFound"), answer("NotFound")]), true);
  assert.equal(sameAnswer([answer("NoAnswer"), answer("Answered", "1.0.0.1")]), null);
});
