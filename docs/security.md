# Security

Nethra is made for one home network and one administrator. It is not made to be reached from the internet.

| Risk | Protection |
| --- | --- |
| Someone on the network opens the dashboard | One password of at least 12 characters, 10 failed attempts a minute, and a session cookie that scripts cannot read |
| Another website sends requests through the browser | `SameSite=Strict`, and a check of the `Origin` header |
| Someone reads the traffic | HTTPS for every address except this PC |
| Someone pretends to be the agent | A key of at least 32 characters. The proxy does not pass on agent endpoints, and port 5080 is open on this PC only. |
| A device announces harmful text | Cleaned and shortened by the API (`UntrustedText`), shown as plain text |
| Nethra is used against a device or another host | No free choice of ports or commands. Only the ping, traceroute and DNS tools take a typed target. See below. Port inspection is off until the administrator turns it on. |
| The database is reached directly | It has no published port |
| A new endpoint is left open | Every endpoint needs a session unless it says otherwise, and a test lists the exceptions |

## Checks

Nethra points at things to look at. It does not prove that a device or the network is safe.

- **New open ports:** an alert when an inspection finds a port that the previous one did not find. Inspections run only when a user starts them, so a change is noticed at the next one. Failed and cancelled inspections do not count.
- **Ports worth checking:** Telnet, FTP, remote desktop, file sharing and databases, with what to do. The port number shows the usual use only, and file sharing is often intended.
- **Changed router:** an alert when another MAC address answers for the address of the router. A new router or several access points are the usual reason. ARP spoofing, where a device pretends to be the router, is the bad one. The user accepts a router on the Security page.

The check sees only what the agent PC sees. It does not notice a device that deceives other devices only, or one that copies the MAC address of the router.

## Tools

A typed address makes the agent PC contact it, so these rules apply in the API and again in the agent:

- Allowed are public IPv4 addresses and the subnet of the agent, without its network and broadcast address. Everything else is refused: loopback, link-local, multicast, broadcast, `0.0.0.0/8`, other private ranges, `100.64.0.0/10` and the ranges that are reserved for tests and documentation.
- An address must be written as four decimal numbers. Short, octal and hexadecimal forms are refused.
- The agent resolves a name once, checks the address and contacts that same address. A DNS answer cannot lead it to a refused one.
- Counts, hops, ports and time limits are fixed in the agent, which starts no program. One tool runs at a time, and 20 can start in a minute.
- Wake-on-LAN takes a device, never a MAC address, and stays in the subnet.
- Each request is logged by the API and the agent with its target.

A DNS lookup shows private addresses in its answer, but nothing contacts them.

## Wi-Fi

- Names of nearby networks are chosen by strangers. They are cleaned and shortened like other announced text, and shown as plain text.
- The hardware addresses (BSSIDs) of access points can reveal where this PC is, so they never leave the agent.
- Names and signals are kept in the memory of the API for 10 minutes, and are not stored or logged.
- Windows may ask for its location permission. The switches are for all desktop apps, so turning them on lets other programs find the location too.

## Good to know

- Failed and successful sign-ins and changed settings are logged by the API: `docker logs nethra-api`.
- Trust is a label. It does not block a device.
- The connection monitor is on by default. Every 30 seconds it pings `1.1.1.1`, which belongs to Cloudflare, and asks the DNS server of the PC for `cloudflare.com`. Cloudflare can see from this that the public IP address is in use. The Settings page turns it off.
- A speed test tells Cloudflare the public IP address. It runs when a user starts it, or on the schedule in Settings, which is off at first.
- The CSV export of devices is made in the browser. Devices choose their own names, so a cell that starts like a spreadsheet formula gets an apostrophe in front.
- Notes and tags are stored as plain text and shown to everyone who signs in. Do not keep passwords in them.
- A DNS lookup sends the name to Cloudflare (`1.1.1.1`) too. The target of a ping or traceroute sees the public IP address.
- `LAN_BIND=0.0.0.0` opens port 3443 on every network this PC joins. The [README](../README.md) explains the risk.
- The Docker volumes hold the certificate authority and the device data. Whoever can read them can use both.
