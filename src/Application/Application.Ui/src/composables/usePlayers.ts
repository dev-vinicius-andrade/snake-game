import { resolveManagerUrl } from "@/config/env";
import type { AchievementUnlock } from "@/game/achievements";
import { parseLevel } from "@/game/progress";
import { axiosHttp, type AccountHttp } from "./useAccount";

/** A player on the list of all players. */
export interface PlayerSummary {
  /** What the page of the player is opened with. Not an account id. */
  key: string;
  /** 1 for the highest best score; the same score shares a rank. */
  rank: number;
  name: string;
  score: number;
  /** How many achievements the player unlocked. */
  achievements: number;
  /** The level of the player (docs/PROGRESSION.md); left out by a manager that does not tell. */
  level?: number;
  badge?: string;
  badgeId?: string;
}

export interface PlayersPage {
  total: number;
  page: number;
  pageSize: number;
  players: PlayerSummary[];
}

/** Everything anyone may see of a player. */
export interface PlayerDetail extends PlayerSummary {
  /** ISO date the player first played with an account; empty when not told. */
  since: string;
  stats: Record<string, number>;
  unlocked: AchievementUnlock[];
}

export const PLAYERS_PAGE_SIZE = 25;

export interface UsePlayersOptions {
  managerUrl?: string;
  http?: Pick<AccountHttp, "request">;
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
}

function whole(value: unknown): number | null {
  return typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.floor(value) : null;
}

function text(value: unknown): string | null {
  return typeof value === "string" && value.trim() !== "" ? value.trim() : null;
}

/** One player of an answer; null when it has no key, no name or no score. */
export function parsePlayerSummary(raw: unknown): PlayerSummary | null {
  const body = asRecord(raw);
  const key = text(body.key);
  const name = text(body.name);
  const score = whole(body.score);
  if (key === null || name === null || score === null) return null;
  const player: PlayerSummary = { key, rank: Math.max(1, whole(body.rank) ?? 1), name, score, achievements: whole(body.achievements) ?? 0 };
  const level = parseLevel(body.level);
  if (level !== null) player.level = level;
  const badge = text(body.badge);
  const badgeId = text(body.badgeId);
  if (badge !== null) player.badge = badge;
  if (badge !== null && badgeId !== null) player.badgeId = badgeId;
  return player;
}

/** The answer of `GET /players`. Throws when it is not one; a player that makes no sense is left out. */
export function parsePlayersPage(data: unknown): PlayersPage {
  const body = asRecord(data);
  const total = whole(body.total);
  if (total === null || !Array.isArray(body.players)) throw new Error("Invalid players answer");
  const players = body.players.flatMap((raw): PlayerSummary[] => {
    const player = parsePlayerSummary(raw);
    return player ? [player] : [];
  });
  return { total, page: Math.max(1, whole(body.page) ?? 1), pageSize: Math.max(1, whole(body.pageSize) ?? PLAYERS_PAGE_SIZE), players };
}

/** The answer of `GET /players/{key}`. Throws when it is not one. */
export function parsePlayerDetail(data: unknown): PlayerDetail {
  const summary = parsePlayerSummary(data);
  if (!summary) throw new Error("Invalid player answer");
  const body = asRecord(data);
  const stats: Record<string, number> = {};
  Object.entries(asRecord(body.stats)).forEach(([key, value]) => {
    if (typeof value === "number" && Number.isFinite(value)) stats[key] = value;
  });
  const unlocked = (Array.isArray(body.unlocked) ? body.unlocked : []).flatMap((raw): AchievementUnlock[] => {
    const unlock = asRecord(raw);
    return typeof unlock.id === "string" ? [{ id: unlock.id, unlockedAt: typeof unlock.unlockedAt === "string" ? unlock.unlockedAt : "" }] : [];
  });
  return { ...summary, since: typeof body.since === "string" ? body.since : "", stats, unlocked };
}

/** Asks the manager for the players of the game. Reads only: nothing here signs in or changes anything. */
export function usePlayers(options: UsePlayersOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  /** A page of the list, best score first; `search` keeps the players with it in their name. */
  async function list(page: number, search = "", pageSize = PLAYERS_PAGE_SIZE): Promise<PlayersPage> {
    const query = new URLSearchParams({ page: String(Math.max(1, Math.floor(page))), pageSize: String(pageSize) });
    if (search.trim() !== "") query.set("q", search.trim());
    const reply = await http.request({ method: "GET", url: `${base}/players?${query.toString()}` });
    if (reply.status !== 200) throw new Error(`Players answered ${reply.status}`);
    return parsePlayersPage(reply.data);
  }

  /** One player; null when there is none with that key. */
  async function find(key: string): Promise<PlayerDetail | null> {
    const reply = await http.request({ method: "GET", url: `${base}/players/${encodeURIComponent(key)}` });
    if (reply.status === 404) return null;
    if (reply.status !== 200) throw new Error(`Player answered ${reply.status}`);
    return parsePlayerDetail(reply.data);
  }

  return { list, find };
}
