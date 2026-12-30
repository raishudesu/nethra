# **Nethra — Project Implementation Plan**

# **NETHRA**

HOME NETWORK INTELLIGENCE PLATFORM

**See everything. Understand your network. Take control.**

[NetMonitor — Network Management Brand & UI System :: Behance](https://images.openai.com/static-rsc-4/B39jwLsTPoZc7nz7gEBI1-_QtIdXsyYE7mw6OpE7IPCx9xCP8b9EQXXxBc30jPO5VTMDL-24PqaqYr0NglHJv8QWnczG7hJYvPqO26FBj8y9SsRqVtFNESPLNiPegfEAl8pNxWh7s2FDn0AaujZfYSHVZ4AgrHiWLj-NLE6rP78?purpose=inline)

[behance.net](https://www.behance.net/gallery/247825809/NetMonitor-Network-Management-Brand-UI-System?utm_source=chatgpt.com)

Nethra is a self-hosted network discovery, monitoring, and management platform. It gives you a centralized view of devices connected to your home network, their identities, availability, network information, and security status.

The plan is to build Nethra as a **modular monolith with a separate Windows Scanner Agent**. Docker hosts the web application, API, and database, while the agent runs directly on Windows to access the physical network interface.

The project will be developed in stages, starting with reliable device discovery and monitoring. Router-level access control comes later.

## **1. Project goals**

### **Core capabilities**

| Capability                | Description                                       | Priority |
| ------------------------- | ------------------------------------------------- | -------- |
| Device discovery          | Discover devices on the local network             | MVP      |
| Device inventory          | Maintain a persistent list of discovered devices  | MVP      |
| Device identification     | Resolve IP, MAC, hostname, manufacturer           | MVP      |
| Online/offline monitoring | Track device availability                         | MVP      |
| Scheduled scanning        | Automatically scan at configurable intervals      | MVP      |
| Unknown device detection  | Identify newly discovered devices                 | MVP      |
| Device history            | Track IP changes and discovery events             | Phase 2  |
| Network topology          | Visualize devices and known relationships         | Phase 2  |
| Service inspection        | Identify open ports and available services        | Phase 2  |
| Router integration        | Retrieve router-connected device information      | Phase 3  |
| Device blocking           | Block/unblock devices through supported providers | Phase 3  |

### **Non-goals for the initial version**

- Replacing a router or firewall.
- Deep packet inspection.
- Capturing or analyzing private network traffic.
- Automatically exploiting or testing discovered devices.
- Guaranteeing identification of every device.

Nethra should focus on visibility and management, not intrusive network surveillance.

## **2. System architecture**

[Архитектура Платформы — Tantor Platform](https://images.openai.com/static-rsc-4/PpEiYL5qyxLIAnTv0w16k304BykwTA9GfuUpiU7YTydPtD446Q5yqgN9Nz2QgDvORUtZt4wiIkkEI6b5IEf4xV8orSqp0ZCnzP4pusGypST5A20q1hfUtHWq-tONf3jTCE2GoZIrPUOMKgaw_140_PHEIUg9fvPWud1wSF-hwxE?purpose=inline)

[docs.tantorlabs.ru](https://docs.tantorlabs.ru/tp/5.1/platform_architecture.html?utm_source=chatgpt.com)

### **Architecture components**

**Nethra Web Dashboard**

Next.js · React · TypeScript

Dashboard, device inventory, topology, scan controls

REST API · SignalR

**Nethra Backend API**

ASP.NET Core · .NET 10

Business logic, scan jobs, device management, authentication

**PostgreSQL**

Inventory, observations, jobs, history

**SignalR**

Real-time dashboard events

**Windows Scanner Agent**

.NET Worker Service · Nmap · Npcap

Runs outside Docker on the Windows host

ARP · ICMP · mDNS · SSDP · Nmap

**Home Network**

Router · Phones · Laptops · TVs · IoT · Other devices

### **Why the scanner runs outside Docker**

Docker Desktop on Windows typically runs Linux containers through WSL2. Those containers do not have reliable direct access to the physical Wi-Fi adapter's Layer 2 capabilities.

Running the scanner directly on Windows allows it to:

- Identify physical network adapters.
- Perform local ARP discovery.
- Use Npcap for packet-level discovery.
- Execute Nmap with the necessary permissions.
- Discover devices on the actual home subnet.

The scanner communicates with the backend through outbound polling. This avoids exposing a separate agent server to the network.

### **Technology decisions**

| Layer             | Technology               |
| ----------------- | ------------------------ |
| Frontend          | Next.js App Router       |
| Language          | TypeScript               |
| UI                | Tailwind CSS + shadcn/ui |
| Data fetching     | TanStack Query           |
| Tables            | TanStack Table           |
| Charts            | Recharts                 |
| Topology          | React Flow               |
| Backend           | ASP.NET Core .NET 10     |
| ORM               | EF Core                  |
| Database          | PostgreSQL               |
| Validation        | FluentValidation         |
| Logging           | Serilog                  |
| API documentation | Scalar                   |
| Real-time         | SignalR                  |
| Network discovery | Nmap + Npcap             |
| Deployment        | Docker Compose           |
| Scanner           | .NET Worker Service      |

## **3. Repository structure**

Use a single repository for the entire platform.

```plaintext
nethra/
├── docker-compose.yml
├── .env.example
├── README.md
│
├── frontend/
│   ├── Dockerfile
│   └── src/
│       ├── app/
│       │   ├── (dashboard)/
│       │   │   ├── overview/
│       │   │   ├── devices/
│       │   │   ├── topology/
│       │   │   ├── scans/
│       │   │   ├── security/
│       │   │   ├── router/
│       │   │   └── settings/
│       │   └── login/
│       ├── components/
│       ├── features/
│       │   ├── devices/
│       │   ├── scans/
│       │   ├── topology/
│       │   └── security/
│       ├── hooks/
│       ├── lib/
│       └── types/
│
├── backend/
│   ├── Nethra.sln
│   ├── Directory.Build.props
│   │
│   ├── src/
│   │   ├── Nethra.Api/
│   │   │   ├── Features/
│   │   │   ├── Hubs/
│   │   │   ├── Middleware/
│   │   │   ├── Extensions/
│   │   │   └── Program.cs
│   │   │
│   │   ├── Nethra.Domain/
│   │   │   ├── Entities/
│   │   │   ├── Enums/
│   │   │   └── ValueObjects/
│   │   │
│   │   ├── Nethra.Infrastructure/
│   │   │   ├── Persistence/
│   │   │   ├── Discovery/
│   │   │   ├── Identification/
│   │   │   ├── AccessControl/
│   │   │   └── Services/
│   │   │
│   │   └── Nethra.Contracts/
│   │
│   └── tests/
│       ├── Nethra.UnitTests/
│       └── Nethra.IntegrationTests/
│
├── scanner-agent/
│   ├── Nethra.ScannerAgent.sln
│   ├── src/
│   │   └── Nethra.ScannerAgent/
│   │       ├── Features/
│   │       │   ├── AdapterDiscovery/
│   │       │   ├── ArpDiscovery/
│   │       │   ├── IcmpDiscovery/
│   │       │   ├── NmapDiscovery/
│   │       │   ├── MdnsDiscovery/
│   │       │   ├── SsdpDiscovery/
│   │       │   └── DeviceIdentification/
│   │       ├── Communication/
│   │       ├── Execution/
│   │       ├── Configuration/
│   │       └── Program.cs
│   └── tests/
│
├── deployment/
│   ├── docker/
│   ├── windows-agent/
│   └── scripts/
│
└── docs/
    ├── architecture.md
    ├── system-design.md
    ├── database-schema.md
    ├── api-contracts.md
    ├── scanner-design.md
    ├── security.md
    └── implementation-roadmap.md
```

### **Architecture conventions**

- Backend: vertical slices grouped by business feature.
- Domain: core entities, enums, and business rules.
- Infrastructure: database, discovery integrations, and external services.
- API: HTTP endpoints, middleware, authentication, and SignalR.
- Contracts: shared request/response contracts where appropriate.
- Scanner Agent: independent application with its own execution and communication responsibilities.
- Frontend: feature-oriented components and state management.

Avoid creating a separate microservice for every feature. Nethra does not need that complexity initially.

## **4. Backend feature design**

Organize backend endpoints and handlers around business capabilities.

| Feature        | Responsibilities                             |
| -------------- | -------------------------------------------- |
| Devices        | Inventory, details, renaming, trust status   |
| Scans          | Scan creation, execution tracking, history   |
| Agents         | Registration, heartbeat, job polling         |
| Networks       | Subnet and network configuration             |
| Discovery      | Discovery result ingestion and processing    |
| Identification | Vendor, hostname, and device classification  |
| Monitoring     | Availability and device events               |
| Topology       | Network relationships and visualization data |
| AccessControl  | Block/unblock and provider management        |
| Settings       | Application and discovery configuration      |

Use a request/handler approach for operations.

For example:

```plaintext
Features/
└── Devices/
    ├── GetDevices/
    │   ├── Endpoint.cs
    │   ├── Query.cs
    │   ├── Handler.cs
    │   └── Response.cs
    │
    ├── GetDeviceById/
    ├── UpdateDevice/
    ├── GetDeviceHistory/
    └── UpdateDeviceTrust/
```

A handler should own a specific use case rather than becoming part of a large generic service.

## **5. Scanner Agent design**

The scanner is one of the most important parts of Nethra.

### **Discovery providers**

Create a common interface:

```csharp
public interface IDiscoveryProvider
{
    string Name { get; }

    Task<IReadOnlyCollection<DiscoveredDevice>>
        DiscoverAsync(
            NetworkContext network,
            ScanOptions options,
            CancellationToken cancellationToken);
}
```

Implement the following providers:

| Provider | Purpose                                                   |
| -------- | --------------------------------------------------------- |
| ARP      | Discover devices through local network address resolution |
| ICMP     | Check whether devices respond to ping                     |
| Nmap     | Discover hosts and optionally inspect services            |
| mDNS     | Discover devices advertising local services               |
| SSDP     | Discover UPnP-capable devices                             |

### **Agent execution workflow**

1. **Initialize**

   Read configuration and discover active Windows network adapters.

2. **Identify network**

   Resolve local IPv4 address, subnet, gateway, and selected adapter.

3. **Register agent**

   Authenticate with the backend and send an initial heartbeat.

4. **Poll for jobs**

   Retrieve the next available scan job from the backend.

5. **Execute discovery**

   Run enabled discovery providers within the configured network scope.

6. **Normalize results**

   Merge discoveries, resolve hostnames and vendors, and identify devices.

7. **Submit results**

   Send structured discovery results to the backend.

8. **Complete job**

   Report completion, failure, or cancellation.

### **Agent reliability**

Implement:

- Job leases and expiration.
- Cancellation tokens.
- Execution timeouts.
- Retry limits.
- Idempotent result submissions.
- Structured logs.
- Heartbeat monitoring.
- Recovery after API or agent restarts.

The agent should receive structured scan options, never arbitrary commands from the browser.

### **Windows dependencies**

Install Nmap and Npcap on the Windows host. Nmap's Windows documentation describes its packet-capture dependencies and platform limitations.&#x20;

[image](https://www.google.com/s2/favicons?domain=https://nmap.org&sz=32)

Nmap+1

Official resources:

- [Nmap downloads](https://nmap.org/download.html?utm_source=chatgpt.com)
- [Nmap Windows installation guide](https://nmap.org/book/inst-windows.html?trk=article-ssr-frontend-pulse_little-text-block&utm_source=chatgpt.com)

## **6. Database design**

Start with the following entities.

**Core entities**

**Network**

`Id`, `Name`, `Subnet`, `GatewayIp`, `IsActive`

**Agent**

`Id`, `Name`, `Status`, `LastHeartbeatAt`, `RegisteredAt`

**Device**

`Id`, `MacAddress`, `Hostname`, `FriendlyName`, `Manufacturer`, `DeviceType`, `TrustStatus`, `FirstSeenAt`, `LastSeenAt`

**DeviceAddress**

`Id`, `DeviceId`, `IpAddress`, `FirstSeenAt`, `LastSeenAt`

**DeviceObservation**

`Id`, `DeviceId`, `ScanId`, `Status`, `ObservedAt`

**DeviceService**

`Id`, `DeviceId`, `Port`, `Protocol`, `ServiceName`

**ScanSession / ScanJob**

Scan configuration, execution status, job ownership, timestamps, retry count.

**DeviceEvent**

Device discovered, online, offline, IP changed, trust status changed.

**AccessControl**

RouterIntegration, AccessControlRule, AccessControlAudit.

### **Important database decisions**

**Device identity:** A MAC address is a useful matching attribute, but it should not be the only identity mechanism. Devices can use randomized MAC addresses or change network interfaces.

**IP history:** Never simply overwrite the previous IP address. Maintain a separate `DeviceAddress` history.

**Observations:** Store each scan observation so historical device activity can be reconstructed.

**Online/offline status:** A device should not immediately become offline after one missed scan. Use a configurable threshold, initially three consecutive missed discovery cycles.

**Indexes:** Add indexes for MAC address, IP address, hostname, device status, scan timestamps, and foreign keys.

## **7. API design**

Base URL: `/api/v1`

| Method | Endpoint                               | Purpose                |
| ------ | -------------------------------------- | ---------------------- |
| GET    | `/devices`                             | List devices           |
| GET    | `/devices/{id}`                        | Get device details     |
| PATCH  | `/devices/{id}`                        | Rename/update device   |
| GET    | `/devices/{id}/history`                | Device history         |
| GET    | `/devices/{id}/services`               | Available services     |
| PUT    | `/devices/{id}/trust`                  | Update trust status    |
| GET    | `/devices/unknown`                     | Unknown devices        |
| POST   | `/scans`                               | Create scan            |
| GET    | `/scans`                               | Scan history           |
| GET    | `/scans/{id}`                          | Scan details           |
| POST   | `/scans/{id}/cancel`                   | Cancel scan            |
| POST   | `/agents/register`                     | Register scanner       |
| POST   | `/agents/heartbeat`                    | Agent heartbeat        |
| GET    | `/agents/jobs/next`                    | Poll for next job      |
| POST   | `/agents/jobs/{id}/results`            | Submit results         |
| POST   | `/agents/jobs/{id}/complete`           | Complete job           |
| GET    | `/access-control/providers`            | List providers         |
| POST   | `/access-control/devices/{id}/block`   | Request device block   |
| POST   | `/access-control/devices/{id}/unblock` | Request device unblock |

Use separate authentication policies for dashboard users and scanner agents.

### **Example scan request**

```json
{
  "networkId": "network-id",
  "scanType": "Full",
  "options": {
    "arp": true,
    "icmp": true,
    "nmap": true,
    "mdns": true,
    "ssdp": true,
    "portScanning": false
  }
}
```

### **Example discovery result**

```json
{
  "scanJobId": "job-id",
  "devices": [
    {
      "macAddress": "AA:BB:CC:DD:EE:FF",
      "ipAddress": "192.168.1.105",
      "hostname": "android-device",
      "manufacturer": "Example Manufacturer",
      "deviceType": "Mobile",
      "discoverySources": ["ARP", "ICMP"]
    }
  ]
}
```

These are illustrative contracts. The final contracts should include validation, timestamps, scan identifiers, and provider-specific confidence information.

## **8. Frontend design**

The interface should feel like a network intelligence and monitoring console rather than a generic administration dashboard.

[NetMonitor — Network Management Brand & UI System :: Behance](https://images.openai.com/static-rsc-4/B39jwLsTPoZc7nz7gEBI1-_QtIdXsyYE7mw6OpE7IPCx9xCP8b9EQXXxBc30jPO5VTMDL-24PqaqYr0NglHJv8QWnczG7hJYvPqO26FBj8y9SsRqVtFNESPLNiPegfEAl8pNxWh7s2FDn0AaujZfYSHVZ4AgrHiWLj-NLE6rP78?purpose=inline)

[Network Map Visualization - MetaDefender OT Security](https://images.openai.com/static-rsc-4/fRbR6sV9Ze7vsnk5Pk7NuKMEREI1siBeSZNubCJu-SL1Y59mf6UuqHNzyQVWWG6T3mSzRL0o3WEayAmfcEWaz-zKmLrakNmvnk6DUwQ72pQXH4k_hbhG2WwFRmlxQVNgn8Mzx8c8ojUJDBrslJ7WhnZv8X5_64i0h9YNrZc9aEY?purpose=inline)

[NetLab Discovery - On-Premise Network Discovery & Inventory Tool](https://images.openai.com/static-rsc-4/OzXXKOgxgUUkWHWhWxIZycJj9WHpOhAvocz_wxHmi45sK8niPFR6ril04Yr69XuxGF4tRMk-cG-vVQq-OVOht1eJZjkAMM3kita5v1oMts8Te7idCPqFjwa820ppFXT6JfCfFNCFcT_McuttdCe5ZrM3S6ybdNzAM3xx_8DwKyw?purpose=inline)

[Network Map - MetaDefender OT Security](https://images.openai.com/static-rsc-4/L1Sgp7Cyt6IIRcMu-GVnUC6lTcEgM20QO-Ohe5KpNIungmIKXozB8FeJSpiB6LUtV7uySigVTP3J3FCM4hIrCbYd9ymUO4rRfq7ioKzThihgBlRTN8BKr73vCTAqOlgRm_atBoHgVBho5LtnGLmP3q3S4QGT9QaRfpGs1HLuG3w?purpose=inline)

17

### **Main navigation**

**Overview**

**Devices**

**Topology**

**Scans**

**Security**

**Router Integration**

**Settings**

### **Overview dashboard**

Display these metrics:

# **24**

Discovered devices

# **18**

Online devices

# **3**

Unknown devices

# **6**

Offline devices

Illustrative dashboard values, not actual network measurements.

Other dashboard sections:

- Network activity chart.
- Device type distribution.
- Recently discovered devices.
- Recent network events.
- Active scan progress.
- Agent connectivity.

### **Device inventory**

A table with:

- Device name.
- IP address.
- MAC address.
- Manufacturer.
- Device type.
- Status.
- Trust status.
- Last seen.

### **Device detail page**

`/devices/[deviceId]`

Tabs:

1. Overview.
2. Network Information.
3. Services & Ports.
4. Discovery History.
5. Security & Trust.

### **Topology page**

`/topology`

Use React Flow to show the gateway, discovered devices, and relationships supported by actual network evidence.

## **9. Network scanning configuration**

Recommended starting configuration:

| Setting                  | Initial value                |
| ------------------------ | ---------------------------- |
| Quick scan interval      | 60 seconds                   |
| Full scan interval       | 5 minutes                    |
| Maximum concurrent scans | 1 per network                |
| Offline threshold        | 3 missed cycles              |
| Nmap timeout             | 180 seconds                  |
| Port scanning            | Disabled by default          |
| Retry attempts           | 2                            |
| Target scope             | Configured local subnet only |

These are starting values, not universal network performance guarantees.

For example, if the local subnet is `192.168.1.0/24`, Nethra should scan only that configured network unless the administrator explicitly configures another authorized subnet.

## **10. Docker deployment**

Docker Compose should initially run three services:

| Service  | Container         | Responsibility |
| -------- | ----------------- | -------------- |
| Frontend | `nethra-frontend` | Next.js        |
| Backend  | `nethra-api`      | ASP.NET Core   |
| Database | `nethra-db`       | PostgreSQL     |

The Windows Scanner Agent runs directly on the host.

### **Container communication**

```plaintext
Browser
  |
  | http://windows-host-ip:3000
  v
Nethra Frontend
  |
  | http://api:8080
  v
Nethra API
  |
  | Internal Docker network
  v
PostgreSQL
```

The agent communicates separately:

```plaintext
Windows Scanner Agent
  |
  | http://windows-host-ip:5080
  v
Nethra API
```

Do not assume `localhost` inside a container points to the Windows host.

### **Environment configuration**

```env
# Database
POSTGRES_DB=nethra
POSTGRES_USER=nethra
POSTGRES_PASSWORD=CHANGE_ME

# API
ASPNETCORE_ENVIRONMENT=Production
DB_CONNECTION=CHANGE_ME
AGENT_API_KEY=CHANGE_ME

# Frontend
NEXT_PUBLIC_API_URL=http://192.168.1.10:5080
```

Use actual secret values in an uncommitted `.env` file or an appropriate secret manager. Keep PostgreSQL private to the Docker network.

For the agent, use a protected configuration store for credentials rather than committing secrets in `appsettings.json`.

## **11. Security architecture**

Security should be built into the initial foundation.

| Area                | Implementation                             |
| ------------------- | ------------------------------------------ |
| Dashboard           | User authentication                        |
| API                 | Authorization and validation               |
| Scanner             | Unique agent credentials                   |
| Agent communication | HTTPS in production                        |
| Router credentials  | Encrypted/protected storage                |
| Nmap                | Restricted targets and arguments           |
| Database            | Internal network only                      |
| Firewall            | Restrict API access to trusted LAN         |
| Audit               | Record sensitive operations                |
| Secrets             | Environment variables or protected storage |

For access control, always distinguish between:

- Requested.
- Pending.
- Applied.
- Failed.
- Unsupported.

A successful API request to block a device does not automatically mean the router actually blocked it.

## **12. Development roadmap**

I recommend building Nethra in seven milestones.

**Milestone 1 — Foundation**

Start here

Estimated: 3–4 days

Tasks:

- Create repository structure.
- Create .NET solution and projects.
- Initialize Next.js frontend.
- Configure PostgreSQL.
- Create Docker Compose.
- Implement API health checks.
- Configure environment variables.
- Implement Scalar API documentation.

**Acceptance:** All three Docker services start, communicate, and persist database data across restarts.

**Milestone 2 — Windows Scanner Agent**

Estimated: 4–6 days

- Create .NET Worker Service.
- Detect active network adapters.
- Resolve local subnet and gateway.
- Configure Nmap and Npcap.
- Implement ARP and ICMP discovery.
- Implement agent registration.
- Implement heartbeat.
- Implement job polling.

**Acceptance:** Agent successfully discovers devices on the actual home subnet and reports results.

**Milestone 3 — Device Inventory**

Estimated: 4–5 days

- Create database entities.
- Generate EF Core migrations.
- Implement discovery result ingestion.
- Implement device identity matching.
- Store IP address history.
- Build device inventory UI.
- Build device detail pages.

**Acceptance:** Discovered devices are persisted, identifiable, and visible in the dashboard after restarts.

**Milestone 4 — Monitoring**

Estimated: 3–5 days

- Implement scheduled scans.
- Track device availability.
- Implement online/offline detection.
- Detect newly discovered devices.
- Store device events.
- Implement SignalR.
- Build dashboard metrics.

**Acceptance:** Dashboard reflects device discoveries and availability changes in real time.

**Milestone 5 — Network Intelligence**

Estimated: 4–6 days

- Implement MAC vendor lookup.
- Implement hostname resolution.
- Add mDNS and SSDP discovery.
- Implement device classification.
- Add optional service inspection.
- Build topology visualization.
- Add discovery history.

**Acceptance:** Devices have richer profiles and the network can be visualized using discovered information.

**Milestone 6 — Access Control**

Estimated: 4–7 days, dependent on router support

- Implement `IAccessControlProvider`.
- Implement Windows Firewall provider.
- Identify Huawei router model and firmware.
- Investigate supported management interfaces.
- Implement Huawei integration if feasible.
- Add block/unblock operations.
- Add audit history.

**Acceptance:** Supported access-control operations work and report their actual outcome.

**Milestone 7 — Hardening and Deployment**

Estimated: 3–5 days

- Implement authentication.
- Add authorization policies.
- Secure agent credentials.
- Add logging and error handling.
- Configure backups.
- Install scanner as Windows Service.
- Configure Windows Firewall.
- Perform end-to-end testing.

**Acceptance:** Nethra operates reliably on the home network with protected access and persistent data.

Estimates are approximate part-time development estimates; router integration may take longer depending on hardware and firmware.

## **13. Testing scenarios**

Before considering the MVP complete, test these situations:

| Scenario                       | Expected behavior                     |
| ------------------------------ | ------------------------------------- |
| New phone connects             | New device discovered                 |
| Known laptop reconnects        | Existing device updated               |
| Device changes IP              | IP history updated                    |
| Device disconnects             | Eventually marked offline             |
| Device reconnects              | Marked online                         |
| Agent stops                    | Agent marked disconnected             |
| API restarts                   | Agent resumes communication           |
| Duplicate scan results         | No duplicate device creation          |
| Invalid subnet submitted       | Request rejected                      |
| Router integration unavailable | Core monitoring continues             |
| Device uses randomized MAC     | Identity matching handles uncertainty |

## **14. Important architectural decisions**

There are several things I would deliberately avoid implementing too early.

**1. No message broker initially.** A database-backed job queue is enough for one scanner agent and a home network.

**2. No microservices initially.** Keep the backend modular, but deploy it as one API.

**3. No automatic aggressive port scanning.** Discovery should be lightweight and safe. Service inspection should be an explicit configurable capability.

**4. No router dependency.** The app must discover and monitor devices without requiring router administrator access.

**5. No fabricated topology.** Only display relationships supported by collected information.

**6. No overcomplicated device identity.** Start with MAC, IP history, hostname, and supporting observations. Add more advanced identity matching only when real-world cases require it.

**7. No privileged frontend operations.** The frontend requests operations; the backend validates them; the agent or router provider executes them.

## **15. Initial implementation checklist**

This is the order I would actually follow when beginning development:

**Milestone 1–3 starter checklist**

# **0/14**

Create the Nethra repository

Create Nethra.sln and backend projects

Create the Next.js frontend

Configure PostgreSQL and Docker Compose

Implement API health checks and Scalar

Create initial database entities and migrations

Create the Windows Scanner Agent

Implement network adapter discovery

Install and configure Nmap/Npcap

Implement ARP discovery

Implement agent registration and heartbeat

Implement scan job polling

Submit and persist discovered devices

Build the device inventory dashboard

Reset checklist

## **16. Technical references**

These are useful starting points for implementation:

- [ASP.NET Core documentation](https://learn.microsoft.com/en-us/aspnet/core/?utm_source=chatgpt.com)
- [Entity Framework Core documentation](https://learn.microsoft.com/en-us/ef/core/?utm_source=chatgpt.com)
- [Next.js documentation](https://nextjs.org/docs?utm_source=chatgpt.com)
- [React Flow documentation](https://reactflow.dev/?utm_source=chatgpt.com)
- [PostgreSQL documentation](https://www.postgresql.org/docs/?utm_source=chatgpt.com)
- [Nmap Windows installation guide](https://nmap.org/book/inst-windows.html?trk=article-ssr-frontend-pulse_little-text-block&utm_source=chatgpt.com)
- [Nmap downloads](https://nmap.org/download.html?utm_source=chatgpt.com)

.NET 10 is an LTS release, making it a reasonable choice for the backend and Windows agent.&#x20;

[image](https://www.google.com/s2/favicons?domain=https://dotnet.microsoft.com&sz=32)

.NET+1

## **Final recommendation**

# **Build the discovery engine first.**

The most important proof of concept for Nethra is not the dashboard, topology, or router integration. It is successfully discovering devices on your actual home network and reliably identifying them across repeated scans.

Once that works, the rest of the platform becomes much easier to build around reliable discovery data.

**First milestone:** Get Next.js, ASP.NET Core, and PostgreSQL running in Docker, then establish communication between the API and the Windows Scanner Agent.

I would keep the first release focused on three things: **discover, identify, and monitor.** Everything else can build on top of that foundation.
