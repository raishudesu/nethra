# Nethra

Finds the devices on your home network and keeps track of them: IP address, MAC address, manufacturer, hostname, model, likely device type, online state and history.

| Folder | What it is |
| --- | --- |
| `backend/` | ASP.NET Core API with PostgreSQL |
| `frontend/` | Next.js dashboard |
| `scanner-agent/` | Windows program that scans the network. It runs outside Docker because containers cannot see the Wi-Fi network directly. |
| `docs/` | The original plan and the [API contracts](docs/api-contracts.md) |

## Requirements

Windows, Docker Desktop and the .NET 10 SDK. Nmap, Npcap and administrator rights are not needed.

The commands below use the SDK in `%USERPROFILE%\.dotnet`. If `dotnet --list-sdks` shows a 10.0 SDK, plain `dotnet` works too.

## Set up

1. Copy `.env.example` to `.env` and replace both `CHANGE_ME` values with long random values.
2. Create `scanner-agent/src/Nethra.ScannerAgent/appsettings.Local.json` with the same agent key:

   ```json
   { "Nethra": { "AgentApiKey": "the AGENT_API_KEY value from .env" } }
   ```

Git ignores both files.

## Run

Run these in PowerShell from the repository root:

```powershell
docker compose up -d --build
& "$env:USERPROFILE\.dotnet\dotnet.exe" run -c Release --project scanner-agent/src/Nethra.ScannerAgent
```

Open http://localhost:3000. Keep the agent running: without it there are no new scans.

To scan once and print the result, without Docker or a key:

```powershell
& "$env:USERPROFILE\.dotnet\dotnet.exe" run -c Release --project scanner-agent/src/Nethra.ScannerAgent -- --scan-once
```

To stop, press Ctrl+C in the agent window and run `docker compose down`. The device data stays in a Docker volume.

## Port inspection

Off by default. Set `SERVICE_INSPECTION_ENABLED=true` in `.env` and run `docker compose up -d` to get an "Inspect ports" button on each device page. It checks one device at a time, against a short fixed list of ports. Use it only on networks you own.

## Test

```powershell
$env:DOTNET_ROOT = "$env:USERPROFILE\.dotnet"
cd backend; & "$env:DOTNET_ROOT\dotnet.exe" test --solution Nethra.slnx   # needs Docker
cd ../scanner-agent; & "$env:DOTNET_ROOT\dotnet.exe" test Nethra.ScannerAgent.sln
cd ../frontend; pnpm install; pnpm test; pnpm lint; pnpm typecheck
```

## Limits

- There is no login yet, so the dashboard and the API are reachable from this PC only. Do not publish the ports to the network before a login exists.
- Phones and laptops often use a private (randomized) MAC address. Those have no manufacturer, and a device that changes its MAC address appears as a new device.
- A sleeping device can miss a scan. It is shown as offline after 3 missed scans in a row.
- Names and models are only known for devices that announce them over mDNS or SSDP. Any device can announce a false name.
- The topology page shows which devices share the network with the router. A scan cannot see switches, access points or cables.
- Old scans and events are never deleted.
