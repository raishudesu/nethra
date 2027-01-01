import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Settings } from "@/lib/types";

export const useSettings = () =>
  useQuery({ queryKey: ["settings"], queryFn: ({ signal }) => api<Settings>("/settings", { signal }) });

export function useSaveSettings() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: (body: Settings) => api<Settings>("/settings", { method: "PUT", body }),
    onSuccess: (settings) => client.setQueryData(["settings"], settings),
  });
}
