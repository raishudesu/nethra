/** A reason to look at an open port. The port number only shows the usual use, so none of these proves a problem. */
export type PortWarning = { ports: number[]; title: string; why: string; step: string };

// Only ports that the agent tries. Plain web pages (80, 8080) are left out, because almost every router and printer has one.
export const portWarnings: PortWarning[] = [
  {
    ports: [23], title: "Telnet",
    why: "Remote control without encryption. Few home devices still need it, and attacks on cameras and routers often start here.",
    step: "Turn Telnet off in the settings of the device. If there is no such setting, install the latest firmware. If it stays open, consider replacing the device.",
  },
  {
    ports: [21], title: "FTP",
    why: "File transfer that sends passwords without encryption.",
    step: "Turn FTP off in the settings of the device if you do not use it. If you need file transfer, use SFTP instead.",
  },
  {
    ports: [3389, 5900], title: "Remote desktop",
    why: "Lets another device see and control the screen after sign-in.",
    step: "If you do not use Remote Desktop, VNC or screen sharing, turn it off. If you do, use a strong password and do not forward the port in your router.",
  },
  {
    ports: [139, 445, 548, 2049], title: "File sharing",
    why: "Normal for a network drive, and for a PC that shares folders or a printer.",
    step: "Check that you share files on purpose, and that every share needs a password. If not, turn file sharing off.",
  },
  {
    ports: [3306, 5432, 6379, 27017], title: "Database",
    why: "A database is rarely meant to be reached by other devices, and some have no password at first.",
    step: "If you run it yourself, let it listen on its own device only, or set a password.",
  },
];

/** The warnings that match, each with only the ports that are open. */
export const findPortWarnings = (openPorts: number[]): PortWarning[] =>
  portWarnings
    .map((warning) => ({ ...warning, ports: warning.ports.filter((port) => openPorts.includes(port)) }))
    .filter(({ ports }) => ports.length > 0);
