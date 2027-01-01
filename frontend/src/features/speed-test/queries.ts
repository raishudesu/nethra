import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Scan, SpeedTest } from "@/lib/types";

export const useSpeedTests = () =>
  useQuery({ queryKey: ["speed-tests"], queryFn: ({ signal }) => api<SpeedTest[]>("/speed-tests", { signal }) });

export const useStartSpeedTest = () => useMutation({ mutationFn: () => api<Scan>("/speed-tests", { method: "POST" }) });
