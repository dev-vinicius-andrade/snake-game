import { resolveManagerUrl } from "@/config/env";
import { axiosHttp, type AccountHttp } from "./useAccount";
import { usePolled, type UsePolledOptions } from "./usePolled";

/** A public room as the lobby shows it. There is nothing in it to join with: no id, no code. */
export interface OpenRoom {
  /** Null for a room nobody named. */
  name: string | null;
  players: number;
  maxPlayers: number;
}

export interface RoomsSummary {
  /** Open rooms, private ones included, and the made-up ones the manager adds (docs/ROOMS.md). */
  rooms: number;
  /** Snakes playing in them, people and bots alike, private rooms included. */
  players: number;
  /** The public rooms, fullest first. Private rooms are never in it. */
  list: OpenRoom[];
}

/** How often the lobby asks. The game servers tell the manager every 5 s, so asking more often shows nothing new. */
export const ROOMS_SUMMARY_INTERVAL_MS = 10_000;

export interface UseRoomsSummaryOptions extends Partial<UsePolledOptions> {
  managerUrl?: string;
  http?: Pick<AccountHttp, "request">;
}

function asRecord(value: unknown): Record<string, unknown> {
  return typeof value === "object" && value !== null ? (value as Record<string, unknown>) : {};
}

function count(value: unknown): number | null {
  return typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.floor(value) : null;
}

/** The answer of `GET /rooms/summary`. Throws when it is not one; a room that makes no sense is left out. */
export function parseRoomsSummary(data: unknown): RoomsSummary {
  const body = asRecord(data);
  const rooms = count(body.rooms);
  const players = count(body.players);
  if (rooms === null || players === null) throw new Error("Invalid rooms summary answer");
  const list = (Array.isArray(body.list) ? body.list : []).flatMap((raw): OpenRoom[] => {
    // Not called `room`: the auto-import plugin would mistake it for the default export of types/room.
    const open = asRecord(raw);
    const inside = count(open.players);
    if (inside === null) return [];
    const name = typeof open.name === "string" && open.name.trim() !== "" ? open.name.trim() : null;
    return [{ name, players: inside, maxPlayers: count(open.maxPlayers) ?? 0 }];
  });
  return { rooms, players, list };
}

/** How many rooms are open and how many people play, kept fresh while the lobby is on screen. Only shows: nothing here joins a room. */
export function useRoomsSummary(options: UseRoomsSummaryOptions = {}) {
  const http = options.http ?? axiosHttp;
  const base = (options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "");

  async function ask(): Promise<RoomsSummary> {
    const reply = await http.request({ method: "GET", url: `${base}/rooms/summary` });
    if (reply.status !== 200) throw new Error(`Rooms summary answered ${reply.status}`);
    return parseRoomsSummary(reply.data);
  }

  const polled = usePolled(ask, { intervalMs: options.intervalMs ?? ROOMS_SUMMARY_INTERVAL_MS, isHidden: options.isHidden, timers: options.timers });
  return { status: polled.status, summary: polled.data, load: polled.load, start: polled.start, stop: polled.stop };
}
