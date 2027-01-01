import { useMutation, useQuery } from "@tanstack/react-query";
import { api, ApiError } from "@/lib/api";
import type { DnsRecordType, ToolRun, ToolType } from "@/lib/types";

export type ToolRequest = { type: ToolType; deviceId?: string; target?: string; recordType?: DnsRecordType };

const isFinished = (run?: ToolRun) => run?.status === "Completed" || run?.status === "Failed";

/** Starts a tool and asks for its result until there is one. */
export function useTool() {
  const start = useMutation({ mutationFn: (body: ToolRequest) => api<ToolRun>("/tools", { method: "POST", body }) });
  const id = start.data?.id;
  const query = useQuery({
    queryKey: ["tools", id],
    queryFn: ({ signal }) => api<ToolRun>(`/tools/${id}`, { signal }),
    // The API forgets a result after some minutes, so a finished one is not loaded again.
    enabled: ({ state }) => id !== undefined && !isFinished(state.data) && !(state.error instanceof ApiError && state.error.status === 404),
    refetchInterval: 500,
  });
  const run = query.data ?? start.data;
  const error = start.error ?? (isFinished(run) ? null : query.error);
  return { start: start.mutate, run, error, busy: start.isPending || (id !== undefined && !isFinished(run) && !error) };
}
