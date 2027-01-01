# Scanner design

The agent is a .NET worker for Windows. It runs outside Docker, because containers cannot see the Wi-Fi network directly. It uses Windows functions and plain sockets, not Nmap or Npcap.

## Loops

- **Jobs:** detect the network, register if it changed, poll every 3 seconds, run one job at a time.
- **Heartbeat:** every 10 seconds, also during a job. The answer can cancel the job, and says whether to monitor the connection and whether the API has tools.
- **Connection:** every 30 seconds while the setting is on, also during a scan. See below.
- **Tools:** waits at the API for a tool request and runs one at a time, also during a scan. An older API is never asked.

Problems are retried after 1 to 30 seconds, or after a minute when the key is wrong. The same problem is logged once.

## Jobs

| Type | What the agent does |
| --- | --- |
| `Quick` | ARP request to every address of the subnet |
| `Full` | The same, then ping, reverse hostname lookup, mDNS and SSDP at the same time. The user can leave out ping, mDNS and SSDP. |
| `Services` | TCP connections to a fixed list of ports of one device. ARP checks before and after that the address still belongs to it. |
| `SpeedTest` | Latency as the median of 7 small requests to `speed.cloudflare.com`. Then 4 connections download, and after that upload, for 8 seconds each, of which the first 2 are not counted. |

ARP is always used, because only it gives the MAC address that identifies a device. mDNS and SSDP only add detail, so a failure there does not fail the scan.

## Connection samples

Each sample pings the router and `1.1.1.1`, and asks the DNS servers of the network adapter for `cloudflare.com`, all at the same time and with a limit of 2 seconds for each. The DNS question goes straight to the server, because Windows would answer from its cache. The router can still answer from its own.

- When neither the router nor `1.1.1.1` answers, the agent also asks for the router by ARP, because some routers ignore pings.
- A failed sample is dropped when this PC is no longer on the network. It says nothing about the connection.
- There are no samples during a speed test, which fills the line.
- While the API is away, up to 240 samples (2 hours) wait in memory, and the oldest go first. They are lost when the agent stops.

A network that blocks pings to `1.1.1.1` looks like an outage. Turn the monitor off there.

## Tools

| Type | What the agent does |
| --- | --- |
| `Ping` | 4 pings one after the other, with a limit of 2 seconds each |
| `Traceroute` | Pings with a time to live of 1 to 30, all at once, then the silent ones once more. Takes 4 seconds at most. |
| `DnsLookup` | One question to the DNS servers of the network adapter and one to `1.1.1.1`, with a limit of 2 seconds each. A cut answer is asked again over TCP. |
| `WakeOnLan` | The magic packet, 3 times, to UDP port 9 of the broadcast address of its own subnet |

They are .NET calls. No program is started. A tool ends after 15 seconds. A tool during a speed test shows high times, because the line is full.

## Limits

- The agent scans only the subnet of its own adapter, and fails a job for another one.
- The port list is part of the agent. The API sends a device, never ports or commands.
- A job ends after 180 seconds.
- An unknown job type is failed with a message, so an old agent keeps working with a newer API.
