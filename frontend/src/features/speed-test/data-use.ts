import type { SpeedTest } from "../../lib/types.ts";

/** The agent downloads for 8 seconds and uploads for 8 seconds, so each Mbps of the line costs about 1 MB in its direction. */
export const testMegabytes = ({ downloadMbps, uploadMbps }: Pick<SpeedTest, "downloadMbps" | "uploadMbps">) => downloadMbps + uploadMbps;

export const monthlyGigabytes = (megabytes: number, hours: number) => (megabytes * ((30 * 24) / hours)) / 1000;
