import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { errorCodeOf, parseCreated, parseKeyList, type McpKeyEntry, type McpKeyLevel, type McpKeyList } from "@/game/mcpKeys";
import { adminHeaders } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";

/** A failure carries the HTTP status in `status` and the manager's error code in `code`. Never the request or the answer. */
export interface McpKeysHttp {
  get(url: string, credential: string): Promise<unknown>;
  post(url: string, body: unknown, credential: string): Promise<unknown>;
  delete(url: string, credential: string): Promise<void>;
}

export type McpKeysStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

/** Only the status and the error code of a failure are kept: an axios error holds the request and the answer, and the answer to a create holds the key. */
function failure(error: unknown): Error {
  const response = axios.isAxiosError(error) ? error.response : undefined;
  const data = response?.data as { error?: unknown } | undefined;
  return Object.assign(new Error("Request failed"), { status: response?.status, code: typeof data?.error === "string" ? data.error : undefined });
}

const axiosHttp: McpKeysHttp = {
  async get(url, credential) {
    try {
      return (await axios.get<unknown>(url, { headers: adminHeaders(credential) })).data;
    } catch (error) {
      throw failure(error);
    }
  },
  async post(url, body, credential) {
    try {
      return (await axios.post<unknown>(url, body, { headers: adminHeaders(credential) })).data;
    } catch (error) {
      throw failure(error);
    }
  },
  async delete(url, credential) {
    try {
      await axios.delete(url, { headers: adminHeaders(credential) });
    } catch (error) {
      throw failure(error);
    }
  },
};

export interface UseAdminMcpKeysOptions {
  managerUrl?: string;
  http?: McpKeysHttp;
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

export interface NewKeyRequest {
  label: string;
  level: McpKeyLevel;
  expiry: string;
}

/**
 * The keys of the MCP server on the MCP tab (docs/MCP.md): the list for any administrator, and making and revoking for the owner (the site admin key). A key just
 * made is held in `revealed` only until `forget` (the dialog that shows it calls it when it closes): it is never written to storage, the URL or the console.
 */
export function useAdminMcpKeys(options: UseAdminMcpKeysOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/mcp/keys`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<McpKeysStatus>("idle");
  /** A message key of `adminMcp.keys.errors`: `ownerOnly`, `labelTaken`, `tooManyKeys`, `unavailable`, `invalidKey`... */
  const error = shallowRef<string | null>(null);
  const list = shallowRef<McpKeyList | null>(null);
  const busy = shallowRef(false);
  /** The key just made, to show once. Dropped by `forget`. */
  const revealed = shallowRef<{ key: string; entry: McpKeyEntry } | null>(null);

  function credential(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  /**
   * Notes why a call failed. True when the credential was refused: 401, or 403 on the list; a 403 on a write is the owner-only rule, said as such.
   */
  function failWith(failed: unknown, writing: boolean): boolean {
    const { status: code, code: reason } = failed as { status?: number; code?: unknown };
    if (code === 401 || (code === 403 && !writing)) {
      status.value = "signedOut";
      error.value = "invalidKey";
      return true;
    }
    error.value = code === undefined ? "unavailable" : errorCodeOf(reason);
    return false;
  }

  async function load(): Promise<void> {
    const key = credential();
    if (!key) return;
    status.value = "loading";
    error.value = null;
    try {
      const parsed = parseKeyList(await http.get(base, key));
      if (!parsed) {
        status.value = "error";
        error.value = "unexpected";
        return;
      }
      list.value = parsed;
      status.value = "ready";
    } catch (failed) {
      if (!failWith(failed, false)) status.value = "error";
    }
  }

  /** Makes a key. True when it was made: the key is then in `revealed`, and the list is read again. */
  async function create(request: NewKeyRequest): Promise<boolean> {
    const key = credential();
    if (!key || busy.value) return false;
    busy.value = true;
    error.value = null;
    try {
      const made = parseCreated(await http.post(base, { label: request.label, level: request.level, expiry: request.expiry }, key));
      if (!made) {
        error.value = "unexpected";
        return false;
      }
      revealed.value = made;
      await load();
      return true;
    } catch (failed) {
      failWith(failed, true);
      return false;
    } finally {
      busy.value = false;
    }
  }

  /** Revokes a key made on the page. True when it was revoked; the list is read again. */
  async function revoke(id: string): Promise<boolean> {
    const key = credential();
    if (!key || busy.value) return false;
    busy.value = true;
    error.value = null;
    try {
      await http.delete(`${base}/${encodeURIComponent(id)}`, key);
      await load();
      return true;
    } catch (failed) {
      failWith(failed, true);
      return false;
    } finally {
      busy.value = false;
    }
  }

  /** Drops the key just made from memory: it cannot be shown again. */
  function forget() {
    revealed.value = null;
  }

  function clearError() {
    error.value = null;
  }

  return { status, error, list, busy, revealed, load, create, revoke, forget, clearError };
}
