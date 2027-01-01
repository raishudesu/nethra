import type { WifiBand, WifiNetwork, WifiSecurity } from "../../lib/types.ts";

export const bandLabels: Record<WifiBand, string> = { Ghz2: "2.4 GHz", Ghz5: "5 GHz", Ghz6: "6 GHz" };

export const securityLabels: Record<WifiSecurity, string> = {
  Unknown: "Not known",
  Open: "Open, not encrypted",
  EnhancedOpen: "Open, encrypted (OWE)",
  Wep: "WEP (not safe)",
  Wpa: "WPA (old)",
  Wpa2: "WPA2",
  Wpa2Wpa3: "WPA2 and WPA3",
  Wpa3: "WPA3",
  Enterprise: "Enterprise",
};

export const signalLabel = (dbm: number) =>
  `${dbm} dBm (${dbm >= -60 ? "strong" : dbm >= -70 ? "good" : dbm >= -80 ? "weak" : "very weak"})`;

type Place = Pick<WifiNetwork, "band" | "channel" | "widthMhz">;

/** The first and last channel number that a network uses or disturbs. */
function channelRange({ band, channel, widthMhz }: Place): [number, number] {
  const width = widthMhz ?? 20;
  // shortcut: a 40 MHz network counts on both sides of its channel, send the side from the agent if these become common at 2.4 GHz.
  if (band === "Ghz2") return width > 20 ? [channel - 6, channel + 6] : [channel - 2, channel + 2];
  // Wider channels are fixed blocks of 20 MHz channels, which are 4 numbers apart.
  const base = band === "Ghz6" ? 1 : channel >= 149 ? 149 : 36;
  const size = (width / 20) * 4;
  const start = base + Math.floor((channel - base) / size) * size;
  return [start, start + size - 4];
}

export function overlaps(a: Place, b: Place): boolean {
  const [aStart, aEnd] = channelRange(a);
  const [bStart, bEnd] = channelRange(b);
  return a.band === b.band && aStart <= bEnd && bStart <= aEnd;
}

// Weaker networks hardly disturb.
const AUDIBLE_DBM = -80;

export type ChannelHint = { own: WifiNetwork; count: number; better: { label: string; count: number } | null };

/** For the strongest own access point of each band: how many other networks share its channel, and a clearly emptier one if there is any. */
export function channelHints(nearby: WifiNetwork[]): ChannelHint[] {
  const isOwn = (network: WifiNetwork) => network.isOwn || network.isConnected;
  return (["Ghz2", "Ghz5", "Ghz6"] as const).flatMap((band) => {
    const inBand = nearby.filter((network) => network.band === band).sort((a, b) => b.signalDbm - a.signalDbm);
    const own = inBand.find((network) => network.isConnected) ?? inBand.find(isOwn);
    if (!own) return [];
    const others = inBand.filter((network) => !isOwn(network) && network.signalDbm >= AUDIBLE_DBM);
    const countAt = (place: Place) => others.filter((other) => overlaps(place, other)).length;
    const count = countAt(own);
    const best = candidates(own)
      .map(({ label, ...place }) => ({ label, count: countAt(place) }))
      .sort((a, b) => a.count - b.count)[0];
    return [{ own, count, better: best && count - best.count >= 2 && best.count <= count / 2 ? best : null }];
  });
}

function candidates(own: WifiNetwork): (Place & { label: string })[] {
  if (own.band === "Ghz2") {
    return [1, 6, 11].filter((channel) => channel !== own.channel).map((channel) => ({ band: "Ghz2", channel, widthMhz: 20, label: `channel ${channel}` }));
  }
  // Only the blocks that need no radar check (DFS). A 160 MHz channel does not fit in one of them.
  if (own.band === "Ghz5" && own.widthMhz !== null && own.widthMhz <= 80) {
    return [36, 149]
      .map((channel) => ({ band: "Ghz5" as const, channel, widthMhz: 80, label: `channels ${channel} to ${channel + 12}` }))
      .filter((block) => !overlaps(block, own));
  }
  return [];
}
