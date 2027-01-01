import qrcode from "qrcode-generator";
import type { SavedNetwork } from "../../lib/types.ts";

const escape = (text: string) => text.replace(/[\\;,:"]/g, "\\$&");

/** Whether phones can join such a network from a QR code. They know no code for WEP that all of them read, and none for a company sign-in. */
export const needsPassword = ({ security }: SavedNetwork) => security === "Wpa" || security === "Wpa2" || security === "Wpa3";
export const isOpen = ({ security }: SavedNetwork) => security === "Open" || security === "EnhancedOpen";

/** The text of a Wi-Fi QR code, or null when no correct one is possible. Phones use the type WPA for WPA2 and WPA3 too. */
export function wifiQrText(network: SavedNetwork, password: string | null): string | null {
  if (network.ssid === null || (password === null ? !isOpen(network) : !needsPassword(network))) return null;
  const secret = password === null ? "T:nopass" : `T:WPA;P:${escape(password)}`;
  return `WIFI:${secret};S:${escape(network.ssid)};${network.isHidden ? "H:true;" : ""};`;
}

const QUIET_ZONE = 4;

/** An SVG path with a square for each dark module, and the size of the whole code with its quiet zone. */
export function qrPath(text: string): { size: number; path: string } {
  // The library finds the smallest version, adds the error correction and picks the mask.
  const code = qrcode(0, "M");
  // It takes one character for each byte.
  code.addData(String.fromCharCode(...new TextEncoder().encode(text)), "Byte");
  code.make();
  const count = code.getModuleCount();
  let path = "";
  for (let y = 0; y < count; y++) {
    for (let x = 0; x < count; x++) if (code.isDark(y, x)) path += `M${x + QUIET_ZONE} ${y + QUIET_ZONE}h1v1h-1z`;
  }
  return { size: count + 2 * QUIET_ZONE, path };
}
