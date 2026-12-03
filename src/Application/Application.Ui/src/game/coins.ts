/** The coins a life gave the account and what it has now (docs/COSMETICS.md). */
export interface CoinsEarned {
  earned: number;
  balance: number;
  /** What `earned` is made of. Left out by a server that does not say. */
  parts?: CoinParts;
}

/**
 * The coins of what the life did, of the achievements it unlocked, of the first life of the day, and of the rule mechanics (docs/RULE_MECHANICS.md;
 * left out when they gave none).
 */
export interface CoinParts {
  life: number;
  achievements: number;
  daily: number;
  rules?: number;
}

export type CoinPart = keyof CoinParts;

const PART_ORDER: readonly CoinPart[] = ["life", "achievements", "daily", "rules"];

const whole = (value: unknown): number => (typeof value === "number" && Number.isFinite(value) && value > 0 ? Math.floor(value) : 0);

/** The parts that gave something, in the order they are shown: so a player sees why a life that did nothing still gave coins. */
export function coinParts(coins: CoinsEarned): Array<{ part: CoinPart; coins: number }> {
  const parts = coins.parts;
  if (!parts) return [];
  return PART_ORDER.filter((part) => (parts[part] ?? 0) > 0).map((part) => ({ part, coins: parts[part] ?? 0 }));
}

/** The hub event `CoinsEarned` ({ earned, balance }); anything that is not coins earned gives null. */
export function parseCoinsEarned(raw: unknown): CoinsEarned | null {
  if (typeof raw !== "object" || raw === null) return null;
  const { earned, balance, life, achievements, daily, rules } = raw as Record<string, unknown>;
  if (typeof earned !== "number" || !Number.isFinite(earned) || earned <= 0) return null;
  const coins: CoinsEarned = { earned: Math.floor(earned), balance: whole(balance) };
  const said = [life, achievements, daily, rules].some((part) => typeof part === "number");
  if (said) {
    coins.parts = { life: whole(life), achievements: whole(achievements), daily: whole(daily) };
    if (whole(rules) > 0) coins.parts.rules = whole(rules);
  }
  return coins;
}
