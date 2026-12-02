import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { readStoredAccountToken, type AccountStorage } from "@/composables/useAccount";
import { parseWaitingLife, readKeepKey, type KeepKeyStorage, type WaitingLife } from "@/game/lifeKeeping";

export interface UseWaitingLifeOptions {
  managerUrl?: string;
  /** Where the device token is kept. Defaults to localStorage. */
  storage?: AccountStorage;
  /** Where the device key is kept. Defaults to localStorage. */
  keyStorage?: KeepKeyStorage;
  http?: Pick<typeof axios, "get" | "delete">;
}

/**
 * The life waiting for this player (docs/GAME_DESIGN.md, 5d), for the lobby: who asks is the account of the stored device token, else this device
 * (its key, `X-Keep-Key`). Nothing is shown when there is none or the manager cannot say.
 */
export function useWaitingLife(options: UseWaitingLifeOptions = {}) {
  const managerUrl = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");
  const http = options.http ?? axios;
  const waiting = shallowRef<WaitingLife | null>(null);

  function headers(): Record<string, string> {
    const token = readStoredAccountToken(options.storage);
    if (token) return { Authorization: `Bearer ${token}` };
    const key = readKeepKey(options.keyStorage);
    return key ? { "X-Keep-Key": key } : {};
  }

  async function load() {
    try {
      const response = await http.get(`${managerUrl}/kept-lives/mine`, { headers: headers() });
      waiting.value = response.status === 200 ? parseWaitingLife(response.data) : null;
    } catch {
      waiting.value = null;
    }
  }

  /** "Start fresh": ends the waiting life for good. */
  async function startFresh() {
    try {
      await http.delete(`${managerUrl}/kept-lives/mine`, { headers: headers() });
    } finally {
      waiting.value = null;
    }
  }

  return { waiting, load, startFresh };
}
