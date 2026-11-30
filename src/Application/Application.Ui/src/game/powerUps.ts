import type { PowerUpSnapshot } from "@/types/game";
import { perkIcon } from "./perkInfo";

/** The power-up that no perk has: nothing can hurt the snake, as under a shield burst. */
export const INVULNERABLE = "Invulnerable";

/** The effects a reward's power-up can have, as the server names them (`PerkReward.PowerUpKinds`). */
export const POWER_UP_EFFECTS = [
  "ShotSpeed",
  "BoostSpeed",
  "FasterReload",
  "ExtraShots",
  "Armor",
  "Regeneration",
  "Magnet",
  "PiercingShot",
  "AutoFire",
  "Precision",
  INVULNERABLE,
] as const;

const SHARES: readonly string[] = ["FasterReload", "Armor", "Precision"];
const SWITCHES: readonly string[] = ["PiercingShot", "AutoFire", INVULNERABLE];
const KNOWN: readonly string[] = POWER_UP_EFFECTS;

/** What the amount of a power-up must be: a share (above 0, below 1), a strength (above 0), or nothing at all for a switch. */
export const powerUpAmountRule = (effect: string): "share" | "strength" | "switch" =>
  SHARES.includes(effect) ? "share" : SWITCHES.includes(effect) ? "switch" : "strength";

/** Where the name of a power-up's effect is kept in the language files: the name of the perk effect, or its own for the invulnerable one. */
export const powerUpNameKey = (effect: string): string => (effect === INVULNERABLE ? "game.powerUpInvulnerable" : `perkEffects.${effect}.name`);

/** The icon of a power-up: the one of the perk effect it works like; the invulnerable one has the shield burst's. */
export const powerUpIcon = (effect: string): string => perkIcon(effect === INVULNERABLE ? "ShieldBurst" : effect);

/** A power-up as the HUD shows it. `nameKey` is null for an effect this client does not know: it is shown by the name it came with. */
export interface ShownPowerUp {
  effect: string;
  icon: string;
  nameKey: string | null;
  seconds: number;
}

/** The power-ups that have time left, each with its icon, where its name is, and the whole seconds left (rounded up). */
export function powerUpsShown(powerUps: readonly PowerUpSnapshot[] | undefined): ShownPowerUp[] {
  return (powerUps ?? [])
    .filter((powerUp) => powerUp.msLeft > 0)
    .map(({ effect, msLeft }) => ({
      effect,
      icon: powerUpIcon(effect),
      nameKey: KNOWN.includes(effect) ? powerUpNameKey(effect) : null,
      seconds: Math.ceil(msLeft / 1000),
    }));
}

/** Changes when what the HUD shows of the power-ups changes (one comes or goes, or a whole second goes by), not with every snapshot. */
export const powerUpsKey = (powerUps: readonly PowerUpSnapshot[] | undefined): string =>
  powerUpsShown(powerUps)
    .map(({ effect, seconds }) => `${effect}:${seconds}`)
    .join("|");
