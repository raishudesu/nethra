# Database schema

PostgreSQL, created by the EF Core migrations in `backend/src/Nethra.Infrastructure/Persistence/Migrations`, which the API applies when it starts. Ids are GUIDs made in code, and enums are stored as text.

| Table | One row is | Notes |
| --- | --- | --- |
| `Networks` | A home network | One is active. Matched by gateway MAC address, else by subnet. `GatewayMac` is the router that answers now, and `AcceptedGatewayMacs` are the first one and those that the user accepted. |
| `Agents` | A scanner agent | Unique by name |
| `Devices` | A device on a network | Unique by network and MAC address. Holds the current state, the advertised data and the open ports. `BaselineTcpPorts` are the open ports of the latest inspection that completed, null before the first. `Note` and `Tags` belong to the user. |
| `DeviceAddresses` | A stay of a device on an IP address | Added, never overwritten |
| `DeviceEvents` | Something that happened to a device | Discovered, online, offline, address or trust changed. Deleted after `HistoryDays`, except the latest of each type for each device, because the alert about a device that stays away needs the time it went offline. |
| `Alerts` | An alert | `ReadAt` is null while it is unread. `DeviceId` is null when it is about the network itself. `Detail` holds the new ports or the MAC address of the router. |
| `ConnectionSamples` | One measurement of the connection | Key is the network and the time. A null latency means no answer. Deleted after 30 days. |
| `Outages` | A time in which the connection failed | Kept up to date as samples arrive. `EndedAt` is null for the open one, which counts as over when no samples come. Deleted after 30 days. |
| `Scans` | A scan, port inspection or speed test | Also the job queue. `IX_Scans_OneActivePerNetwork` allows one pending or running row for each network. Deleted after `HistoryDays`, except active ones and those with a speed test. |
| `DeviceObservations` | A scan that found a device | Deleted after 30 days. A completed scan without a row for a device missed it. |
| `SpeedTests` | The result of a speed test | Shares its key with the scan, which is therefore never deleted |
| `Settings` | The settings | Always one row, filled from the environment at the first start. `HistoryDays` is 365 at first, and 0 keeps everything. `WifiPasswordsEnabled` is false at first. `WifiHelperKeyHash` is the SHA-256 hash of the key of the Wi-Fi password helper, null while none is paired. |

Requests and results of the tools, which include the Wi-Fi view, are not stored. The API keeps them in memory for 10 minutes. Saved Wi-Fi networks and passwords are not stored at all.

At one scan a minute, `DeviceObservations` grows by about 1,400 rows a day for each device that is always on, so by about 43,000 rows before the oldest are deleted.

`ConnectionSamples` grows by 2,880 rows a day, so to about 86,000 rows.

`Scans` grows by at least 1,440 rows a day. `NetworkMonitor` deletes old scans and events once an hour, at most 5,000 of each at a time and a batch every 2 seconds until none are left. `Devices.LastSeenScanId` has no foreign key and is only compared with the running scan, so it may name a deleted one.

Every change of a scan except the claim locks its row first (`LockScanAsync`), so results, completion, cancellation and lease expiry cannot overlap.
