import assert from "node:assert/strict";
import { test } from "node:test";
import type { Alert } from "../../lib/types.ts";
import { alertsSince, alertSubject } from "./alert.ts";

test("alertsSince leaves out read alerts and those already shown", () => {
  const alert = (id: string, createdAt: string, readAt: string | null = null): Alert =>
    ({ id, deviceId: "d", deviceName: "TV", ipAddress: "192.168.1.7", type: "NewDevice", createdAt, readAt });
  const list = [
    alert("new", "2027-01-01T10:00:02+00:00"),
    alert("read", "2027-01-01T10:00:02+00:00", "2027-01-01T10:00:03+00:00"),
    alert("shown", "2027-01-01T10:00:01.123456+00:00"),
  ];
  assert.deepEqual(alertsSince(list, "2027-01-01T10:00:01.123456+00:00").map(({ id }) => id), ["new"]);
  assert.deepEqual(alertSubject(list[0]), { href: "/devices/d", text: "TV (192.168.1.7)" });
  assert.equal(alertSubject({ ...list[0], type: "NewOpenPorts", detail: "23" }).text, "TV (192.168.1.7), port 23");
  assert.equal(alertSubject({ ...list[0], type: "NewOpenPorts", detail: "23, 445" }).text, "TV (192.168.1.7), ports 23, 445");
  const network = { ...list[0], deviceId: null, deviceName: null, ipAddress: null };
  assert.equal(alertSubject({ ...network, type: "InternetDown" }).href, "/connection");
  assert.deepEqual(alertSubject({ ...network, type: "RouterChanged", detail: "00:00:03:00:00:99" }), { href: "/security", text: "Router 00:00:03:00:00:99" });
});
