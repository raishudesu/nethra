import assert from "node:assert/strict";
import { test } from "node:test";
import { monthlyGigabytes, testMegabytes } from "./data-use.ts";

test("the data use follows from the speed and the interval", () => {
  assert.equal(testMegabytes({ downloadMbps: 100, uploadMbps: 50 }), 150);
  assert.equal(monthlyGigabytes(200, 24), 6);
  assert.equal(monthlyGigabytes(200, 6), 24);
});
