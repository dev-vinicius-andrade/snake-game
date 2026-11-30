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
}

interface Has {
  owned: readonly string[];
  equipped: Partial<Record<CosmeticKind, string>>;
}

/**
 * The shop by kind, in the order the manager lists it: every cosmetic with whether the player has it and wears it. Nobody signed
 * in: nothing is owned. A kind with nothing to sell is left out.
 */
export function shopShelves(cosmetics: readonly Cosmetic[], wallet: Has | null): Array<{ kind: CosmeticKind; entries: ShopEntry[] }> {
  const owned = new Set(wallet?.owned ?? []);
  return COSMETIC_KINDS.map((kind) => ({
    kind,
    entries: cosmetics
      .filter((cosmetic) => cosmetic.kind === kind)
      .map((cosmetic) => ({ cosmetic, owned: owned.has(cosmetic.id), equipped: wallet?.equipped[kind] === cosmetic.id })),
  })).filter((shelf) => shelf.entries.length > 0);
}
