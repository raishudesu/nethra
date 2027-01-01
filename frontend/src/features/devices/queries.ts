import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Device, DeviceActivity, DeviceDetail, DeviceEvent, DeviceServices, Scan, TrustStatus } from "@/lib/types";

const path = (id: string) => `/devices/${encodeURIComponent(id)}`;

export const useDevices = () =>
  useQuery({ queryKey: ["devices"], queryFn: ({ signal }) => api<Device[]>("/devices", { signal }) });

export const useDevice = (id: string) =>
  useQuery({ queryKey: ["devices", id], queryFn: ({ signal }) => api<DeviceDetail>(path(id), { signal }) });

export const useDeviceHistory = (id: string) =>
  useQuery({
    queryKey: ["devices", id, "history"],
    queryFn: ({ signal }) => api<DeviceEvent[]>(`${path(id)}/history`, { signal }),
  });

export const useDeviceActivity = (id: string) =>
  useQuery({
    queryKey: ["devices", id, "activity"],
    queryFn: ({ signal }) => api<DeviceActivity[]>(`${path(id)}/activity`, { signal }),
  });

export const useDeviceServices = (id: string) =>
  useQuery({
    queryKey: ["devices", id, "services"],
    queryFn: ({ signal }) => api<DeviceServices>(`${path(id)}/services`, { signal }),
  });

export const useInspectDevice = (id: string) =>
  useMutation({ mutationFn: () => api<Scan>(`${path(id)}/services/inspect`, { method: "POST" }) });

export type DeviceEdit = { friendlyName?: string; deviceType?: string; note?: string; tags?: string[] };

export function useEditDevice(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: DeviceEdit) => api<DeviceDetail>(path(id), { method: "PATCH", body }),
    onSuccess: (device) => client.setQueryData(["devices", id], device),
  });
}

export function useSetTrust(id: string) {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (trustStatus: TrustStatus) => api<DeviceDetail>(`${path(id)}/trust`, { method: "PUT", body: { trustStatus } }),
    onSuccess: (device) => client.setQueryData(["devices", id], device),
  });
}
