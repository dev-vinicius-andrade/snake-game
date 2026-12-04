/**
 * A stand-in for axios, for specs of components whose composables call the manager with axios and take no `http` option from them
 * (the component calls the composable with no options). Each route answers by method and path; what was asked is kept in `calls`.
 *
 *   vi.mock("axios", () => import("@/test/fakeAxios").then((module) => module.axiosModule));
 *   import { fakeAxios, httpFailure } from "@/test/fakeAxios";
 *
 *   beforeEach(() => fakeAxios.reset());
 *   fakeAxios.on("GET", "/admin/gameplay/schema", () => schema);
 *   fakeAxios.on("PATCH", "/admin/gameplay/settings", () => { throw httpFailure(409, { error: "revisionChanged" }); });
 *   expect(fakeAxios.callsTo("PATCH", "/admin/gameplay/settings")[0].body).toEqual(...);
 *
 * A route answers with what its handler returns (as `data`, status 200), or fails as axios does with what it throws through
 * `httpFailure`. A request no route answers fails with 404.
 */
export type HttpMethod = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

export interface FakeRequest {
  method: HttpMethod;
  url: string;
  /** The path of the url, without the query. */
  path: string;
  body: unknown;
  headers: Record<string, string>;
}

type Handler = (request: FakeRequest) => unknown;

interface AxiosLikeError extends Error {
  isAxiosError: true;
  response: { status: number; data: unknown };
}

/** A failed answer of the server, as axios rejects with it. */
export function httpFailure(status: number, data: unknown = null): AxiosLikeError {
  return Object.assign(new Error(`Request failed with status code ${status}`), { isAxiosError: true as const, response: { status, data } });
}

const routes = new Map<string, Handler>();
const calls: FakeRequest[] = [];

const pathOf = (url: string) => new URL(url, "http://localhost").pathname;

async function send(method: HttpMethod, url: string, body: unknown, config?: { headers?: Record<string, string> }) {
  const request: FakeRequest = { method, url, path: pathOf(url), body, headers: { ...(config?.headers ?? {}) } };
  calls.push(request);
  const handler = routes.get(`${method} ${request.path}`);
  if (!handler) throw httpFailure(404);
  return { status: 200, data: await handler(request) };
}

export const fakeAxios = {
  calls,
  /** Answers requests of this method to this path (no query). Replaces a route of the same method and path. */
  on(method: HttpMethod, path: string, handler: Handler) {
    routes.set(`${method} ${path}`, handler);
  },
  /** The requests sent to this method and path, oldest first. */
  callsTo(method: HttpMethod, path: string): FakeRequest[] {
    return calls.filter((request) => request.method === method && request.path === path);
  },
  /** Drops every route and every request kept. */
  reset() {
    routes.clear();
    calls.splice(0);
  },
};

const instance = {
  get: (url: string, config?: { headers?: Record<string, string> }) => send("GET", url, undefined, config),
  delete: (url: string, config?: { headers?: Record<string, string> }) => send("DELETE", url, undefined, config),
  post: (url: string, body?: unknown, config?: { headers?: Record<string, string> }) => send("POST", url, body, config),
  put: (url: string, body?: unknown, config?: { headers?: Record<string, string> }) => send("PUT", url, body, config),
  patch: (url: string, body?: unknown, config?: { headers?: Record<string, string> }) => send("PATCH", url, body, config),
  request: (config: { method?: string; url: string; data?: unknown; headers?: Record<string, string> }) =>
    send((config.method ?? "GET").toUpperCase() as HttpMethod, config.url, config.data, config),
  isAxiosError: (value: unknown): value is AxiosLikeError => (value as AxiosLikeError | null)?.isAxiosError === true,
};

/** What `vi.mock("axios", ...)` gives the code under test in place of the axios module. */
export const axiosModule = { default: instance, ...instance };
