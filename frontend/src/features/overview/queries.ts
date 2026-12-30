import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Overview } from "@/lib/types";

export const useOverview = () =>
  useQuery({ queryKey: ["overview"], queryFn: ({ signal }) => api<Overview>("/overview", { signal }) });
