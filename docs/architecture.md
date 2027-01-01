# Architecture

Nethra is one API with one database, one dashboard, and one scanner agent outside Docker. This file also covers the system design that the plan listed separately.

```plaintext
Browser -> Caddy proxy -> Next.js dashboard
                       -> ASP.NET Core API -> PostgreSQL
Scanner agent (Windows) -> ASP.NET Core API (loopback, port 5080)
Scanner agent -> home network, and speed.cloudflare.com for a speed test, and 1.1.1.1 and DNS to monitor the connection
```

| Part | Responsibility |
| --- | --- |
| `backend/src/Nethra.Domain` | Entities and rules: when a device is offline, when its address changed, its likely type |
| `backend/src/Nethra.Infrastructure` | EF Core, migrations, manufacturer list |
| `backend/src/Nethra.Api` | One file for each use case under `Features/`, sign-in, the SignalR hub, `NetworkMonitor` |
| `scanner-agent/` | Scans, and reports over HTTP. Keeps no data. |
| `frontend/src/features` | One folder for each part of the dashboard |

## How a scan runs

1. A user, or `NetworkMonitor` on its schedule, adds a `Pending` scan. A unique index allows one active scan for each network.
2. The agent polls every 3 seconds and claims it. The scan is `Running` with a lease of 60 seconds, which heartbeats renew.
3. The agent does the work and sends the results, then completes the scan.
4. A failure or an expired lease puts the scan back, up to 3 attempts.
5. After each change the API sends `changed` over SignalR, and the dashboards load their data again.

Port inspections and speed tests use the same queue, so they never overlap with a scan. They do not count as scans that missed a device.

## Decisions

- The queue is a database table. One agent does not need a message broker.
- The agent connects to the API, never the other way round, so it opens no port.
- Nethra does not control the router or block devices. That depends on the router model.

The requests and the exact rules are in [api-contracts.md](api-contracts.md).
