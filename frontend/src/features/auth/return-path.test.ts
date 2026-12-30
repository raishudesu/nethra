import assert from "node:assert/strict";
import { test } from "node:test";
import { returnPath } from "./return-path.ts";

test("returnPath keeps a path on this site", () => {
  for (const path of ["/overview", "/devices/1", "/devices?trust=Unknown&q=a%26b#top", "/devices?from=https://evil.example"]) {
    assert.equal(returnPath(path), path);
  }
});

test("returnPath refuses everything else", () => {
  const refused = [
    null, "", "devices", "https://evil.example", "javascript:alert(1)", " /devices", "\\\\evil.example",
    "//evil.example", "///evil.example", "/\\evil.example", "/\\/evil.example", "/\t/evil.example", "/\n\\evil.example",
    "/.//evil.example", "/x/..//evil.example", "/%2e//evil.example", "/.\\\\evil.example", "//[",
  ];
  for (const path of refused) assert.equal(returnPath(path), "/overview", JSON.stringify(path));
});

test("returnPath does not lead back to the sign-in page", () => {
  for (const path of ["/login", "/login/", "/login?next=/login", "/x/../login"]) assert.equal(returnPath(path), "/overview", path);
});
