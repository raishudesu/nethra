const fallback = "/overview";
const base = "http://nethra.invalid";

/** The page to open after sign-in. `next` comes from the address bar, so anything but a path on this site is refused. */
export function returnPath(next: string | null): string {
  if (!next?.startsWith("/") || !URL.canParse(next, base)) return fallback;
  // The browser's own parser decides, because it reads "/\evil" and "/<tab>/evil" as another site.
  const url = new URL(next, base);
  // "/.//evil" stays on this site, but its cleaned path "//evil" would not.
  if (url.origin !== base || url.pathname.startsWith("//") || /^\/login\/?$/.test(url.pathname)) return fallback;
  return url.pathname + url.search + url.hash;
}
