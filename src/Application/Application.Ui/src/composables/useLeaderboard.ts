import { resolveManagerUrl } from "@/config/env";
import { axiosHttp, type AccountHttp } from "./useAccount";
import { usePolled, type UsePolledOptions } from "./usePolled";

export interface LeaderboardEntry {
  /** 1 for the highest score; players with the same score have the same rank. */
  rank: number;
  /** The name other players see. */
  name: string;
  score: number;
}

/** How often the lobby asks. The manager gives the same answer for 30 s, and a top score of all time changes rarely. */
export const LEADERBOARD_INTERVAL_MS = 60_000;

export interface UseLeaderboardOptions extends Partial<UsePolledOptions> {
  managerUrl?: string;
  http?: Pick<AccountHttp, "request">;
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
}

/** The answer of `GET /leaderboard`. Throws when it is not one; an entry without a name or a score is left out. */
export function parseLeaderboard(data: unknown): LeaderboardEntry[] {
  const { entries } = asRecord(data);
  if (!Array.isArray(entries)) throw new Error("Invalid leaderboard answer");
  return entries.flatMap((raw, index): LeaderboardEntry[] => {
    const { rank, name, score } = asRecord(raw);
    if (typeof name !== "string" || name.trim() === "" || typeof score !== "number" || !Number.isFinite(score)) return [];
    return [{ rank: typeof rank === "number" && rank >= 1 ? Math.floor(rank) : index + 1, name: name.trim(), score }];
  });
}

/** The highest scores of all time (signed-in players: a guest's score is not kept), kept fresh while the lobby is on screen. */
export function useLeaderboard(options: UseLeaderboardOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  async function ask(): Promise<LeaderboardEntry[]> {
    const reply = await http.request({ method: "GET", url: `${base}/leaderboard` });
    if (reply.status !== 200) throw new Error(`Leaderboard answered ${reply.status}`);
    return parseLeaderboard(reply.data);
  }

  const polled = usePolled(ask, { intervalMs: options.intervalMs ?? LEADERBOARD_INTERVAL_MS, isHidden: options.isHidden, timers: options.timers });
  return { status: polled.status, entries: polled.data, load: polled.load, start: polled.start, stop: polled.stop };
}
