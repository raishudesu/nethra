import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Scan, ScanType } from "@/lib/types";

export const useScans = () =>
  useQuery({ queryKey: ["scans"], queryFn: ({ signal }) => api<Scan[]>("/scans", { signal }) });

export const useStartScan = () =>
  useMutation({ mutationFn: (scanType: Exclude<ScanType, "Services">) => api<Scan>("/scans", { method: "POST", body: { scanType } }) });

export const useCancelScan = () =>
  useMutation({ mutationFn: (id: string) => api<Scan>(`/scans/${id}/cancel`, { method: "POST" }) });
