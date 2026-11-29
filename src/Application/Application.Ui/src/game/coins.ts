/** The coins a life gave the account and what it has now (docs/COSMETICS.md). */
export interface CoinsEarned {
  earned: number;
  balance: number;
}

/** The hub event `CoinsEarned` ({ earned, balance }); anything that is not coins earned gives null. */
export function parseCoinsEarned(raw: unknown): CoinsEarned | null {
  if (typeof raw !== "object" || raw === null) return null;
  const { earned, balance } = raw as Record<string, unknown>;
  if (typeof earned !== "number" || !Number.isFinite(earned) || earned <= 0) return null;
  return { earned: Math.floor(earned), balance: typeof balance === "number" && Number.isFinite(balance) && balance > 0 ? Math.floor(balance) : 0 };
}
