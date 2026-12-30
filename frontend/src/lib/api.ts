export class ApiError extends Error {
  /** HTTP status, or 0 when the API did not answer. */
  readonly status: number;
  /** Seconds to wait before the next attempt, if the API gave them. */
  readonly retryAfter: number | null;

  constructor(status: number, message: string, retryAfter: number | null = null) {
    super(message);
    this.status = status;
    this.retryAfter = retryAfter;
  }
}

const unreachable = () => new ApiError(0, "Cannot reach the Nethra API.");

type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> };

export async function api<T>(path: string, init: { method?: string; body?: unknown; signal?: AbortSignal } = {}): Promise<T> {
  const timeout = AbortSignal.timeout(15_000);
  let response: Response;
  try {
    response = await fetch(`/api/v1${path}`, {
      method: init.method,
      headers: init.body === undefined ? undefined : { "Content-Type": "application/json" },
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      signal: init.signal ? AbortSignal.any([init.signal, timeout]) : timeout,
    });
  } catch (error) {
    if (init.signal?.aborted) throw error;
    throw unreachable();
  }
  if (!response.ok) {
    // The API describes its errors as problem details. A server error without them comes from the proxy in front of it.
    if (response.status >= 500 && !response.headers.get("Content-Type")?.includes("application/problem+json")) throw unreachable();
    if (response.status === 403) {
      throw new ApiError(403, "The API refused this request because it came from a different address. Open Nethra at its own address and try again.");
    }
    const problem: Problem | null = await response.json().catch(() => null);
    const fieldErrors = Object.values(problem?.errors ?? {}).flat().join(" ");
    throw new ApiError(
      response.status,
      fieldErrors || problem?.detail || problem?.title || `The API returned error ${response.status}.`,
      Number(response.headers.get("Retry-After")) || null,
    );
  }
  return response.status === 204 ? (undefined as T) : response.json();
}
