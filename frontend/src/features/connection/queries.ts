import { useQuery } from "@tanstack/react-query";
import { api } from "@/lib/api";
import type { Connection } from "@/lib/types";

export const useConnection = () =>
  useQuery({ queryKey: ["connection"], queryFn: ({ signal }) => api<Connection>("/connection", { signal }) });
