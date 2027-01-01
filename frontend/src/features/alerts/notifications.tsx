"use client";

import { useRouter } from "next/navigation";
import { useEffect, useState, useSyncExternalStore } from "react";
import { Panel } from "@/components/ui";
import type { Alert } from "@/lib/types";
import { alertLabels, alertsSince, alertSubject } from "./alert";
import { useAlerts } from "./queries";

// The creation time of the newest alert that this browser has shown. Missing while notifications are off.
const storageKey = "nethra-notified-until";
const changeEvent = "nethra-notifications";

function setNotifiedUntil(value: string | null) {
  if (value === null) localStorage.removeItem(storageKey);
  else localStorage.setItem(storageKey, value);
  window.dispatchEvent(new Event(changeEvent));
}

function subscribe(onChange: () => void) {
  window.addEventListener(changeEvent, onChange);
  window.addEventListener("storage", onChange);
  return () => {
    window.removeEventListener(changeEvent, onChange);
    window.removeEventListener("storage", onChange);
  };
}

const isOn = () => "Notification" in window && Notification.permission === "granted" && localStorage.getItem(storageKey) !== null;

/** The tag makes two open tabs show an alert once. Returns false where pages cannot show notifications, as on Android. */
function show(title: string, body: string, tag: string, onClick?: () => void): boolean {
  try {
    const notification = new Notification(title, { body, tag, icon: "/icon.svg" });
    notification.onclick = () => {
      window.focus();
      notification.close();
      onClick?.();
    };
    return true;
  } catch {
    return false;
  }
}

/** Shows new alerts as notifications of the operating system while any page of the dashboard is open. */
export function AlertNotifier() {
  const { data } = useAlerts();
  const router = useRouter();

  useEffect(() => {
    const since = isOn() ? localStorage.getItem(storageKey) : null;
    if (!data || since === null) return;
    const alerts = alertsSince(data, since);
    if (alerts.length === 0) return;

    setNotifiedUntil(alerts[0].createdAt);
    if (alerts.length > 3) {
      show(`${alerts.length} new alerts`, "Open Nethra to see them.", alerts[0].id, () => router.push("/alerts"));
      return;
    }
    for (const alert of alerts) {
      const { href, text } = alertSubject(alert);
      show(alertLabels[alert.type], text, alert.id, () => router.push(href));
    }
  }, [data, router]);

  return null;
}

export function NotificationSettings({ alerts }: { alerts: Alert[] }) {
  const on = useSyncExternalStore(subscribe, isOn, () => false);
  const [problem, setProblem] = useState("");

  const turnOn = async () => {
    if (!("Notification" in window)) {
      setProblem("This browser cannot show notifications on this address. On this PC, use http://localhost:3000.");
      return;
    }
    if ((await Notification.requestPermission()) !== "granted") {
      setProblem("The browser blocks notifications for this page. Allow them in the site settings, next to the address.");
      return;
    }
    if (!show("Notifications are on", "Nethra shows new alerts like this.", "nethra-on")) {
      setProblem("This browser cannot show notifications from a page.");
      return;
    }
    setProblem("");
    // Only later alerts are shown. The list on this page has the others.
    setNotifiedUntil(alerts[0]?.createdAt ?? new Date(0).toISOString());
  };

  return (
    <Panel title="Notifications on this device" className="mb-4">
      <div className="p-4">
        <button type="button" className="btn" onClick={() => on ? setNotifiedUntil(null) : void turnOn()}>
          {on ? "Turn off notifications" : "Turn on notifications"}
        </button>
        <p className="mt-2 max-w-prose text-dim">
          {on ? "On. " : ""}New alerts appear in the notification center while Nethra is open in this browser, also in a tab in the background. Keep the tab pinned to get them all day.
        </p>
        <div role="alert">{problem && <p className="mt-2 text-bad">{problem}</p>}</div>
      </div>
    </Panel>
  );
}
