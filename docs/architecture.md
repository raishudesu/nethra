# Architecture

Nethra is one API with one database, one dashboard, and one scanner agent outside Docker. This file also covers the system design that the plan listed separately.

```plaintext
Browser -> Caddy proxy -> Next.js dashboard
                       -> ASP.NET Core API -> PostgreSQL
Scanner agent (Windows) -> ASP.NET Core API (loopback, port 5080)
Scanner agent -> home network, and speed.cloudflare.com for a speed test, and 1.1.1.1 and DNS to monitor the connection,
                 and the host a user types for a ping or traceroute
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

Port inspections and speed tests use the same queue, so they never overlap with a scan. They do not count as scans that missed a device. `NetworkMonitor` also schedules speed tests when the user turned that on.

A network is recognized by the MAC address of its router, because many homes use the same subnet. A new router therefore looks like another place at first. The devices of a scan decide: a different router in a scan of the same network, or at least 3 known devices in the first scan of a new one, mean the same home. Then the network keeps its devices and history, and the user gets an alert. With fewer known devices, the user decides on the Security page.

## How a tool runs

Ping, traceroute, DNS lookup, Wake-on-LAN and the Wi-Fi view have their own queue, in the memory of the API (`ToolQueue`).

1. The agent asks for a tool request in a loop of its own. The API holds that question for up to 10 seconds, so a new request reaches the agent at once.
2. The agent runs the tool and sends the result. The dashboard asks for it every half second.
3. The API forgets the result after 10 minutes.

## Decisions

- The queue is a database table. One agent does not need a message broker.
- Tools do not use the scan queue, because a user would wait up to a minute for a running scan, and because presence, the schedule and the charts all read the scans. Their queue is not in the database, because nobody needs a result after a restart. This works only with one API process.
- The Wi-Fi view is a tool too. It is read on demand, needs the agent at once and is not worth storing. The cost is that another tool waits up to 12 seconds while it runs.
- The agent connects to the API, never the other way round, so it opens no port.
- Nethra does not control the router or block devices. That depends on the router model.

The requests and the exact rules are in [api-contracts.md](api-contracts.md).
