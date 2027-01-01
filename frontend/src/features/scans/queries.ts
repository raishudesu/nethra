import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { DiscoverySource, Scan, ScanType } from "@/lib/types";

export const useScans = () =>
  useQuery({ queryKey: ["scans"], queryFn: ({ signal }) => api<Scan[]>("/scans", { signal }) });

export const useStartScan = () =>
  useMutation({ mutationFn: (body: { scanType: Extract<ScanType, "Quick" | "Full">; sources?: DiscoverySource[] }) => api<Scan>("/scans", { method: "POST", body }) });

export const useCancelScan = () =>
  useMutation({ mutationFn: (id: string) => api<Scan>(`/scans/${id}/cancel`, { method: "POST" }) });
