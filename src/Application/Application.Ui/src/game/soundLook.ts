import type { CosmeticKind, CosmeticLookup } from "@/render/cosmetics";

/** The styles of the sound cosmetics a player wears (docs/SOUND.md): which track, which eating sound and which kill sound. A kind not worn is left out. */
export interface WornSounds {
  music?: string;
  eat?: string;
  kill?: string;
}

/**
 * What the player wears of the three sound kinds, as the style of each: the id in the wallet looked up in the shop, so a cosmetic the client does not know yet, or
 * a style it has no recipe for, is simply none (the game's own sound; no music). Nothing here is sent anywhere: sound is heard by whoever wears it.
 */
export function wornSounds(equipped: Partial<Record<CosmeticKind, string>> | null | undefined, find: CosmeticLookup): WornSounds {
  const worn: WornSounds = {};
  for (const kind of ["music", "eat", "kill"] as const) {
    const style = find(equipped?.[kind], kind)?.style;
    if (style) worn[kind] = style;
  }
  return worn;
}
