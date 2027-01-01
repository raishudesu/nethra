import { useMutation, useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Alert } from "@/lib/types";

export const useAlerts = () =>
  useQuery({
    queryKey: ["alerts"],
    queryFn: ({ signal }) => api<Alert[]>("/alerts", { signal }),
    // Notifications matter most while another window covers this page.
    refetchIntervalInBackground: true,
  });

export const useReadAlerts = () =>
  useMutation({ mutationFn: (until: string) => api<void>("/alerts/read", { method: "POST", body: { until } }) });
