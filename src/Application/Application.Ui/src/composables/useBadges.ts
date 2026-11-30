import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import type { BadgeCatalog, BadgeEntry } from "@/game/badges";
import { axiosHttp, clearStoredAccountToken, readStoredAccountToken, tokenRejected, type AccountCall, type AccountHttp, type AccountStorage } from "./useAccount";
import { parseDefinitions } from "./useProfile";

export type BadgesStatus = "idle" | "loading" | "ready" | "error";

export interface UseBadgesOptions {
  managerUrl?: string;
  http?: Pick<AccountHttp, "request">;
  storage?: AccountStorage;
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Record<string, unknown>) : {};
}

function count(value: unknown): number {
  return typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.floor(value) : 0;
}

/** The answer of `GET /badges`. Throws when it is not one; a badge that makes no sense is left out. */
export function parseBadgeCatalog(data: unknown): BadgeCatalog {
  const body = asRecord(data);
  if (!Array.isArray(body.badges)) throw new Error("Invalid badges answer");
  const badges = body.badges.flatMap((raw): BadgeEntry[] => {
    const [definition] = parseDefinitions([raw]);
    if (!definition) return [];
    const { holders, unlockedAt } = asRecord(raw);
    return [{ ...definition, holders: count(holders), unlockedAt: typeof unlockedAt === "string" && unlockedAt !== "" ? unlockedAt : null }];
  });
  return { players: count(body.players), signedIn: body.signedIn === true, worn: typeof body.worn === "string" && body.worn !== "" ? body.worn : null, badges };
}

/**
 * Every badge of the game with how many players hold each, and what the signed-in player holds. A guest gets the same list with
 * nothing held. Reads only.
 */
export function useBadges(options: UseBadgesOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  const status = shallowRef<BadgesStatus>("idle");
  const catalog = shallowRef<BadgeCatalog | null>(null);

  /** Never rejects: `status` tells what happened. What was loaded before stays on screen while it asks again. */
  async function load(): Promise<void> {
    if (!catalog.value) status.value = "loading";
    try {
      const token = readStoredAccountToken(options.storage);
      const call: AccountCall = { method: "GET", url: `${base}/badges` };
      if (token) call.token = token;
      const reply = await http.request(call);
      if (reply.status !== 200) throw new Error(`Badges answered ${reply.status}`);
      const answer = parseBadgeCatalog(reply.data);
      // The manager answers a token it does not know as it answers a guest: the session ended, as the profile would say.
      if (token && !answer.signedIn) {
        clearStoredAccountToken(options.storage);
        tokenRejected.value = true;
      }
      catalog.value = answer;
      status.value = "ready";
    } catch {
      catalog.value = null;
      status.value = "error";
    }
  }

  return { status, catalog, load };
}
