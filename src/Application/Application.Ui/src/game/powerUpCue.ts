import type { PowerUpSnapshot } from "@/types/game";
import { powerUpsShown, type ShownPowerUp } from "./powerUps";

/** How long the cue of a power-up that just came stays on screen. */
export const POWER_UP_CUE_MS = 3500;

/** A restart of a power-up shows as more time left than before; the margin keeps the jitter of a snapshot from counting as one. */
const RESTART_MARGIN_MS = 500;

/**
 * The power-ups the own snake has now that it did not have a snapshot ago: a new effect, or one given again while it was on (it starts
 * over, so it has more time left than before). Nothing for those that only run down. The seconds are those it was given for.
 */
export function gainedPowerUps(before: readonly PowerUpSnapshot[] | undefined, now: readonly PowerUpSnapshot[] | undefined): ShownPowerUp[] {
  const had = new Map((before ?? []).filter((powerUp) => powerUp.msLeft > 0).map((powerUp) => [powerUp.effect, powerUp.msLeft]));
  const fresh = (now ?? []).filter((powerUp) => {
    const left = had.get(powerUp.effect);
    return powerUp.msLeft > 0 && (left === undefined || powerUp.msLeft > left + RESTART_MARGIN_MS);
  });
  return powerUpsShown(fresh);
}
