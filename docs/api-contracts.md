# Nethra API contracts (v1)

The shared contract between `backend/`, `scanner-agent/` and `frontend/`. If code and this file disagree, one of them is a bug.

- Base URL: `http://localhost:5080/api/v1`
- JSON, camelCase. Enums are PascalCase strings. Timestamps are ISO 8601 UTC. IDs are GUIDs.
- Errors use RFC 9457 problem details (`application/problem+json`): 400 validation, 401 bad agent key, 404 not found, 409 conflict.
- MAC addresses are upper case and colon separated: `AA:BB:CC:DD:EE:FF`.

## Scope and trust boundaries

This version covers discover, identify and monitor (milestones 1 to 4 of `initial-plan.md`, plus MAC vendor lookup).

There is no dashboard login yet (milestone 7). Until there is, Docker publishes the API and the frontend on `127.0.0.1` only, the API accepts only the hosts `localhost` and `127.0.0.1`, and CORS allows only the configured frontend origin (for `localhost`, also the same origin written as `127.0.0.1`).

Agent endpoints (`/agents/*`) require the header `X-Agent-Key`, equal to `AGENT_API_KEY`. The comparison is constant time. The API refuses to start if the key is missing or shorter than 32 characters.

## Enums

| Enum | Values |
| --- | --- |
| DeviceStatus | `Online`, `Offline` |
| TrustStatus | `Unknown`, `Trusted`, `Untrusted` |
| ScanType | `Quick` (ARP only), `Full` (ARP, ICMP and hostname lookup) |
| ScanStatus | `Pending`, `Running`, `Completed`, `Failed`, `Cancelled` |
| ScanTrigger | `Scheduled`, `Manual` |
| DiscoverySource | `Arp`, `Icmp` |
| DeviceEventType | `Discovered`, `Online`, `Offline`, `IpChanged`, `TrustChanged` |

## Dashboard endpoints

### GET /overview

```json
{
  "totalDevices": 24, "onlineDevices": 18, "offlineDevices": 6, "unknownDevices": 3,
  "network": { "id": "guid", "name": "Wi-Fi", "subnet": "192.168.1.0/24", "gatewayIp": "192.168.1.1" },
  "agent": { "id": "guid", "name": "MY-PC", "connected": true, "lastHeartbeatAt": "..." },
  "activeScan": null,
  "recentEvents": []
}
```

`network` and `agent` are null until an agent registers. `activeScan` is a Scan or null. `recentEvents` holds the latest 20 DeviceEvent items. `unknownDevices` counts devices with trust status `Unknown`. An agent is connected when its last heartbeat is under 30 seconds old. Counts, device lists and scan lists cover the active network only.

### Devices

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| GET | `/devices` | | `Device[]`, not paged. `GET /devices?trust=Unknown` filters. |
| GET | `/devices/{id}` | | `DeviceDetail` |
| PATCH | `/devices/{id}` | `{ "friendlyName": "TV", "deviceType": "TV" }` | `DeviceDetail` |
| PUT | `/devices/{id}/trust` | `{ "trustStatus": "Trusted" }` | `DeviceDetail` |
| GET | `/devices/{id}/history` | | `DeviceEvent[]`, newest first, at most 200 |

PATCH: an absent property is left alone; null or a blank string clears it. `friendlyName` is at most 100 characters and `deviceType` at most 50.

```json
{
  "id": "guid", "macAddress": "AA:BB:CC:DD:EE:FF", "isRandomizedMac": false,
  "ipAddress": "192.168.1.105", "hostname": "android-device", "friendlyName": null,
  "manufacturer": "Example Manufacturer", "deviceType": null, "isGateway": false,
  "status": "Online", "trustStatus": "Unknown",
  "firstSeenAt": "...", "lastSeenAt": "..."
}
```

`DeviceDetail` is `Device` plus `"addresses": [{ "ipAddress": "...", "firstSeenAt": "...", "lastSeenAt": "..." }]`, latest first, and `"lastDiscoverySources": ["Arp", "Icmp"]`.

`DeviceEvent`: `{ "id": "guid", "deviceId": "guid", "deviceName": "TV", "type": "IpChanged", "detail": "192.168.1.4 -> 192.168.1.9", "occurredAt": "..." }`. `deviceName` is the friendly name, else hostname, else MAC address. `detail` can be null.

### Scans

| Method | Path | Body | Returns |
| --- | --- | --- | --- |
| POST | `/scans` | `{ "scanType": "Full" }` | 201 `Scan`; 409 if a scan is already active or no network is registered |
| GET | `/scans` | | `Scan[]`, newest first, at most 100 |
| GET | `/scans/{id}` | | `Scan` |
| POST | `/scans/{id}/cancel` | | `Scan`; 409 if already finished |

`Scan`: `{ "id", "scanType", "trigger", "status", "createdAt", "startedAt", "completedAt", "deviceCount", "attempts", "error" }`. `startedAt`, `completedAt`, `deviceCount` and `error` can be null.

## Agent endpoints

### POST /agents/register

Idempotent by agent name. Creates or updates the agent and its network, and marks that network active.

```json
{ "name": "MY-PC", "network": { "name": "Wi-Fi", "subnet": "192.168.1.0/24", "gatewayIp": "192.168.1.1", "gatewayMac": "AA:BB:CC:DD:EE:FF" } }
```

Returns `{ "agentId": "guid", "networkId": "guid" }`. `gatewayMac` can be null. The subnet must be a canonical RFC 1918 IPv4 network with a prefix from /22 to /30, and the gateway must be inside it; otherwise 400. The network is matched by gateway MAC when known, else by subnet.

### POST /agents/heartbeat

Sent every 10 seconds, including during a scan. Body: `{ "agentId": "guid", "currentScanId": null }`.

Returns `{ "cancelCurrentScan": false }`. When `currentScanId` is set, this renews the job lease, and `cancelCurrentScan` is true if that scan is no longer `Running`. An unknown agent returns 404, and the agent registers again.

### GET /agents/jobs/next?agentId={guid}

Polled every 3 seconds. Atomically claims the oldest pending scan for the agent's network. Returns 204 when there is none, else 200:

```json
{ "scanId": "guid", "scanType": "Full", "subnet": "192.168.1.0/24", "attempt": 1, "timeoutSeconds": 180 }
```

The agent fails the job instead of scanning if `subnet` is not the subnet of its own adapter.

### POST /agents/jobs/{scanId}/results

```json
{
  "agentId": "guid", "attempt": 1, "observedAt": "...",
  "devices": [{ "macAddress": "AA:BB:CC:DD:EE:FF", "ipAddress": "192.168.1.105", "hostname": "android-device", "discoverySources": ["Arp", "Icmp"] }]
}
```

Returns 204. At most 1024 devices. Every IP must be inside the network subnet. `hostname` can be null, and null never erases a stored hostname. The same MAC can appear with several IPs. Resubmitting results that were already stored returns 204 and changes nothing. A scan that is not running, or an attempt that is not the current one, returns 409.

### POST /agents/jobs/{scanId}/complete

Body: `{ "agentId": "guid", "attempt": 1, "succeeded": true, "error": null }`. Returns 204, also when repeated. Success without stored results returns 409. A failure is retried until 3 attempts have been made, then the scan is `Failed`.

## Processing rules

- The API resolves `manufacturer` from the IEEE OUI list; the agent does not send it. Randomized (locally administered) MACs have no manufacturer.
- A device is identified by network and MAC address. Randomized MACs are flagged, not merged by guesswork.
- An IP change adds an address row and never overwrites one.
- Only a successfully completed scan counts as a cycle. A device missing from 3 consecutive cycles becomes `Offline`. Being seen resets the count and makes it `Online`.
- A lease lasts 60 seconds and heartbeats renew it. An expired lease counts as a failed attempt.
- One active (`Pending` or `Running`) scan per network, enforced by the database.
- Scheduled scans: quick every 60 seconds, full every 5 minutes, only while the agent is connected. Both are configurable.

## Real time

SignalR hub at `http://localhost:5080/hubs/network`. One server-to-client message, `changed`, with no payload, sent after devices, scans, events or agent connectivity change. Clients refetch their data.
