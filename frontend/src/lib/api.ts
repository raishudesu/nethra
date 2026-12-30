export const API_URL = (process.env.NEXT_PUBLIC_API_URL || "http://localhost:5080").replace(/\/+$/, "");

export class ApiError extends Error {
  /** HTTP status, or 0 when the API did not answer. */
  readonly status: number;

  constructor(status: number, message: string) {
    super(message);
    this.status = status;
  }
}

type Problem = { title?: string; detail?: string; errors?: Record<string, string[]> };

export async function api<T>(path: string, init: { method?: string; body?: unknown; signal?: AbortSignal } = {}): Promise<T> {
  const timeout = AbortSignal.timeout(15_000);
  let response: Response;
  try {
    response = await fetch(`${API_URL}/api/v1${path}`, {
      method: init.method,
      headers: init.body === undefined ? undefined : { "Content-Type": "application/json" },
      body: init.body === undefined ? undefined : JSON.stringify(init.body),
      signal: init.signal ? AbortSignal.any([init.signal, timeout]) : timeout,
    });
  } catch (error) {
    if (init.signal?.aborted) throw error;
    throw new ApiError(0, `Cannot reach the Nethra API at ${API_URL}.`);
  }
  if (!response.ok) {
    const problem: Problem | null = await response.json().catch(() => null);
    const fieldErrors = Object.values(problem?.errors ?? {}).flat().join(" ");
    throw new ApiError(
      response.status,
      fieldErrors || problem?.detail || problem?.title || `The API returned error ${response.status}.`,
    );
  }
  return response.json();
}
