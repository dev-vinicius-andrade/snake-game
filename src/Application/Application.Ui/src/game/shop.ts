import { ACHIEVEMENT_TEXTS } from "@/game/achievementTexts";
import { COSMETIC_KINDS, type Cosmetic, type CosmeticKind } from "@/render/cosmetics";

/** The name of the achievement that gives a cosmetic, in the language asked, else in English, else its id (one an administrator made). */
export function unlockName(achievementId: string, locale: string): string {
  const texts = ACHIEVEMENT_TEXTS as Record<string, Record<string, { name: string }>>;
  return texts[locale]?.[achievementId]?.name ?? texts.en[achievementId]?.name ?? achievementId;
}

/** What the shop shows of one cosmetic for the player looking at it. */
export interface ShopEntry {
  cosmetic: Cosmetic;
  owned: boolean;
  equipped: boolean;
  /** Whole hours until it leaves the shop, 1 at least, for one that is there for a while only. Left out for one that stays. */
  hoursLeft?: number;
}

/** A shelf of the shop: one per kind, and before them the one of what was made for these days. */
export type ShelfKind = CosmeticKind | "drops";

interface Has {
  owned: readonly string[];
  equipped: Partial<Record<CosmeticKind, string>>;
}

const HOUR_MS = 3_600_000;

/** Whether a cosmetic is in the shop for a while only and that while is not over. */
const isDrop = (cosmetic: Cosmetic, nowMs: number) => cosmetic.until !== undefined && cosmetic.until > nowMs;

/**
 * The shop by shelf, in the order the manager lists it: every cosmetic with whether the player has it and wears it. First what is in
 * the shop for a while only (the drops and the unique one of these days), then a shelf per kind. A cosmetic whose time is over is
 * only shown to who owns it, with the others of its kind. Nobody signed in: nothing is owned. A shelf with nothing is left out.
 */
export function shopShelves(cosmetics: readonly Cosmetic[], wallet: Has | null, nowMs = 0): Array<{ kind: ShelfKind; entries: ShopEntry[] }> {
  const owned = new Set(wallet?.owned ?? []);
  const entry = (cosmetic: Cosmetic): ShopEntry => ({
    cosmetic,
    owned: owned.has(cosmetic.id),
    equipped: wallet?.equipped[cosmetic.kind] === cosmetic.id,
    ...(isDrop(cosmetic, nowMs) ? { hoursLeft: Math.max(1, Math.ceil((cosmetic.until! - nowMs) / HOUR_MS)) } : {}),
  });
  const shown = cosmetics.filter((cosmetic) => cosmetic.until === undefined || cosmetic.until > nowMs || owned.has(cosmetic.id));
  const shelves: Array<{ kind: ShelfKind; entries: ShopEntry[] }> = [
    { kind: "drops", entries: shown.filter((cosmetic) => isDrop(cosmetic, nowMs)).map(entry) },
    ...COSMETIC_KINDS.map((kind) => ({ kind, entries: shown.filter((cosmetic) => cosmetic.kind === kind && !isDrop(cosmetic, nowMs)).map(entry) })),
  ];
  return shelves.filter((shelf) => shelf.entries.length > 0);
}
