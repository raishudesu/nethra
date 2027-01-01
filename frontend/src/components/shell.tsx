"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { Suspense, type ReactNode } from "react";
import { AlertNotifier } from "@/features/alerts/notifications";
import { useAlerts } from "@/features/alerts/queries";
import { useSignOut } from "@/features/auth/queries";
import { useOverview } from "@/features/overview/queries";
import { ApiError } from "@/lib/api";
import { useLive } from "./providers";
import { Brand, Time } from "./ui";

const pages = [
  { href: "/overview", label: "Overview" },
  { href: "/alerts", label: "Alerts" },
  { href: "/devices", label: "Devices" },
  { href: "/topology", label: "Topology" },
  { href: "/scans", label: "Scans" },
  { href: "/security", label: "Security" },
  { href: "/connection", label: "Connection" },
  { href: "/speed-test", label: "Speed test" },
  { href: "/tools", label: "Tools" },
  { href: "/settings", label: "Settings" },
] as const;

function NavLinks({ path, unread = 0 }: { path: string; unread?: number }) {
  return pages.map(({ href, label }) => (
    <Link
      key={href}
      href={href}
      aria-current={path === href ? "page" : path.startsWith(`${href}/`) ? "true" : undefined}
      className="border-b-2 border-transparent px-2.5 py-3 text-dim hover:text-ink aria-[current]:border-accent aria-[current]:font-semibold aria-[current]:text-ink"
    >
      {label}
      {href === "/alerts" && unread > 0 && (
        <span className="ml-1.5 rounded-sm bg-accent px-1.5 font-mono text-on-accent">{unread}<span className="sr-only"> unread</span></span>
      )}
    </Link>
  ));
}

function CurrentNavLinks() {
  const { data } = useAlerts();
  return <NavLinks path={usePathname()} unread={data?.filter((alert) => !alert.readAt).length} />;
}

function Notice() {
  const { data, error, refetch } = useOverview();

  if (error instanceof ApiError && error.status === 0) {
    return (
      <div className="notice" role="alert">
        <p>
          <strong>API not reachable.</strong>{" "}
          {data ? "This page shows the last data it received." : "Check that the API container is running."} Nethra keeps trying.
        </p>
        <button type="button" className="btn" onClick={() => refetch()}>Try now</button>
      </div>
    );
  }
  if (!data || data.agent?.connected) return null;
  return (
    <div className="notice" role="alert">
      {data.agent ? (
        <p>
          <strong>Scanner agent disconnected.</strong> Last contact with {data.agent.name}: <Time iso={data.agent.lastHeartbeatAt} />.
          Device data is out of date until the agent runs again.
        </p>
      ) : (
        <p>
          <strong>No scanner agent yet.</strong> Start the scanner agent on a Windows PC in your home network. Devices appear after its first scan.
        </p>
      )}
    </div>
  );
}

export function Shell({ children }: { children: ReactNode }) {
  const live = useLive();
  const signOut = useSignOut();
  return (
    <>
      <a href="#main" className="btn sr-only focus:not-sr-only focus:absolute focus:left-2 focus:top-2 focus:z-10">Skip to content</a>
      <header className="border-b border-line bg-panel">
        <div className="mx-auto flex max-w-7xl flex-wrap items-center gap-x-3 px-4 sm:gap-x-6">
          <Brand />
          <nav aria-label="Main" className="order-last -mx-2.5 flex w-full flex-wrap xl:order-none xl:mx-0 xl:w-auto">
            <Suspense fallback={<NavLinks path="" />}>
              <CurrentNavLinks />
            </Suspense>
          </nav>
          <span role="status" className="ml-auto text-sm text-dim" title={live ? undefined : "The page refreshes every 30 seconds until live updates return."}>
            {live ? "Live updates on" : "Live updates off"}
          </span>
          <button type="button" className="btn" disabled={signOut.isPending} onClick={() => signOut.mutate()}>Sign out</button>
        </div>
      </header>
      <main id="main" tabIndex={-1} className="mx-auto max-w-7xl px-4 py-5 outline-none">
        {signOut.error && (
          <div className="notice" role="alert">
            <p><strong>Sign-out failed.</strong> You are still signed in. {signOut.error.message}</p>
            <button type="button" className="btn" onClick={() => signOut.reset()}>Dismiss</button>
          </div>
        )}
        <Notice />
        <AlertNotifier />
        {children}
      </main>
    </>
  );
}
