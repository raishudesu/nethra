<img src="frontend/src/app/icon.svg" alt="Nethra logo" width="96" height="96">

# Nethra

Finds the devices on your home network and keeps track of them: IP address, MAC address, manufacturer, hostname, model, likely device type, online state and history.

| Folder | What it is |
| --- | --- |
| `backend/` | ASP.NET Core API with PostgreSQL |
| `frontend/` | Next.js dashboard |
| `scanner-agent/` | Windows program that scans the network. It runs outside Docker because containers cannot see the Wi-Fi network directly. |
| `deployment/` | Proxy settings, and scripts for the Windows service, the firewall and backups |
| `docs/` | The original plan, [architecture](docs/architecture.md), [database](docs/database-schema.md), [scanner](docs/scanner-design.md), [security](docs/security.md) and [API contracts](docs/api-contracts.md) |

## Requirements

Windows, Docker Desktop and the .NET 10 SDK. Nmap and Npcap are not needed. Only the Windows service and the firewall rule need administrator rights.

The commands below use the SDK in `%USERPROFILE%\.dotnet`. If `dotnet --list-sdks` shows a 10.0 SDK, plain `dotnet` works too.

## Set up

1. Copy `.env.example` to `.env` and replace every `CHANGE_ME`. Use long random values for the database password and the agent key. `ADMIN_PASSWORD` is what you type to sign in; it needs at least 12 characters.
2. Only if you run the agent in a console window instead of as a service, create `scanner-agent/src/Nethra.ScannerAgent/appsettings.Local.json` with the same agent key:

   ```json
   { "Nethra": { "AgentApiKey": "the AGENT_API_KEY value from .env" } }
   ```

Git ignores both files.

## Run

Run the commands in PowerShell from the repository root.

```powershell
docker compose up -d --build
```

Then start the scanner agent. Without it there are no new scans. Choose one way:

- **As a Windows service**, which also runs when nobody is signed in and restarts after a failure. Open PowerShell as administrator:

  ```powershell
  powershell -ExecutionPolicy Bypass -File deployment\windows-agent\install.ps1
  ```

- **In a console window**, which must stay open:

  ```powershell
  & "$env:USERPROFILE\.dotnet\dotnet.exe" run -c Release --project scanner-agent/src/Nethra.ScannerAgent
  ```

Only one agent can run at a time. A second one stops with a message.

| Address | Use |
| --- | --- |
| http://localhost:3000 | Dashboard on this PC |
| `https://<LAN_HOST>:3443` | Dashboard for other devices, see below |
| http://localhost:5080 | API for the scanner agent, on this PC only |

To scan once and print the result, without Docker or a key:

```powershell
& "$env:USERPROFILE\.dotnet\dotnet.exe" run -c Release --project scanner-agent/src/Nethra.ScannerAgent -- --scan-once
```

To stop, run `docker compose down`, and press Ctrl+C in the agent window if you use one. The device data stays in a Docker volume. Do not add `-v`: that deletes the data and the certificate authority.

### About the service

It is called "Nethra Scanner Agent", is installed in `C:\Program Files\Nethra` and runs under its own account with few rights. The installer reads the agent key from `.env` and stores it in a file that only administrators, Windows and the service can read.

- Upgrade, or use a changed agent key: run `install.ps1` again.
- Remove: run `deployment\windows-agent\uninstall.ps1` as administrator.
- Problems: Event Viewer, Windows Logs, Application, source `Nethra.ScannerAgent`. Only warnings and errors are recorded there, not every scan.

## Use it from a phone

1. Find the IPv4 address of this PC with `ipconfig`, for example `192.168.1.10`. Reserve it in the router, or it can change.
2. In `.env`, set `LAN_HOST=192.168.1.10` and `LAN_BIND=0.0.0.0`, then run `docker compose up -d`.
3. If this is your home network, set it to Private in the Windows network settings. Then run as administrator:

   ```powershell
   powershell -ExecutionPolicy Bypass -File deployment\scripts\firewall.ps1
   ```

   It lets devices of the local subnet reach TCP port 3443 on Private networks. Add `-Remove` to undo it.
4. On the phone, open `https://192.168.1.10:3443`.

**The risk of `LAN_BIND=0.0.0.0`:** port 3443 is then open on every network this PC joins. In a cafe or hotel, strangers may be able to open the sign-in page and try passwords. Before you take the PC to such a network, set `LAN_BIND=127.0.0.1` and run `docker compose up -d`.

**The certificate warning:** Nethra makes its own certificates, which a phone does not know. The connection is encrypted, but until you trust the certificate the phone cannot tell this PC from an impostor. To get rid of the warning, copy the root certificate and install it on the phone as a trusted CA certificate (on an iPhone, also switch it on under Certificate Trust Settings):

```powershell
docker cp nethra-proxy:/data/caddy/pki/authorities/local/root.crt nethra-root.crt
```

Install it only on your own devices. Whoever can read the Docker volumes of this PC could use its private key to impersonate any website to those devices.

**Docker Desktop and the firewall:** Docker Desktop can have its own rules for `com.docker.backend.exe`, the program that opens the published ports. On the PC where this was checked, they allowed every TCP port from every address on Public networks. Windows adds allow rules together, so the Nethra rule cannot make that narrower. On a Public network, port 3443 is therefore probably reachable even without the Nethra rule. This was read from the rules, not tried from a second device. To see your own rules:

```powershell
Get-NetFirewallRule -DisplayName '*docker*' | Format-Table DisplayName, Enabled, Direction, Action, Profile
```

## Backups

```powershell
powershell -ExecutionPolicy Bypass -File deployment\scripts\backup.ps1            # once, now
powershell -ExecutionPolicy Bypass -File deployment\scripts\backup.ps1 -Schedule  # every day at 13:00
```

Backups go to `%LOCALAPPDATA%\Nethra\backups`; `-Folder` chooses another place. The newest 14 are kept. The daily task runs while you are signed in and Docker is running, and catches up on a missed run. To remove it, run `Unregister-ScheduledTask 'Nethra backup'`. The backups are on the same disk as Nethra, so copy one elsewhere now and then. They hold the device data only, not `.env` or the certificates.

To go back to a backup:

```powershell
powershell -ExecutionPolicy Bypass -File deployment\scripts\restore.ps1 -File "$env:LOCALAPPDATA\Nethra\backups\nethra-20260101-130000.dump"
```

It asks first, stops the API, saves the current state as one more backup, restores, and starts the API again. If the restore fails, the data stays as it was.

## Upgrade from a version without sign-in

1. Make a backup with `backup.ps1`.
2. In `.env`, add `ADMIN_PASSWORD`, `LAN_HOST=localhost` and `LAN_BIND=127.0.0.1`. Delete `NEXT_PUBLIC_API_URL` and `FRONTEND_ORIGIN`.
3. Run `docker compose up -d --build`.
4. Stop the old agent window with Ctrl+C, then start the agent in one of the two ways above.

## Port inspection

Off by default. Turn it on under Settings in the dashboard to get an "Inspect ports" button on each device page. It checks one device at a time, against a short fixed list of ports. Use it only on networks you own.

The device page and the Security page explain open ports that are worth checking, such as Telnet or file sharing. When a later inspection finds another open port, you get an alert. Nethra never starts an inspection itself, so inspect a device again to notice a change.

## Router check

You get an alert when another device answers as your router. That is normal after you replace it, and with some systems that have several access points. Otherwise a device can be pretending to be the router. Check the MAC address on the Security page and choose "This is my router" if it is yours.

After a new router, Nethra recognizes your home by its devices. If it knows fewer than 3 of them, the device list starts empty. Then choose "This is the same home" on the Security page to get your devices and their history back.

## Settings

The scan intervals, the number of missed scans before a device is offline, and port inspection are changed on the Settings page. `QUICK_SCAN_SECONDS`, `FULL_SCAN_SECONDS` and `SERVICE_INSPECTION_ENABLED` in `.env` are only used at the first start with an empty database, or at the first start after an upgrade from a version without this page.

## Alerts

The Alerts page lists new devices, untrusted devices that come online, trusted devices that stay offline for a day (the time is on the Settings page), a failed internet connection, new open ports, and a changed router. "Turn on notifications" there also shows them as Windows notifications.

- The dashboard must be open in the browser, if only as a pinned tab in the background. The scanner service cannot show notifications, because Windows services have no access to the desktop.
- Use `http://localhost:3000` on this PC. On another device the browser only allows notifications when it trusts the certificate, and Android browsers do not show them.
- If nothing appears, check that Windows allows notifications for the browser and that Do not disturb is off.

## Connection monitor

The Connection page shows whether your router, the internet and DNS answer, how fast, and past outages. It tells a Wi-Fi or router problem from one of your provider. You get an alert when the internet fails for 3 checks in a row, which is about a minute.

Every 30 seconds, the PC with the scanner agent pings the router and `1.1.1.1` (Cloudflare), and asks its DNS server for the address of `cloudflare.com`. This is on by default; turn it off on the Settings page. Time in which the PC or Docker was off shows as not measured, not as an outage. It needs the scanner agent of this version.

## Wi-Fi

"Wi-Fi signal and channels" on the Connection page shows the signal, channel and speed of the PC with the scanner agent, the networks it hears, and whether your channel is crowded. It sees only what that PC hears, so a PC on a cable without a Wi-Fi adapter shows nothing.

Windows 11 treats the list of networks as location data. If the page says that Windows does not allow it, follow the steps there. The agent is a Windows service, and Windows can refuse it even then. The rest of Nethra does not need this.

It needs the scanner agent of this version.

### Saved Wi-Fi passwords (optional)

Nethra can show the password and a QR code of a Wi-Fi network that is saved on this PC, so that a phone can join. This is off. Nothing in Nethra can read a password until you turn it on and install a separate program, the Wi-Fi password helper.

Read [the disclaimer](deployment/wifi-helper/DISCLAIMER.txt) and [what this does not protect against](docs/security.md#saved-wi-fi-passwords) first. In short: anyone who can sign in to Nethra and knows its password can then see these passwords.

If you upgraded Nethra from a version without this, run `docker compose restart proxy` once, so that the proxy blocks the addresses of the helper for other devices.

1. In Nethra, open Settings, "Saved Wi-Fi passwords", "Turn on…". Accept the disclaimer and enter your Nethra password. You get a pairing code that works once, for 10 minutes.
2. In a PowerShell window that is **not** open as administrator, in this folder, run:

   ```powershell
   powershell -ExecutionPolicy Bypass -File deployment\wifi-helper\install.ps1
   ```

   It shows the disclaimer again. Type `YES`, and then the pairing code.
3. Open "Wi-Fi signal and channels" and choose "Load the list" under "Saved networks".

The helper is installed in `%LOCALAPPDATA%\Programs\Nethra Wi-Fi Helper` for your Windows account only. It starts when you sign in, and shows a shield icon in the notification area.

- Upgrade: get a new pairing code in the settings, and run `install.ps1` again.
- Turn off: choose "Turn off" in the settings. The helper loses its access at once, but stays installed.
- Remove: run `deployment\wifi-helper\uninstall.ps1`, not as administrator.

## Notes, tags and export

On the page of a device you can add a note and up to 10 tags. The device list can be filtered by tag, and its search also looks in the notes. "Export shown as CSV" saves the devices that the list shows, so all of them without a filter. In cells that start like a formula, or have one after a semicolon or line break, an apostrophe is added, so that a spreadsheet does not run what a device put in its name.

## Speed test

The Speed test page measures the internet connection of the PC that runs the scanner agent. It runs when you start it. On the Settings page you can also let it run every 6 hours, 12 hours, day or week. That is off by default, because a test uses about 1 MB for each Mbps of download speed and the same for upload: about 200 MB on a line with 100 Mbps in both directions, or 6 GB a month with a test every day. The test data goes to and from `speed.cloudflare.com`, so Cloudflare sees your public IP address.

After an upgrade, also update the scanner agent. An older agent fails every speed test, and ignores the options of a full scan.

## Tools

The Tools page pings a host, shows the routers on the way to it (traceroute), and compares the answer of your DNS server with that of `1.1.1.1`. The page of a device has ping and traceroute too. For an offline device it can also send a wake-up packet (Wake-on-LAN). The device must support that and have it turned on, and Nethra cannot tell whether it worked.

The PC with the scanner agent does the work. It contacts public addresses and your home network only, see [security](docs/security.md). Results are not stored.

After an upgrade, also update the scanner agent. With an older one, every tool ends with a message that says so.

## Test

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
cd backend; & "$env:DOTNET_ROOT\dotnet.exe" test --solution Nethra.slnx   # needs Docker
cd ../scanner-agent; & "$env:DOTNET_ROOT\dotnet.exe" test Nethra.ScannerAgent.sln
cd ../frontend; pnpm install; pnpm test; pnpm lint; pnpm typecheck
```

## Limits

- There is one administrator password and no separate users. After 10 wrong passwords in a minute, everyone must wait, because the API cannot tell the devices apart.
- Nethra is made for a home network. Do not forward its ports from the internet.
- Docker Desktop starts when you sign in to Windows. Before that the service runs, but it has no API to report to.
- Phones and laptops often use a private (randomized) MAC address. Those have no manufacturer, and a device that changes its MAC address appears as a new device.
- A sleeping device can miss a scan. It is shown as offline after 3 missed scans in a row, or the number you choose under Settings.
- Names and models are only known for devices that announce them over mDNS or SSDP. Any device can announce a false name.
- The topology page shows which devices share the network with the router. A scan cannot see switches, access points or cables.
- Which scan found which device, connection measurements and outages are kept for 30 days. Scans and device events are kept for a year, or for the time you choose under Settings, which can be for ever. Devices, notes, alerts and speed tests are never deleted.
