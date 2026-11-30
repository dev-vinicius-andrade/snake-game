/**
 * Where an account stands (docs/PROGRESSION.md): all the experience it ever earned, its level, how far it is into the level and what the
 * level takes. At the highest level `intoLevel` and `forNext` are both 0: there is no next.
 */
export interface Standing {
  total: number;
  level: number;
  intoLevel: number;
  forNext: number;
}

/** The experience a life gave the account, where it now stands, and whether the life took it to a new level. */
export interface XpEarned extends Standing {
  earned: number;
  leveledUp: boolean;
}

function whole(value: unknown): number | null {
  return typeof value === "number" && Number.isFinite(value) && value >= 0 ? Math.floor(value) : null;
}

/** A level as an answer gives it: a whole number from 1; anything else gives null. */
export function parseLevel(raw: unknown): number | null {
  const level = whole(raw);
  return level !== null && level >= 1 ? level : null;
}

/** A standing ({ total, level, intoLevel, forNext }); anything without a level gives null. */
export function parseStanding(raw: unknown): Standing | null {
  if (typeof raw !== "object" || raw === null) return null;
  const { total, level, intoLevel, forNext } = raw as Record<string, unknown>;
  const parsed = parseLevel(level);
  if (parsed === null) return null;
  return { total: whole(total) ?? 0, level: parsed, intoLevel: whole(intoLevel) ?? 0, forNext: whole(forNext) ?? 0 };
}

/** The hub event `XpEarned`; anything that is not experience earned gives null. */
export function parseXpEarned(raw: unknown): XpEarned | null {
  const standing = parseStanding(raw);
  if (standing === null) return null;
  const { earned, leveledUp } = raw as Record<string, unknown>;
  const gained = whole(earned);
  if (gained === null || gained === 0) return null;
  return { ...standing, earned: gained, leveledUp: leveledUp === true };
}

/** How far into its level a standing is, 0 to 100. At the highest level the bar is full. */
export function levelPercent(standing: Standing): number {
  if (standing.forNext <= 0) return 100;
  return Math.min(100, Math.max(0, Math.round((standing.intoLevel / standing.forNext) * 100)));
}
