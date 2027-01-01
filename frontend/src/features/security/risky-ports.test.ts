import assert from "node:assert/strict";
import { test } from "node:test";
import { findPortWarnings } from "./risky-ports.ts";

test("findPortWarnings keeps only the open ports and leaves ordinary ones out", () => {
  assert.deepEqual(findPortWarnings([445, 80, 443, 23]).map(({ title, ports }) => [title, ports]), [["Telnet", [23]], ["File sharing", [445]]]);
  assert.deepEqual(findPortWarnings([80, 443, 8080, 9100]), []);
  assert.deepEqual(findPortWarnings([]), []);
});
