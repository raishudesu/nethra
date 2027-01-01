import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Router } from "@/lib/types";

export const useRouterInfo = () =>
  useQuery({ queryKey: ["router"], queryFn: ({ signal }) => api<Router>("/router", { signal }) });

export const useAcceptRouter = () =>
  useMutation({ mutationFn: (macAddress: string) => api<void>("/router/accept", { method: "POST", body: { macAddress } }) });

export const useJoinNetwork = () =>
  useMutation({ mutationFn: (networkId: string) => api<void>("/router/join", { method: "POST", body: { networkId } }) });
