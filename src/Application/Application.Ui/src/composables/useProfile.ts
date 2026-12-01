import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { parseTier, type AchievementCondition, type AchievementDefinition, type AchievementUnlock } from "@/game/achievements";
import { parseStanding, type Standing } from "@/game/progress";
import {
  axiosHttp,
  clearStoredAccountToken,
  readStoredAccountToken,
  tokenRejected,
  type AccountHttp,
  type AccountStorage,
} from "./useAccount";

export type ProfileStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

export interface ProfileAccount {
  id: string;
  username: string;
  tag: number;
  display: string;
  createdAt: string;
}

export interface Profile {
  account: ProfileAccount;
  stats: Record<string, number>;
  achievements: AchievementUnlock[];
  /** The level of the account and how far it is into it (docs/PROGRESSION.md); null from a manager that does not tell. */
  progress: Standing | null;
}

export interface UseProfileOptions {
  managerUrl?: string;
  http?: AccountHttp;
  storage?: AccountStorage;
}

/** The achievement list is the same for everybody and rarely changes: kept for the life of the page, per manager. */
const definitionsCache = new Map<string, Promise<AchievementDefinition[]>>();

export function clearAchievementDefinitionsCache() {
  definitionsCache.clear();
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
}

/** The texts of an achievement by language; a language without a name is left out, and nothing at all gives none. */
function parseTexts(raw: unknown): AchievementDefinition["texts"] {
  const entries = Object.entries(asRecord(raw)).flatMap(([locale, value]) => {
    const { name, description } = asRecord(value);
    return typeof name === "string" && name.trim() !== "" ? [[locale, { name, description: typeof description === "string" ? description : "" }] as const] : [];
  });
  return entries.length > 0 ? Object.fromEntries(entries) : undefined;
}

/** The conditions of an achievement as the manager says them; what makes no sense is left out, and none are left when it says none. */
function parseConditions(raw: unknown): AchievementCondition[] {
  if (!Array.isArray(raw)) return [];
  return raw.flatMap((item) => {
    const { stat, threshold } = asRecord(item);
    return typeof stat === "string" && stat !== "" && typeof threshold === "number" && Number.isFinite(threshold) ? [{ stat, threshold }] : [];
  });
}

export function parseDefinitions(data: unknown): AchievementDefinition[] {
  if (!Array.isArray(data)) throw new Error("Invalid achievements answer");
  return data.flatMap((raw) => {
    const { id, icon, stat, threshold, texts, tier, title, scope, conditions } = asRecord(raw);
    if (typeof id !== "string" || typeof stat !== "string" || typeof threshold !== "number") return [];
    const definition: AchievementDefinition = { id, icon: typeof icon === "string" ? icon : "", stat, threshold, texts: parseTexts(texts) };
    // Left out when the manager does not say them, so an older manager reads as before.
    const known = parseTier(tier);
    if (known) definition.tier = known;
    if (title === true) definition.title = true;
    if (scope === "oneLife") definition.scope = "oneLife";
    const asked = parseConditions(conditions);
    if (asked.length > 0) definition.conditions = asked;
    return [definition];
  });
}

export function parseProfile(data: unknown): Profile {
  const body = asRecord(data);
  const account = asRecord(body.account);
  const { id, username, tag, display, createdAt } = account;
  if (typeof id !== "string" || typeof username !== "string" || typeof tag !== "number" || typeof display !== "string") {
    throw new Error("Invalid profile answer");
  }
  const stats: Record<string, number> = {};
  Object.entries(asRecord(body.stats)).forEach(([key, value]) => {
    if (typeof value === "number" && Number.isFinite(value)) stats[key] = value;
  });
  const achievements = (Array.isArray(body.achievements) ? body.achievements : []).flatMap((raw) => {
    const unlock = asRecord(raw);
    return typeof unlock.id === "string" ? [{ id: unlock.id, unlockedAt: typeof unlock.unlockedAt === "string" ? unlock.unlockedAt : "" }] : [];
  });
  return { account: { id, username, tag, display, createdAt: typeof createdAt === "string" ? createdAt : "" }, stats, achievements, progress: parseStanding(body.progress) };
}

/** The signed-in player's stats and unlocked achievements, and the list of every achievement. A 401 means signed out. */
export function useProfile(options: UseProfileOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  const status = shallowRef<ProfileStatus>("idle");
  const profile = shallowRef<Profile | null>(null);
  const definitions = shallowRef<AchievementDefinition[]>([]);

  async function loadDefinitions(): Promise<AchievementDefinition[]> {
    let pending = definitionsCache.get(base);
    if (!pending) {
      pending = http.request({ method: "GET", url: `${base}/achievements` }).then((reply) => {
        if (reply.status !== 200) throw new Error("Could not load achievements");
        return parseDefinitions(reply.data);
      });
      definitionsCache.set(base, pending);
      pending.catch(() => definitionsCache.delete(base)); // A failure is not kept: the next call tries again.
    }
    definitions.value = await pending;
    return definitions.value;
  }

  async function loadProfile(): Promise<void> {
    const token = readStoredAccountToken(options.storage);
    if (!token) {
      profile.value = null;
      status.value = "signedOut";
      return;
    }
    const reply = await http.request({ method: "GET", url: `${base}/accounts/me/profile`, token });
    if (reply.status === 401) {
      clearStoredAccountToken(options.storage);
      tokenRejected.value = true;
      profile.value = null;
      status.value = "signedOut";
      return;
    }
    if (reply.status !== 200) throw new Error("Could not load the profile");
    profile.value = parseProfile(reply.data);
    status.value = "ready";
  }

  /** Loads the profile and the definitions together. Never rejects: `status` tells what happened. */
  async function load(): Promise<void> {
    status.value = "loading";
    try {
      await Promise.all([loadProfile(), loadDefinitions()]);
    } catch {
      status.value = "error";
    }
  }

  return { status, profile, definitions, load, loadDefinitions };
}
