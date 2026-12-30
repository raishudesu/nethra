"use client";

import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { MutationCache, QueryClient, QueryClientProvider, useQueryClient } from "@tanstack/react-query";
import { createContext, useContext, useEffect, useState, type ReactNode } from "react";
import { API_URL, ApiError } from "@/lib/api";

function createQueryClient() {
  const client: QueryClient = new QueryClient({
    // Any write can change counts, lists and events. A failed write (409) means our view was old.
    mutationCache: new MutationCache({ onSettled: () => void client.invalidateQueries() }),
    defaultOptions: {
      queries: {
        refetchInterval: 30_000,
        // The API is local, so it can be reachable while the browser reports no internet.
        networkMode: "always",
        retry: (count, error) => count < 1 && !(error instanceof ApiError && error.status > 0),
      },
      mutations: { networkMode: "always" },
    },
  });
  return client;
}

const LiveContext = createContext(false);
export const useLive = () => useContext(LiveContext);

function LiveUpdates({ children }: { children: ReactNode }) {
  const client = useQueryClient();
  const [live, setLive] = useState(false);

  useEffect(() => {
    let stopped = false;
    let timer: ReturnType<typeof setTimeout>;
    const connection = new HubConnectionBuilder()
      .withUrl(`${API_URL}/hubs/network`, { withCredentials: false })
      .withAutomaticReconnect({
        nextRetryDelayInMilliseconds: ({ previousRetryCount }) => Math.min(1000 * 2 ** previousRetryCount, 15_000),
      })
      .configureLogging(LogLevel.None)
      .build();

    const refresh = () => void client.invalidateQueries();
    const connected = () => {
      setLive(true);
      refresh(); // Messages sent while disconnected are lost.
    };
    // withAutomaticReconnect does not cover a failed first start.
    const start = () => {
      connection.start().then(
        () => !stopped && connected(),
        () => {
          if (!stopped) timer = setTimeout(start, 5000);
        },
      );
    };
    connection.on("changed", refresh);
    connection.onreconnecting(() => setLive(false));
    connection.onreconnected(connected);
    connection.onclose(() => {
      setLive(false);
      if (!stopped) timer = setTimeout(start, 5000);
    });
    start();

    return () => {
      stopped = true;
      clearTimeout(timer);
      void connection.stop();
    };
  }, [client]);

  return <LiveContext value={live}>{children}</LiveContext>;
}

export function Providers({ children }: { children: ReactNode }) {
  const [client] = useState(createQueryClient);
  return (
    <QueryClientProvider client={client}>
      <LiveUpdates>{children}</LiveUpdates>
    </QueryClientProvider>
  );
}
