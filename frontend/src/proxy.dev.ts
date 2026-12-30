import { NextResponse, type NextRequest } from "next/server";

/**
 * Only `next dev` loads this file (see pageExtensions in next.config.ts). The rewrite to the API changes the Host header,
 * so the API would refuse the dashboard's own Origin. Remove that Origin, and leave a foreign one for the API to refuse.
 */
export function proxy(request: NextRequest) {
  const headers = new Headers(request.headers);
  if (headers.get("origin") === `http://${headers.get("host")}`) headers.delete("origin");
  return NextResponse.next({ request: { headers } });
}

export const config = { matcher: ["/api/:path*", "/hubs/:path*"] };
