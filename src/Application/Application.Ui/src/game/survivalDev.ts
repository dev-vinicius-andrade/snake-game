import type { GameSnapshot } from "@/types/game";

/**
 * The way into survival (docs/SURVIVAL_MODE.md) while it is being built: not on the lobby yet. Opening the site with `?survival` makes
 * **Create private room** offer it (switched on), for the rest of the tab, since going from page to page drops the query: it is read at
 * startup (main.ts). `?survival=off` takes it away again.
 */
const STORAGE_KEY = "snake.survival";

type FlagStorage = Pick<Storage, "getItem" | "setItem" | "removeItem">;

/** What the address asks for: true with `?survival`, false with `?survival=off`, nothing without it. */
export function survivalFlagOf(search: string): boolean | undefined {
  const params = new URLSearchParams(search);
  if (!params.has("survival")) return undefined;
  return params.get("survival") !== "off";
}

/** Whether this tab offers survival: what the address asks for, kept for the tab; what the tab kept when the address says nothing. */
export function resolveSurvivalFlag(search: string, storage: FlagStorage | null): boolean {
  const asked = survivalFlagOf(search);
  try {
    if (asked === undefined) return storage?.getItem(STORAGE_KEY) === "on";
    if (asked) storage?.setItem(STORAGE_KEY, "on");
    else storage?.removeItem(STORAGE_KEY);
  } catch {
    // Without storage the flag lasts as long as the address has it.
  }
  return asked === true;
}

/** Whether this page offers survival, from its address and what the tab remembers. */
export function survivalOffered(): boolean {
  if (typeof window === "undefined") return false;
  let storage: FlagStorage | null = null;
  try {
    storage = window.sessionStorage;
  } catch {
    storage = null;
  }
  return resolveSurvivalFlag(window.location.search, storage);
}

/**
 * The choices of a new room made a survival room: `mode: survival`, and never bots, which a survival room refuses anyway. The other
 * choices are kept.
 */
export function withSurvivalMode(choices: Record<string, string> | undefined): Record<string, string> {
  const kept = Object.fromEntries(Object.entries(choices ?? {}).filter(([key]) => key !== "bots" && key !== "botDifficulty"));
  return { ...kept, mode: "survival" };
}

/** How many enemies of the swarm the player knows of, or null in a room that has none (any room but a survival one). */
export function enemyCountOf(snapshot: GameSnapshot | null | undefined): number | null {
  return snapshot?.enemies ? snapshot.enemies.count : null;
}
