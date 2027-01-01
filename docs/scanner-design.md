# Scanner design

The agent is a .NET worker for Windows. It runs outside Docker, because containers cannot see the Wi-Fi network directly. It uses Windows functions and plain sockets, not Nmap or Npcap.

## Loops

- **Jobs:** detect the network, register if it changed, poll every 3 seconds, run one job at a time.
- **Heartbeat:** every 10 seconds, also during a job. The answer can cancel the job.

Problems are retried after 1 to 30 seconds, or after a minute when the key is wrong. The same problem is logged once.

## Jobs

| Type | What the agent does |
| --- | --- |
| `Quick` | ARP request to every address of the subnet |
| `Full` | The same, then ping, reverse hostname lookup, mDNS and SSDP at the same time. The user can leave out ping, mDNS and SSDP. |
| `Services` | TCP connections to a fixed list of ports of one device. ARP checks before and after that the address still belongs to it. |
| `SpeedTest` | Latency as the median of 7 small requests to `speed.cloudflare.com`. Then 4 connections download, and after that upload, for 8 seconds each, of which the first 2 are not counted. |

ARP is always used, because only it gives the MAC address that identifies a device. mDNS and SSDP only add detail, so a failure there does not fail the scan.

## Limits

- The agent scans only the subnet of its own adapter, and fails a job for another one.
- The port list is part of the agent. The API sends a device, never ports or commands.
- A job ends after 180 seconds.
- An unknown job type is failed with a message, so an old agent keeps working with a newer API.
