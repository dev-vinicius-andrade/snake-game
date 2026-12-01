import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { PAGE_SIZE, mergeHistory, parseMcpPayload, type McpHistory, type McpPayload } from "@/game/mcpTab";
import { adminHeaders, isRejected } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";

/** A failure carries the HTTP status in `status`. */
export interface McpHttp {
  get(url: string, credential: string): Promise<unknown>;
}

export type McpTabStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

const axiosHttp: McpHttp = {
  async get(url, credential) {
    try {
      return (await axios.get<unknown>(url, { headers: adminHeaders(credential) })).data;
    } catch (failure) {
      throw Object.assign(new Error("Request failed"), { status: axios.isAxiosError(failure) ? failure.response?.status : undefined });
    }
  },
};

export interface UseAdminMcpOptions {
  managerUrl?: string;
  http?: McpHttp;
  /** Where the admin key is kept; the one the admin page signed in with. */
  storage?: KeyStorage | null;
}

function defaultStorage(): KeyStorage | null {
  try {
    return typeof sessionStorage === "undefined" ? null : sessionStorage;
  } catch {
    return null;
  }
}

/**
 * The MCP tab (docs/MCP.md): what the MCP server offers and has done, read only. One call gives the status, the address, the tools, the guarantees
 * and the newest changes; "load more" asks for the next page of the history.
 */
export function useAdminMcp(options: UseAdminMcpOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/mcp`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<McpTabStatus>("idle");
  /** `unavailable` (the manager did not answer), `unexpected` (it answered with something else) or `invalidKey`. */
  const error = shallowRef<string | null>(null);
  const data = shallowRef<McpPayload | null>(null);
  const loadingMore = shallowRef(false);

  function key(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  /** Notes why a call failed. True when the credential was refused. */
  function failWith(failure: unknown): boolean {
    if (isRejected((failure as { status?: number }).status)) {
      status.value = "signedOut";
      error.value = "invalidKey";
      return true;
    }
    error.value = "unavailable";
    return false;
  }

  /** Reads everything, with the newest page of the history. Also what "refresh" does. */
  async function load(): Promise<void> {
    const credential = key();
    if (!credential) return;
    status.value = "loading";
    error.value = null;
    try {
      const parsed = parseMcpPayload(await http.get(`${base}?skip=0&take=${PAGE_SIZE}`, credential));
      if (!parsed) {
        status.value = "error";
        error.value = "unexpected";
        return;
      }
      data.value = parsed;
      status.value = "ready";
    } catch (failure) {
      if (!failWith(failure)) status.value = "error";
    }
  }

  /** Adds the next page of the history after the ones shown. */
  async function loadMore(): Promise<void> {
    const credential = key();
    const current = data.value;
    if (!credential || !current || loadingMore.value) return;
    loadingMore.value = true;
    error.value = null;
    try {
      const parsed = parseMcpPayload(await http.get(`${base}?skip=${current.history.items.length}&take=${PAGE_SIZE}`, credential));
      if (!parsed) {
        error.value = "unexpected";
        return;
      }
      const history: McpHistory = mergeHistory(current.history, parsed.history);
      data.value = { ...current, history };
    } catch (failure) {
      failWith(failure);
    } finally {
      loadingMore.value = false;
    }
  }

  return { status, error, data, loadingMore, load, loadMore };
}
