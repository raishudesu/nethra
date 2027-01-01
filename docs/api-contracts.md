# Nethra API contracts (v1)

The shared contract between `backend/`, `scanner-agent/` and `frontend/`. If code and this file disagree, one of them is a bug.

- Base URL: `/api/v1`
- JSON, camelCase. Enums are PascalCase strings. Timestamps are ISO 8601 UTC. IDs are GUIDs.
- Errors use RFC 9457 problem details (`application/problem+json`): 400 validation, 401 no session or bad agent key, 403 foreign origin, 404 not found, 409 conflict.
- MAC addresses are upper case and colon separated: `AA:BB:CC:DD:EE:FF`.

## Scope and trust boundaries

This version covers discover, identify and monitor (the milestones of `initial-plan.md`), plus the speed test, the connection monitor and the tools.

Browsers reach everything through one origin. A Caddy proxy sends `/api/*` and `/hubs/*` to the API and the rest to the frontend, so the dashboard uses relative URLs and there is no CORS policy at all.

| Address | Use |
| --- | --- |
| `http://localhost:3000`, `http://127.0.0.1:3000` | Dashboard on this PC, through Caddy. Always bound to loopback. |
| `https://<LAN_HOST>:3443` | Dashboard on the home network, through Caddy with its own certificate authority. Bound to loopback unless `LAN_BIND` is changed. |
| `http://localhost:5080` | The API itself, for the scanner agent and the Wi-Fi password helper. Always bound to loopback. |

The API accepts only the hosts `localhost`, `127.0.0.1` and `LAN_HOST`. Unsafe methods and the hub reject an `Origin` header that is not the origin of the request itself (403). The API takes the original scheme from Caddy's `X-Forwarded-Proto`.

Agent endpoints (`/agents/*`) require the header `X-Agent-Key`, equal to `AGENT_API_KEY`. The comparison is constant time. The API refuses to start if the key is missing or shorter than 32 characters.

Helper endpoints (`/helper/*`) require the header `X-Helper-Key`, which a helper gets by pairing. Neither key opens the endpoints of the other. Caddy answers 404 for both groups.

## Enums

| Enum | Values |
| --- | --- |
| DeviceStatus | `Online`, `Offline` |
| TrustStatus | `Unknown`, `Trusted`, `Untrusted` |
| DetectedType | `Router`, `Phone`, `Computer`, `TV`, `Speaker`, `Printer`, `Camera`, `Console`, `Storage`, `SmartHome` |
| ScanType | `Quick` (ARP only), `Full` (ARP, ICMP, hostname lookup, mDNS and SSDP), `Services` (open ports of one device), `SpeedTest` (the internet connection of the agent PC) |
| ScanStatus | `Pending`, `Running`, `Completed`, `Failed`, `Cancelled` |
| ScanTrigger | `Scheduled`, `Manual` |
| DiscoverySource | `Arp`, `Icmp`, `Mdns`, `Ssdp` |
| ToolType | `Ping`, `Traceroute`, `DnsLookup`, `WakeOnLan`, `Wifi` |
| ToolStatus | `Pending`, `Running`, `Completed`, `Failed` |
| DnsRecordType | `A`, `AAAA`, `CNAME`, `MX`, `NS`, `TXT` |
| DnsOutcome | `Answered`, `NotFound`, `Truncated`, `Failed`, `NoAnswer` |
| WifiState | `Ready`, `Off`, `NoAdapter`, `Refused` (Windows does not allow it) |
| WifiBand | `Ghz2` (2.4 GHz), `Ghz5`, `Ghz6` |
| WifiSecurity | `Unknown`, `Open`, `EnhancedOpen`, `Wep`, `Wpa`, `Wpa2`, `Wpa2Wpa3`, `Wpa3`, `Enterprise` |
| SavedNetworkSecurity | `Unknown`, `Open`, `EnhancedOpen`, `Wep`, `Wpa`, `Wpa2`, `Wpa3`, `Enterprise` |
| HelperRequestKind | `List`, `Show` |
| HelperOutcome | `Done`, `NoPassword`, `NotReadable`, `Enterprise`, `UnknownNetwork`, `TooMany`, `Failed` |
| DeviceEventType | `Discovered`, `Online`, `Offline`, `IpChanged`, `TrustChanged` |

## Sign-in

There is one administrator and no user name. The password is `ADMIN_PASSWORD`; the API refuses to start if it is missing or shorter than 12 characters. To change it, change the setting and restart, which also ends every session.

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/auth/login` | `{ "password": "..." }` | 204 and the session cookie; 401 if wrong; 429 with `Retry-After` after too many attempts |
| POST | `/auth/logout` | | 204, also without a session |
| GET | `/auth/session` | | 204 with a session, else 401 |

The cookie is `HttpOnly`, `SameSite=Strict`, `Secure` on HTTPS, and lasts 7 days from the last use. It survives an API restart. Every dashboard endpoint and the SignalR hub require it and answer 401 without it, never a redirect. Only `/auth/login`, `/auth/logout`, `/health`, the agent endpoints and the helper endpoints work without it. The agent key does not open dashboard endpoints, and the cookie does not open agent endpoints.

At most 10 failed attempts are allowed per minute, counted for all clients together because the proxy and Docker hide client addresses. The Nethra password for saved Wi-Fi passwords counts here too. Failed and successful sign-ins are logged without the password.

## Dashboard endpoints

### GET /overview

```json
{
  "totalDevices": 24, "onlineDevices": 18, "offlineDevices": 6, "unknownDevices": 3,
  "network": { "id": "guid", "name": "Wi-Fi", "subnet": "192.168.1.0/24", "gatewayIp": "192.168.1.1" },
  "agent": { "id": "guid", "name": "MY-PC", "connected": true, "lastHeartbeatAt": "..." },
  "activeScan": null,
  "serviceInspectionEnabled": false,
  "recentEvents": []
}
```

`network` and `agent` are null until an agent registers. `activeScan` is a Scan or null. `recentEvents` holds the latest 20 DeviceEvent items. `unknownDevices` counts devices with trust status `Unknown`. An agent is connected when its last heartbeat is under 30 seconds old. Counts, device lists and scan lists cover the active network only.

### GET /activity

24 items, one for each hour, oldest first: `{ "start": "...", "scans": 60, "devices": 18 }`. `scans` counts completed quick and full scans, `devices` the different devices they found. With 0 scans, nothing is known about that hour.

### GET /connection

```json
{
  "enabled": true,
  "latest": { "measuredAt": "...", "gatewayMs": 2.4, "internetMs": 18.1, "dnsMs": 21.7, "failure": null },
  "hours": [{ "start": "...", "samples": 120, "gatewayMs": 2.5, "gatewayLost": 0, "internetMs": 18.4, "internetLost": 1, "dnsMs": 20.9, "dnsLost": 0 }],
  "outages": [{ "id": "guid", "kind": "Internet", "startedAt": "...", "endedAt": null }]
}
```

`latest` is null when the newest sample is older than 2 minutes: the state is then not known. `hours` has 24 items, oldest first, with the median latency of the samples that got an answer and the number that got none. With 0 samples, nothing is known about that hour. `outages` holds the latest 50, newest first, and `endedAt` is null while an outage lasts. `kind` and `failure` are `Router`, `Internet` or `Dns`.

### Settings

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/settings` | | `Settings` |
| PUT | `/settings` | `Settings`, complete | `Settings`; 400 if a value is missing or out of range |

`Settings`: `{ "quickScanSeconds": 60, "fullScanSeconds": 300, "offlineThreshold": 3, "goneAfterHours": 24, "serviceInspectionEnabled": false, "connectionMonitorEnabled": true, "speedTestHours": 0, "historyDays": 365 }`. The intervals are from 10 to 86400, the threshold from 1 to 100, and `goneAfterHours` from 0 (never) to 8760. `speedTestHours` is 0 (never), 6, 12, 24 or 168, and `historyDays` is 0 (keep everything), 90, 180 or 365. The environment variables only fill these at the first start. Changes apply at once.

### Saved Wi-Fi passwords

Off at first. `/settings` does not contain it, because turning it on needs more than a session.

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/wifi-passwords` | | `{ "enabled": true, "paired": true, "connected": true, "outdated": false }` |
| POST | `/wifi-passwords/enable` | `{ "adminPassword": "...", "acceptedRisks": true }` | `{ "pairingCode": "...", "expiresAt": "..." }`. Turns it on, or gives a new code. A helper from before loses its access. |
| POST | `/wifi-passwords/disable` | | 204. The helper loses its access at once. |
| POST | `/wifi-passwords/networks` | | `[{ "id": "guid", "name": "Home", "ssid": "Home", "security": "Wpa2", "isHidden": false }]`; 409 |
| POST | `/wifi-passwords/show` | `{ "adminPassword": "...", "networkId": "guid", "publicKey": "base64" }` | `{ "outcome": "Done", "encryptedPassword": "base64" }`; 409 |

- `enable` and `show` answer 400 when the password is wrong (not 401, which means that the session ended), when the risks are not accepted, and over plain HTTP from anything but `localhost` and `127.0.0.1`. They answer 429 with `Retry-After` after too many attempts.
- 409 says in `detail` what is wrong: turned off, not paired, not running, too old, or no answer within 8 seconds.
- `connected` means that the helper asked for a request in the last 15 seconds.
- `name` is cleaned for display. `ssid` is the exact name, or null when it is not valid UTF-8 or has control characters.
- `publicKey` is a new RSA key of 2048 to 4096 bits as SPKI. `encryptedPassword` is RSA-OAEP with SHA-256 over the UTF-8 password, and null unless the outcome is `Done`.

### Alerts

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/alerts` | | `Alert[]`, newest first, at most 100 |
| POST | `/alerts/read` | `{ "until": "..." }` | 204. Marks alerts created up to that time as read. |

`Alert`: `{ "id", "deviceId", "deviceName", "ipAddress", "type", "detail", "createdAt", "readAt" }`. `readAt` is null while it is unread. `deviceId`, `deviceName` and `ipAddress` are null when the alert is about the network itself (`InternetDown`, `RouterChanged`). `detail` holds the ports of `NewOpenPorts` as `"23, 445"`, and the MAC address of `RouterChanged`. It is null for the others.

| Type | Created when |
| --- | --- |
| `NewDevice` | A scan finds a device for the first time. The first scan of a network creates none. |
| `UntrustedOnline` | An untrusted device comes back online |
| `DeviceGone` | A completed scan misses a trusted device that went offline at least `goneAfterHours` ago. Once for each absence. |
| `InternetDown` | An outage of kind `Internet` or `Router` starts, or one of kind `Dns` turns into one. Once for each outage, and not when it was already over when its samples arrived. |
| `NewOpenPorts` | A completed inspection finds ports that the previous completed inspection of the device did not find. One alert for all of them. A port that was in such an alert in the last 30 days is left out. The first inspection creates none. |
| `RouterChanged` | A scan finds a router that is not accepted. At most once a day for each MAC address. |

### Router

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/router` | | `Router`; 404 before an agent registers |
| POST | `/router/accept` | `{ "macAddress": "00:00:03:00:00:99" }` | 204. 409 if another router answers by now. |
| POST | `/router/join` | `{ "networkId": "guid" }` | 204. Joins the active network with an earlier one, which then is the active one. 404 if it does not exist, 409 if it is the active one or has another subnet. |

```json
{
  "ipAddress": "192.168.1.1", "macAddress": "00:00:03:00:00:99", "isAccepted": false,
  "acceptedMacAddresses": ["00:00:03:00:00:01"],
  "earlierNetworks": [{ "id": "guid", "name": "Wi-Fi", "devices": 14, "sharedDevices": 2, "lastSeenAt": "..." }]
}
```

`macAddress` is the router that answers now, and null before one is known. The first one is accepted. `earlierNetworks` are the other networks with the same subnet. They are other places, or this home before it got a new router. `sharedDevices` counts their devices that are in the active network too. Joining keeps the devices, names and history of both, and accepts the router. Where both have a name or a trust status for a device, the earlier one stays. It cannot be undone.

### Speed tests

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/speed-tests` | | 201 `Scan` of type `SpeedTest`; 409 if a scan is already active or no network is registered |
| GET | `/speed-tests` | | `{ "scanId", "measuredAt", "downloadMbps", "uploadMbps", "latencyMs", "trigger" }[]`, newest first, at most 100 |

### Tools

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/tools` | See below | 201 ToolRun; 400; 404 unknown device; 409 when another tool runs, the agent is disconnected or the device does not fit; 429 with `Retry-After` after 20 starts in a minute |
| GET | `/tools/{id}` | | ToolRun; 404 after 10 minutes or an API restart |

| Type | Body |
| --- | --- |
| `Ping`, `Traceroute` | `type` and either `deviceId` or `target`, a host name or IPv4 address |
| `DnsLookup` | `type`, `target` (a name) and `recordType` |
| `WakeOnLan` | `type` and `deviceId`. The device must be offline. The MAC address comes from the database. |
| `Wifi` | Only `type`. Reads the Wi-Fi adapter of the agent PC. |

```json
{
  "id": "guid", "type": "Traceroute", "target": "example.com", "recordType": null, "status": "Completed", "createdAt": "...", "error": null,
  "result": {
    "address": "93.184.215.14",
    "pings": [12.5, null],
    "hops": [{ "address": "192.168.1.1", "ms": 2.6 }, { "address": null, "ms": null }], "reached": true,
    "dns": [{ "server": "192.168.1.1", "outcome": "Answered", "ms": 4.2, "records": ["93.184.215.14"] }],
    "wifi": {
      "state": "Ready", "carriesNetwork": true, "scannedAt": "...",
      "connection": { "name": "Home", "signalDbm": -52, "band": "Ghz5", "channel": 100, "widthMhz": 80, "receiveMbps": 720.5, "sendMbps": 648.5, "generation": 6, "security": "Wpa3" },
      "nearby": [{ "name": null, "signalDbm": -70, "band": "Ghz2", "channel": 6, "widthMhz": 20, "security": "Wpa2", "isConnected": false, "isOwn": false }]
    }
  }
}
```

Only the fields of the tool are set; the example shows all of them. `address` is the one that was contacted. A null ping or hop got no answer. `dns` holds first the DNS server of the agent PC and then `1.1.1.1`. Records are untrusted text, cleaned and cut to 200 characters. `error` is set when the status is `Failed`, and `result` when it is `Completed`. A completed `WakeOnLan` means that the packet was sent, not that the device woke up.

In `wifi`, every state but `Ready` comes without the rest. `connection` is null when the adapter is not connected, and `carriesNetwork` is false when the agent reaches the home network over another adapter. `nearby` has one item for each access point, the connected one first and then the strongest, at most 100. It is null when the adapter could not scan yet. `isOwn` means the same name as the connected network. A null `name` is a hidden network, and a null `generation` a standard older than Wi-Fi 4. Names are untrusted text. There are no BSSIDs.

The dashboard asks for the result until it is there. Tools send no `changed`.

An IPv4 address must be written as four decimal numbers, and be public or in the subnet of the active network. See [security.md](security.md). The agent checks it again, after it resolved a name.

### Devices

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/devices` | | `Device[]`, not paged. `GET /devices?trust=Unknown` filters. |
| GET | `/devices/{id}` | | `DeviceDetail` |
| PATCH | `/devices/{id}` | `{ "friendlyName": "TV", "deviceType": "TV", "note": "...", "tags": ["Work"] }` | `DeviceDetail` |
| PUT | `/devices/{id}/trust` | `{ "trustStatus": "Trusted" }` | `DeviceDetail` |
| GET | `/devices/{id}/history` | | `DeviceEvent[]`, newest first, at most 200 |
| GET | `/devices/{id}/activity` | | 168 items, one for each hour, oldest first: `{ "start": "...", "scans": 60, "seen": 58 }`. Leaves out scans from before the device was found. |
| GET | `/devices/{id}/services` | | `{ "inspectedAt": null, "services": [{ "port": 22, "protocol": "Tcp", "serviceName": "SSH" }] }` |
| POST | `/devices/{id}/services/inspect` | | 201 `Scan` of type `Services`; 409 if inspection is disabled, a scan is active, or the device is offline |

PATCH: an absent property is left alone; null or a blank string clears it. `friendlyName` is at most 100 characters `deviceType` at most 50 and `note` at most 1000. `tags` replaces all tags of the device; null or an empty list clears them. At most 10 tags of at most 30 characters, without commas and control characters. A tag that differs from another only in case is dropped.

```json
{
  "id": "guid", "macAddress": "AA:BB:CC:DD:EE:FF", "isRandomizedMac": false,
  "ipAddress": "192.168.1.105", "hostname": "android-device", "friendlyName": null,
  "manufacturer": "Example Manufacturer", "deviceType": null, "isGateway": false,
  "note": null, "tags": ["Work"],
  "advertisedName": "Living Room TV", "model": "Chromecast", "detectedType": "TV", "openTcpPorts": [8009],
  "status": "Online", "trustStatus": "Unknown",
  "firstSeenAt": "...", "lastSeenAt": "..."
}
```

`DeviceDetail` is `Device` plus `"addresses": [{ "ipAddress": "...", "firstSeenAt": "...", "lastSeenAt": "..." }]`, latest first, `"lastDiscoverySources": ["Arp", "Icmp"]`, `"detectedTypeReason": "Reports the model Chromecast"` (null when `detectedType` is null) and `"advertisedServices": ["_googlecast._tcp"]`.

`advertisedName`, `model` and `detectedType` can be null. `deviceType` is what the user typed and always wins over `detectedType` in the dashboard.

`DeviceEvent`: `{ "id": "guid", "deviceId": "guid", "deviceName": "TV", "type": "IpChanged", "detail": "192.168.1.4 -> 192.168.1.9", "occurredAt": "..." }`. `deviceName` is the friendly name, else advertised name, else hostname, else MAC address. `detail` can be null.

### Scans

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/scans` | `{ "scanType": "Full", "sources": ["Icmp", "Mdns"] }` | 201 `Scan`; 400 for `Services` and `SpeedTest`, or for `sources` with `Quick`; 409 if a scan is already active or no network is registered |
| GET | `/scans` | | `Scan[]`, newest first, at most 100 |
| GET | `/scans/{id}` | | `Scan` |
| POST | `/scans/{id}/cancel` | | `Scan`; 409 if already finished |

`Scan`: `{ "id", "scanType", "trigger", "status", "createdAt", "startedAt", "completedAt", "deviceCount", "attempts", "error", "targetDeviceId", "sources" }`. `targetDeviceId` is set only for `Services` scans, whose `deviceCount` is null, as it is for `SpeedTest`. `sources` is optional in the request and chooses what a full scan uses besides the hostname lookup; ARP is always added. Null means everything. `startedAt`, `completedAt`, `deviceCount` and `error` can be null.

## Agent endpoints

### POST /agents/register

Idempotent by agent name. Creates or updates the agent and its network, and marks that network active.

```json
{ "name": "MY-PC", "network": { "name": "Wi-Fi", "subnet": "192.168.1.0/24", "gatewayIp": "192.168.1.1", "gatewayMac": "AA:BB:CC:DD:EE:FF" } }
```

Returns `{ "agentId": "guid", "networkId": "guid" }`. `gatewayMac` can be null. The subnet must be a canonical RFC 1918 IPv4 network with a prefix from /22 to /30, and the gateway must be inside it; otherwise 400. The network is matched by gateway MAC when known, current or accepted, else by subnet. When no network has the gateway MAC, a new one is created. If its first scan finds at least 3 devices of an earlier network with the same subnet, both are the same home: the API joins them and creates a `RouterChanged` alert. The agent keeps its ids.

### POST /agents/heartbeat

Sent every 10 seconds, including during a scan. Body: `{ "agentId": "guid", "currentScanId": null }`.

Returns `{ "cancelCurrentScan": false, "monitorConnection": true, "toolRequests": true }`. `monitorConnection` is the setting `connectionMonitorEnabled`; an agent that does not get it, from an older API, must not measure. `toolRequests` is always true, and an agent that does not get it must not ask for tools. When `currentScanId` is set, this renews the job lease, and `cancelCurrentScan` is true if that scan is no longer `Running`. An unknown agent returns 404, and the agent registers again.

### POST /agents/connection

Samples of the connection, sent every 30 seconds while `monitorConnection` is true. At most 500.

```json
{ "agentId": "guid", "samples": [{ "measuredAt": "...", "gatewaySeen": true, "gatewayMs": 2.4, "internetMs": 18.1, "dnsMs": null }] }
```

A time is from 0 to 60000 milliseconds, and null when there was no answer. `gatewaySeen` is true when the router answered a ping or ARP. Returns 204. A sample is identified by the network and `measuredAt` in whole milliseconds, so sending it again changes nothing. Samples from more than a day ago or an hour ahead are ignored. An unknown agent returns 404.

### GET /agents/tools/next?agentId={guid}

Waits up to 10 seconds for a tool request, then answers 204. Otherwise 200, and the request is `Running`:

```json
{ "id": "guid", "type": "DnsLookup", "subnet": "192.168.1.0/24", "target": "example.com", "recordType": "A" }
```

`target` is the MAC address for `WakeOnLan`, and only a label for `Wifi`. The agent polls only when the heartbeat answer has `toolRequests`. 404 for an unknown agent.

A request that no agent takes within 6 seconds fails with a message about updating the agent. One without a result after 20 seconds fails too.

### POST /agents/tools/{id}/result

`{ "agentId": "guid", "error": null, "address": null, "pings": null, "hops": null, "reached": false, "dns": null, "wifi": null }`, with the fields of `result` above. At most 10 pings, 30 hops and 2 DNS answers with 20 records each, and 100 Wi-Fi networks. 204, or 409 when the request is not running for this agent.

### GET /agents/jobs/next?agentId={guid}

Polled every 3 seconds. Atomically claims the oldest pending scan for the agent's network. Returns 204 when there is none, else 200:

```json
{ "scanId": "guid", "scanType": "Full", "subnet": "192.168.1.0/24", "attempt": 1, "timeoutSeconds": 180, "target": null, "sources": null }
```

For a `Services` scan, `target` is `{ "ipAddress": "192.168.1.20", "macAddress": "AA:BB:CC:DD:EE:FF" }`.

The agent fails the job instead of scanning if `subnet` is not the subnet of its own adapter.

### POST /agents/jobs/{scanId}/results

```json
{
  "agentId": "guid", "attempt": 1, "observedAt": "...",
  "devices": [{ "macAddress": "AA:BB:CC:DD:EE:FF", "ipAddress": "192.168.1.105", "hostname": "android-device", "discoverySources": ["Arp", "Icmp"],
    "advertised": { "name": "Living Room TV", "model": "Chromecast", "manufacturer": "Google", "services": ["_googlecast._tcp"] } }]
}
```

`advertised` is optional and can be null, as can each field in it. `services` holds mDNS service types and SSDP device types, at most 50 of at most 200 characters. The other strings are at most 200 characters. All of it is untrusted text that any device on the network can choose.

Returns 204. At most 1024 devices. Every IP must be inside the network subnet. `hostname` can be null, and null never erases a stored hostname. The same MAC can appear with several IPs. Resubmitting results that were already stored returns 204 and changes nothing. A scan that is not running, or an attempt that is not the current one, returns 409.

### POST /agents/jobs/{scanId}/services

Results of a `Services` scan. Body: `{ "agentId": "guid", "attempt": 1, "observedAt": "...", "macAddress": "AA:BB:CC:DD:EE:FF", "openTcpPorts": [22, 80] }`. Returns 204, with the same repeat and 409 rules as `/results`. The MAC must be that of the target. Each results endpoint returns 409 for a scan of the other kind.

### POST /agents/jobs/{scanId}/speed

Result of a `SpeedTest` scan. Body: `{ "agentId": "guid", "attempt": 1, "observedAt": "...", "downloadMbps": 93.5, "uploadMbps": 20.1, "latencyMs": 12.4 }`. Returns 204, with the same repeat and 409 rules as `/results`.

### POST /agents/jobs/{scanId}/complete

Body: `{ "agentId": "guid", "attempt": 1, "succeeded": true, "error": null }`. Returns 204, also when repeated. Success without stored results returns 409. A failure is retried until 3 attempts have been made, then the scan is `Failed`.

## Helper endpoints

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/helper/pair` | `{ "code": "..." }` | `{ "key": "..." }`, shown once. Works without a key. 401 if the code is wrong, used or older than 10 minutes. |
| GET | `/helper/requests/next?protocol=1` | | `{ "id": "guid", "kind": "Show", "networkId": "guid", "publicKey": "base64" }` once, or 204 after 10 seconds. `networkId` and `publicKey` are null for `List`. |
| POST | `/helper/requests/{id}/answer` | `{ "outcome": "Done", "networks": [{ "id", "security", "isHidden", "ssid" }], "encryptedPassword": null }` | 204; 409 if nobody waits any more |

`networks` holds at most 500 items. A helper with another `protocol` gets no requests and counts as `outdated`.

## Processing rules

- The API resolves `manufacturer` from the IEEE OUI list, which has no entry for randomized (locally administered) MACs.
- A device is identified by network and MAC address. Randomized MACs are flagged, not merged by guesswork.
- An IP change adds an address row and never overwrites one.
- Only a successfully completed scan counts as a cycle. A device missing from `offlineThreshold` consecutive cycles becomes `Offline`. Being seen resets the count and makes it `Online`.
- A lease lasts 60 seconds and heartbeats renew it. An expired lease counts as a failed attempt.
- One active (`Pending` or `Running`) scan per network, enforced by the database.
- Scheduled scans: quick every 60 seconds, full every 5 minutes, only while the agent is connected. Both are settings. A full scan with chosen `sources` counts as a quick one for the schedule.
- Each device that a scan finds is stored as an observation and kept for 30 days. The activity endpoints are made from these.
- `manufacturer` falls back to the advertised manufacturer when the OUI list has none, also for randomized MACs.
- Advertised data is only collected by full scans. A null or missing value never erases a stored one.
- The API infers `detectedType` from evidence (gateway flag, advertised services and model, open ports, manufacturer). It stays null when the evidence is weak. The reason names the evidence.
- Service inspection is off unless `serviceInspectionEnabled` is set. It runs only when a user asks for it, on one known device. The agent tries TCP connections to a short fixed port list built into the agent, sends no data, and checks by ARP before and after that the address still belongs to the target MAC; otherwise it fails the job. New results replace the old ones.
- `serviceName` is the usual use of the port number, not a verified identification. It can be null.
- A speed test runs when a user asks for it, or every `speedTestHours`. The schedule counts from the latest speed test, whether it was manual, failed or cancelled, so a test that fails waits for the next turn after its 3 attempts, and time in which the PC was off is made up by one test at most. A full scan that is due goes first. The agent exchanges test data with `speed.cloudflare.com`, which therefore sees the public IP address of the network.
- `Services` and `SpeedTest` scans do not count as cycles, do not touch online state, and do not count towards the schedule.

- A sample fails as `Dns` when only DNS gave no answer, as `Internet` when `1.1.1.1` gave none, and as `Router` when the router was not seen either. 3 failed samples in a row are an outage. Its kind is the worst one that lasted for 3 samples in a row. It ends with the first good sample.
- No samples means not known, never down. After 2 minutes without samples, an outage ends at its last failed sample, and failures before the gap do not count towards a new one.
- Samples and outages are kept for 30 days.
- Scans and device events older than `historyDays` are deleted every hour, in batches. Active scans, scans with a speed test result, and the latest event of each type for each device are kept. Devices, addresses, alerts and speed tests are never deleted.

## Real time

SignalR hub at `/hubs/network`. One server-to-client message, `changed`, with no payload, sent after devices, scans, events, agent connectivity or outages change. Connection samples alone do not send it. Clients refetch their data.
