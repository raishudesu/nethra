import assert from "node:assert/strict";
import { webcrypto } from "node:crypto";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import type { SavedNetwork } from "../../lib/types.ts";
import { createBrowserKey } from "./browser-key.ts";
import { disclaimer } from "./disclaimer.ts";
import { qrPath, wifiQrText } from "./qr.ts";

const network = (part: Partial<SavedNetwork> = {}): SavedNetwork => ({ id: "1", name: "Demo", ssid: "Demo", security: "Wpa2", isHidden: false, ...part });

test("the page and the installer show the same disclaimer", () => {
  const file = readFileSync(new URL("../../../../deployment/wifi-helper/DISCLAIMER.txt", import.meta.url), "utf8");
  assert.deepEqual(disclaimer, file.trim().split(/\r?\n/));
});

test("wifiQrText escapes what has a meaning in the code", () => {
  assert.equal(wifiQrText(network(), "made-up"), "WIFI:T:WPA;P:made-up;S:Demo;;");
  assert.equal(
    wifiQrText(network({ ssid: 'a;T:nopass;"b"', isHidden: true, security: "Wpa3" }), "x\\y,z:\u00fc "),
    'WIFI:T:WPA;P:x\\\\y\\,z\\:\u00fc ;S:a\\;T\\:nopass\\;\\"b\\";H:true;;',
  );
  assert.equal(wifiQrText(network({ security: "EnhancedOpen" }), null), "WIFI:T:nopass;S:Demo;;");
});

test("wifiQrText gives no code that would be wrong", () => {
  assert.equal(wifiQrText(network({ ssid: null }), "made-up"), null);
  for (const security of ["Wep", "Enterprise", "Unknown"] as const) assert.equal(wifiQrText(network({ security }), "made-up"), null);
  assert.equal(wifiQrText(network(), null), null);
});

test("qrPath has the three corner squares and a quiet zone", () => {
  const { size, path } = qrPath("WIFI:T:nopass;S:Demo;;");
  const dark = new Set(path.match(/M\d+ \d+/g));
  assert.equal((size - 8 - 17) % 4, 0);
  for (const [x, y] of [[4, 4], [size - 5, 4], [4, size - 5]]) assert.ok(dark.has(`M${x} ${y}`));
  assert.ok([...dark].every((square) => square.slice(1).split(" ").every((value) => Number(value) >= 4 && Number(value) < size - 4)));
});

test("only the browser that asked can read the answer", async () => {
  const key = await createBrowserKey();
  const algorithm = { name: "RSA-OAEP", hash: "SHA-256" };
  const publicKey = await webcrypto.subtle.importKey("spki", Buffer.from(key.publicKey, "base64"), algorithm, false, ["encrypt"]);
  const encrypted = Buffer.from(await webcrypto.subtle.encrypt(algorithm, publicKey, Buffer.from("made-up \u00fc"))).toString("base64");
  assert.equal(await key.decrypt(encrypted), "made-up \u00fc");
  await assert.rejects((await createBrowserKey()).decrypt(encrypted));
});
