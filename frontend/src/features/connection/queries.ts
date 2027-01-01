import { useQuery } from "@tanstack/react-query";
import { api, ApiError } from "@/lib/api";
import type { Connection, ToolRun, WifiReport } from "@/lib/types";

export const useConnection = () =>
  useQuery({ queryKey: ["connection"], queryFn: ({ signal }) => api<Connection>("/connection", { signal }) });

async function readWifi(signal: AbortSignal): Promise<WifiReport> {
  let run = await api<ToolRun>("/tools", { method: "POST", body: { type: "Wifi" }, signal });
  while (run.status === "Pending" || run.status === "Running") {
    await new Promise((resolve) => setTimeout(resolve, 500));
    signal.throwIfAborted();
    run = await api<ToolRun>(`/tools/${run.id}`, { signal });
  }
  // As an API error, so that the page shows it above an older result too.
  if (!run.result?.wifi) throw new ApiError(502, run.error ?? "The scanner agent gave no result.");
  return run.result.wifi;
}

/** Each read can start a Wi-Fi scan, so unlike other data it is not loaded again when something else changes. */
export const useWifi = () =>
  useQuery({ queryKey: ["wifi"], queryFn: ({ signal }) => readWifi(signal), staleTime: "static", refetchInterval: 120_000, retry: false });
