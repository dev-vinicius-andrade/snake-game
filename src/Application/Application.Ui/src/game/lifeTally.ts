/**
 * The tally of the life being played, for the HUD: what the own snake has done since it was born. The server counts it and tells it in
 * the snapshot of the player it is about (`me`, docs/GAME_DESIGN.md); the client only shows it. It starts again with every life.
 */
export type TallyKind = "kills" | "turrets" | "vaults" | "prizes" | "bounties";

export type LifeTally = Record<TallyKind, number>;

/** The order the counters are shown in. */
export const TALLY_ORDER: readonly TallyKind[] = ["kills", "turrets", "vaults", "prizes", "bounties"];

/** The short keys of the wire, for each count. */
const WIRE_KEYS: Record<TallyKind, string> = { kills: "k", turrets: "t", vaults: "v", prizes: "p", bounties: "b" };

/** The icon of each (the sets the game ships, see gameIconNames.json) and the text that says what it counts, `{count}` being the number. */
const LOOKS: Record<TallyKind, { icon: string; labelKey: string }> = {
  kills: { icon: "game-icons:death-skull", labelKey: "game.tally.kills" },
  turrets: { icon: "game-icons:turret", labelKey: "game.tally.turrets" },
  vaults: { icon: "game-icons:open-treasure-chest", labelKey: "game.tally.vaults" },
  prizes: { icon: "game-icons:trophy", labelKey: "game.tally.prizes" },
  bounties: { icon: "game-icons:wanted-reward", labelKey: "game.tally.bounties" },
};

export interface TallyCounter {
  kind: TallyKind;
  count: number;
  icon: string;
  /** The key of the text for a screen reader and a tooltip; it takes `{count}`. */
  labelKey: string;
}

/** A count the server may have sent: a whole number from 1 up; anything else is nothing. */
const countOf = (value: unknown): number => (typeof value === "number" && Number.isFinite(value) && value >= 1 ? Math.floor(value) : 0);

/** `me` of a snapshot as the client keeps it; undefined while there is none or all of it is zero, so a snapshot without one has no key for it. */
export function parseTally(raw: unknown): LifeTally | undefined {
  if (typeof raw !== "object" || raw === null || Array.isArray(raw)) return undefined;
  const sent = raw as Record<string, unknown>;
  const tally = {} as LifeTally;
  let any = false;
  for (const kind of TALLY_ORDER) {
    tally[kind] = countOf(sent[WIRE_KEYS[kind]]);
    if (tally[kind] > 0) any = true;
  }
  return any ? tally : undefined;
}

/** The counters to show, in order: only those above zero, so a new life has a clean HUD. */
export function tallyCounters(tally: Readonly<Partial<LifeTally>> | null | undefined): TallyCounter[] {
  if (!tally) return [];
  return TALLY_ORDER.flatMap((kind) => {
    const count = countOf(tally[kind]);
    return count > 0 ? [{ kind, count, ...LOOKS[kind] }] : [];
  });
}

/** Tells one tally from another, so the HUD is handed a new one only when a number changed. */
export const tallyKey = (tally: Readonly<Partial<LifeTally>> | null | undefined): string => TALLY_ORDER.map((kind) => countOf(tally?.[kind])).join(",");
