"use client";

import { HubConnectionBuilder, LogLevel } from "@microsoft/signalr";
import { MutationCache, QueryCache, QueryClient, QueryClientProvider, useQueryClient } from "@tanstack/react-query";
import { createContext, useCallback, useContext, useEffect, useState, type ReactNode } from "react";
import { flushSync } from "react-dom";
import { api, ApiError } from "@/lib/api";

function createQueryClient(onUnauthorized: () => void) {
  const onError = (error: Error) => {
    if (error instanceof ApiError && error.status === 401) onUnauthorized();
  };
  const client: QueryClient = new QueryClient({
    queryCache: new QueryCache({ onError }),
    // Any write can change counts, lists and events. A failed write (409) means our view was old.
    mutationCache: new MutationCache({ onError, onSettled: () => void client.invalidateQueries() }),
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
    let failures = 0;
    let timer: ReturnType<typeof setTimeout>;
    const connection = new HubConnectionBuilder().withUrl("/hubs/network").configureLogging(LogLevel.None).build();

    const refresh = () => void client.invalidateQueries();
    const retry = () => {
      if (!stopped) timer = setTimeout(start, Math.min(1000 * 2 ** failures++, 15_000));
    };
    // The SignalR client hides the HTTP status of a failed start, so ask the API. The query cache handles a 401.
    const checkSession = () =>
      client.fetchQuery({ queryKey: ["session"], queryFn: () => api<void>("/auth/session").then(() => true), retry: false }).catch(() => {});
    const start = () => {
      connection.start().then(
        () => {
          if (stopped) return;
          failures = 0;
          setLive(true);
          refresh(); // Messages sent while disconnected are lost.
        },
        async () => {
          if (!stopped) await checkSession();
          retry();
        },
      );
    };
    connection.on("changed", refresh);
    connection.onclose(() => {
      setLive(false);
      retry();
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

const EndSessionContext = createContext<(loginUrl: string) => void>(() => {});
export const useEndSession = () => useContext(EndSessionContext);

export function Providers({ children }: { children: ReactNode }) {
  const [loginUrl, setLoginUrl] = useState<string | null>(null);
  // Synchronous, so that private data, polling and the live connection are gone before anything else can run.
  const endSession = useCallback((url: string) => flushSync(() => setLoginUrl((current) => current ?? url)), []);
  const [client] = useState(() =>
    createQueryClient(() => endSession(`/login?next=${encodeURIComponent(window.location.pathname + window.location.search)}`)),
  );

  useEffect(() => {
    if (!loginUrl) return;
    client.clear();
    window.location.replace(loginUrl);
    // The Back button can restore this emptied page from memory.
    const reload = (event: PageTransitionEvent) => event.persisted && window.location.reload();
    window.addEventListener("pageshow", reload);
    return () => window.removeEventListener("pageshow", reload);
  }, [client, loginUrl]);

  if (loginUrl) return null;
  return (
    <QueryClientProvider client={client}>
      <EndSessionContext value={endSession}>
        <LiveUpdates>{children}</LiveUpdates>
      </EndSessionContext>
    </QueryClientProvider>
  );
}
