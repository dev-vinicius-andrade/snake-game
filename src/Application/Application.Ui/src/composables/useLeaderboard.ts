import { computed } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { parseLevel } from "@/game/progress";
import { axiosHttp, type AccountHttp } from "./useAccount";
import { usePolled, type UsePolledOptions } from "./usePolled";

export interface LeaderboardEntry {
  /** 1 for the highest score; players with the same score have the same rank. */
  rank: number;
  /** The name other players see. */
  name: string;
  score: number;
  /** The icon of the badge of the player (an achievement of its account); left out without one. */
  badge?: string;
  /** The id of the achievement the badge is, which its name is looked up by. */
  badgeId?: string;
  /** The key the page of the player is opened with; left out for a snake that played without an account. */
  player?: string;
  /** The level of the player (docs/PROGRESSION.md); left out for a snake that played without an account. */
  level?: number;
}

/** The two rankings of the lobby, ten places each at most. */
export interface Leaderboards {
  allTime: LeaderboardEntry[];
  /** The best of today (the day turns at 00:00 UTC). */
  today: LeaderboardEntry[];
}

/** How often the lobby asks. The manager gives the same answer for 30 s, and a top score changes rarely. */
export const LEADERBOARD_INTERVAL_MS = 60_000;

export interface UseLeaderboardOptions extends Partial<UsePolledOptions> {
  managerUrl?: string;
  http?: Pick<AccountHttp, "request">;
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
}

function parseEntries(entries: unknown[]): LeaderboardEntry[] {
  return entries.flatMap((raw, index): LeaderboardEntry[] => {
    const { rank, name, score, badge, badgeId, player, level } = asRecord(raw);
    if (typeof name !== "string" || name.trim() === "" || typeof score !== "number" || !Number.isFinite(score)) return [];
    const entry: LeaderboardEntry = { rank: typeof rank === "number" && rank >= 1 ? Math.floor(rank) : index + 1, name: name.trim(), score };
    if (typeof badge === "string" && badge.trim() !== "") entry.badge = badge.trim();
    if (entry.badge && typeof badgeId === "string" && badgeId.trim() !== "") entry.badgeId = badgeId.trim();
    if (typeof player === "string" && player.trim() !== "") entry.player = player.trim();
    const parsedLevel = parseLevel(level);
    if (parsedLevel !== null) entry.level = parsedLevel;
    return [entry];
  });
}

/** The ranking of all time in the answer of `GET /leaderboard`. Throws when it is not one; an entry without a name or a score is left out. */
export function parseLeaderboard(data: unknown): LeaderboardEntry[] {
  const { entries } = asRecord(data);
  if (!Array.isArray(entries)) throw new Error("Invalid leaderboard answer");
  return parseEntries(entries);
}

/** Both rankings of the answer of `GET /leaderboard`. A manager that does not tell of today has nobody today. */
export function parseLeaderboards(data: unknown): Leaderboards {
  const { today } = asRecord(data);
  return { allTime: parseLeaderboard(data), today: Array.isArray(today) ? parseEntries(today) : [] };
}

/** The highest scores of all time (`entries`) and of today (`today`), kept fresh while the lobby is on screen. */
export function useLeaderboard(options: UseLeaderboardOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  async function ask(): Promise<Leaderboards> {
    const reply = await http.request({ method: "GET", url: `${base}/leaderboard` });
    if (reply.status !== 200) throw new Error(`Leaderboard answered ${reply.status}`);
    return parseLeaderboards(reply.data);
  }

  const polled = usePolled(ask, { intervalMs: options.intervalMs ?? LEADERBOARD_INTERVAL_MS, isHidden: options.isHidden, timers: options.timers });
  const entries = computed(() => polled.data.value?.allTime ?? null);
  const today = computed(() => polled.data.value?.today ?? null);
  return { status: polled.status, entries, today, load: polled.load, start: polled.start, stop: polled.stop };
}
