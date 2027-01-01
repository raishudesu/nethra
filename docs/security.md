# Security

Nethra is made for one home network and one administrator. It is not made to be reached from the internet.

| Risk | Protection |
| --- | --- |
| Someone on the network opens the dashboard | One password of at least 12 characters, 10 failed attempts a minute, and a session cookie that scripts cannot read |
| Another website sends requests through the browser | `SameSite=Strict`, and a check of the `Origin` header |
| Someone reads the traffic | HTTPS for every address except this PC |
| Someone pretends to be the agent | A key of at least 32 characters. The proxy does not pass on agent endpoints, and port 5080 is open on this PC only. |
| A device announces harmful text | Cleaned and shortened by the API (`UntrustedText`), shown as plain text |
| Nethra is used against a device | No free choice of targets, ports or commands. Port inspection is off until the administrator turns it on. |
| The database is reached directly | It has no published port |
| A new endpoint is left open | Every endpoint needs a session unless it says otherwise, and a test lists the exceptions |

## Good to know

- Failed and successful sign-ins and changed settings are logged by the API: `docker logs nethra-api`.
- Trust is a label. It does not block a device.
- The connection monitor is on by default. Every 30 seconds it pings `1.1.1.1`, which belongs to Cloudflare, and asks the DNS server of the PC for `cloudflare.com`. Cloudflare can see from this that the public IP address is in use. The Settings page turns it off.
- A speed test tells Cloudflare the public IP address. It runs only when a user starts it.
- `LAN_BIND=0.0.0.0` opens port 3443 on every network this PC joins. The [README](../README.md) explains the risk.
- The Docker volumes hold the certificate authority and the device data. Whoever can read them can use both.
