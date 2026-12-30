"use client";

import type { UseQueryResult } from "@tanstack/react-query";
import { useId, useSyncExternalStore, type ReactNode } from "react";
import { ApiError } from "@/lib/api";
import { formatDateTime, formatRelative } from "@/lib/format";
import { useNow } from "@/lib/use-now";

export function Brand() {
  return (
    <span className="flex items-center gap-2 py-3 text-base font-semibold">
      <svg viewBox="0 0 16 16" className="size-5 text-accent" aria-hidden="true">
        <path d="M1 8 8 2l7 6-7 6z" fill="none" stroke="currentColor" strokeWidth="1.5" />
        <rect x="6" y="6" width="4" height="4" fill="currentColor" />
      </svg>
      Nethra
    </span>
  );
}

export function Panel({ title, aside, children, className = "" }: { title: string; aside?: ReactNode; children: ReactNode; className?: string }) {
  const id = useId();
  return (
    <section aria-labelledby={id} className={`panel min-w-0 ${className}`}>
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b border-line px-4 py-2.5">
        <h2 id={id} className="font-semibold">{title}</h2>
        {aside}
      </div>
      {children}
    </section>
  );
}

export function Time({ iso }: { iso: string }) {
  const now = useNow();
  return (
    <time dateTime={iso} title={formatDateTime(iso)} className="whitespace-nowrap">
      {formatRelative(iso, now)}
    </time>
  );
}

export function ErrorText({ error }: { error: Error | null }) {
  // The live region must exist before its text changes, or screen readers skip it.
  return (
    <div role="alert">
      {error && <p className="mt-2 text-sm text-bad">{error.message}</p>}
    </div>
  );
}

const noSubscription = () => () => {};

export function QueryView<T>({ query, children }: { query: UseQueryResult<T>; children: (data: T) => ReactNode }) {
  // Next.js hydrates pages after the shell. By then the shared cache can hold data that the server HTML lacks.
  const hydrated = useSyncExternalStore(noSubscription, () => true, () => false);
  if (hydrated && query.data !== undefined) {
    const failed = query.error instanceof ApiError && query.error.status > 0;
    return (
      <>
        {failed && <p className="px-4 py-2 text-sm text-bad">Could not refresh: {query.error?.message}</p>}
        {children(query.data)}
      </>
    );
  }
  // Connection loss is already reported once, by the page banner.
  if (hydrated && query.error instanceof ApiError && query.error.status === 0) {
    return <p className="px-4 py-6 text-dim">No data yet. This loads as soon as the API answers.</p>;
  }
  if (hydrated && query.isError) {
    return (
      <div className="px-4 py-6" role="alert">
        <p className="mb-3">{query.error.message}</p>
        <button type="button" className="btn" onClick={() => query.refetch()}>Try again</button>
      </div>
    );
  }
  return <p className="px-4 py-6 text-dim" role="status">Loading…</p>;
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="max-w-prose px-4 py-6 text-dim">{children}</p>;
}
