import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Activity, Overview } from "@/lib/types";

export const useOverview = () =>
  useQuery({ queryKey: ["overview"], queryFn: ({ signal }) => api<Overview>("/overview", { signal }) });

export const useActivity = () =>
  useQuery({ queryKey: ["activity"], queryFn: ({ signal }) => api<Activity[]>("/activity", { signal }) });
