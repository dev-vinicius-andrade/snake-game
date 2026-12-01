import type { GameSnapshot } from "@/types/game";
import { offsetTo } from "./prizeCompass";

export interface VaultCompass {
  /** Direction to the vault in radians: 0 is right, positive turns clockwise on screen. */
  angle: number;
  /** World units to the vault. */
  distance: number;
  /** Hit points left, 0..1. */
  hpRatio: number;
  /** Milliseconds until it goes if nobody opens it. */
  msLeft: number;
}

/** Which way and how far the vault is from the own snake, the short way round the world, how much of it is left and for how long. Null without one. */
export function vaultCompass(snapshot: GameSnapshot, selfGuid: string | null | undefined): VaultCompass | null {
  const own = snapshot.snakes.find((snake) => snake.guid === selfGuid && snake.isAlive);
  if (!snapshot.vault || !own) return null;
  const offset = offsetTo(own.head, snapshot.vault.position, snapshot.room);
  return { angle: Math.atan2(offset.y, offset.x), distance: Math.hypot(offset.x, offset.y), hpRatio: snapshot.vault.hpRatio, msLeft: snapshot.vault.msLeft };
}

/**
 * A safe, 12 by 12 pixels, as big as the vault on the map: `e` the dark outline, `l` the light along the top, `b` the steel, `s` the seam of
 * its door, `h` the hinges, `d` the gold dial with its dark middle `c`, and `g` the handle.
 */
export const VAULT_SPRITE: readonly string[] = [
  "eeeeeeeeeeee",
  "elllllllllle",
  "ebssssssssbe",
  "hbsbbbbbbsbe",
  "ebsbddddbsbe",
  "ebsbdccdgsbe",
  "ebsbdccdgsbe",
  "ebsbddddbsbe",
  "hbsbbbbbbsbe",
  "ebssssssssbe",
  "ebbbbbbbbbbe",
  "eeeeeeeeeeee",
];

/** The safe drawn `pixels` across: the sprite stretched or shrunk to it, its first and last rows and columns kept, so the outline always shows. */
export function vaultSprite(pixels: number): string[] {
  const size = Math.max(1, Math.floor(pixels));
  if (size === 1) return ["e"];
  const last = VAULT_SPRITE.length - 1;
  const from = (at: number) => Math.round((at * last) / (size - 1));
  return Array.from({ length: size }, (_, y) => Array.from({ length: size }, (_, x) => VAULT_SPRITE[from(y)][from(x)]).join(""));
}
