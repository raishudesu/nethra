"use client";

import Link from "next/link";
import { Empty, ErrorText, Panel, QueryView, Time } from "@/components/ui";
import { alertLabels, alertSubject } from "./alert";
import { NotificationSettings } from "./notifications";
import { useAlerts, useReadAlerts } from "./queries";

export function AlertsScreen() {
  const alerts = useAlerts();
  const read = useReadAlerts();
  return (
    <>
      <h1 className="mb-4 text-xl font-semibold">Alerts</h1>
      <QueryView query={alerts}>
        {(list) => (
          <>
            <NotificationSettings alerts={list} />
            <Panel title="Latest 100 alerts">
              {list.length === 0 ? (
                <Empty>No alerts yet. You get one for a new device, for an untrusted device that comes online, for a trusted device that stays away, when the internet connection fails, when an inspection finds a new open port, and when another router answers.</Empty>
              ) : (
                <>
                  <div className="border-b border-line px-4 py-3">
                    <button type="button" className="btn" disabled={read.isPending || list.every((alert) => alert.readAt)} onClick={() => read.mutate(list[0].createdAt)}>
                      Mark all as read
                    </button>
                    <ErrorText error={read.error} />
                  </div>
                  <ul className="divide-y divide-line">
                    {list.map((alert) => (
                      <li key={alert.id} className="grid grid-cols-[6.5rem_1fr] gap-x-3 px-4 py-1.5">
                        <span className="text-dim"><Time iso={alert.createdAt} /></span>
                        <span className="flex min-w-0 flex-wrap gap-x-3">
                          <span className={alert.readAt ? "text-dim" : "font-semibold"}>
                            {alertLabels[alert.type]}{!alert.readAt && <span className="sr-only"> (unread)</span>}
                          </span>
                          <Link href={alertSubject(alert).href} className="link wrap-anywhere">{alertSubject(alert).text}</Link>
                        </span>
                      </li>
                    ))}
                  </ul>
                </>
              )}
            </Panel>
          </>
        )}
      </QueryView>
    </>
  );
}
