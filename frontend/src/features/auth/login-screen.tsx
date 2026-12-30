"use client";

import { useId, useRef, useState, type SubmitEvent } from "react";
import { Brand, ErrorText } from "@/components/ui";
import { api, ApiError } from "@/lib/api";
import { returnPath } from "./return-path";

function explain(error: unknown): Error {
  if (error instanceof ApiError) {
    if (error.status === 401) return new Error("Wrong password. Try again.");
    if (error.status === 429) {
      const wait = !error.retryAfter ? "a minute" : error.retryAfter === 1 ? "1 second" : `${error.retryAfter} seconds`;
      return new Error(`Too many failed attempts. Wait ${wait}, then try again.`);
    }
    if (error.status === 0) return new Error(`${error.message} Check that the API container is running, then try again.`);
  }
  return error instanceof Error ? error : new Error("Sign-in failed. Try again.");
}

export function LoginScreen() {
  const [pending, setPending] = useState(false);
  const [error, setError] = useState<Error | null>(null);
  const password = useRef<HTMLInputElement>(null);
  const errorId = useId();

  const submit = async (event: SubmitEvent) => {
    event.preventDefault();
    if (pending || !password.current) return;
    setPending(true);
    setError(null);
    try {
      await api<void>("/auth/login", { method: "POST", body: { password: password.current.value } });
      // A full page load, so nothing from an earlier session stays in memory. The form stays blocked until it happens.
      window.location.replace(returnPath(new URLSearchParams(window.location.search).get("next")));
    } catch (failure) {
      setError(explain(failure));
      setPending(false);
      password.current?.select();
    }
  };

  return (
    <main className="mx-auto max-w-sm px-4 pt-[12vh] pb-8">
      <Brand />
      {/* If the form is sent before the script has loaded, POST keeps the password out of the address bar. */}
      <form method="post" onSubmit={submit} className="panel mt-1 p-4">
        <h1 className="mb-3 text-xl font-semibold">Sign in</h1>
        {/* Password managers want a user name. Nethra has one administrator and no user names. */}
        <input type="text" name="username" autoComplete="username" value="admin" readOnly hidden />
        <label className="block">
          <span className="mb-1 block text-dim">Password</span>
          <input
            ref={password} type="password" name="password" className="field" autoComplete="current-password" autoFocus required
            readOnly={pending} aria-describedby={errorId}
          />
        </label>
        <div id={errorId}><ErrorText error={error} /></div>
        <button className="btn btn-primary mt-3 w-full" disabled={pending}>{pending ? "Signing in…" : "Sign in"}</button>
      </form>
    </main>
  );
}
