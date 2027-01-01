import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useCallback } from "react";
import { api, ApiError } from "@/lib/api";
import type { WifiPasswordsStatus } from "@/lib/types";

export const useWifiPasswords = () =>
  useQuery({ queryKey: ["wifi-passwords"], queryFn: ({ signal }) => api<WifiPasswordsStatus>("/wifi-passwords", { signal }) });

/** For answers with secrets. They must not go through the query client, which keeps what it gets. */
export function usePrivatePost() {
  const client = useQueryClient();
  return useCallback(async <T,>(path: string, body: unknown = {}): Promise<T> => {
    try {
      return await api<T>(path, { method: "POST", body });
    } catch (error) {
      // The next answer of any query ends the session, or shows what changed.
      if (error instanceof ApiError && (error.status === 401 || error.status === 409)) void client.invalidateQueries({ queryKey: ["wifi-passwords"] });
      throw error;
    }
  }, [client]);
}
