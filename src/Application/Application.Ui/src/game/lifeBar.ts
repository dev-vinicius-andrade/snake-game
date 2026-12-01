/**
 * The life of the own snake as a bar for the HUD. A snake's mass is its life and has no top, so the bar measures the mass against
 * the most this life has had: full while the snake is at its best, shorter after a hit, a boost or a shot took some of it.
 */
export interface LifeBar {
  /** How much of the bar is filled, 0 to 1. */
  fill: number;
  /** good while most of it is there, low under {@link LOW_SHARE} of it, critical when a single shot on the head may be the last. */
  level: "good" | "low" | "critical";
}

/** A new snake has almost no mass: until its best passes this, the bar is measured against it, so it starts low and fills by eating. */
export const LIFE_FLOOR = 40;
/** Under this share of its best the bar turns amber. */
export const LOW_SHARE = 0.4;
/** A shot on the head takes at least this much: at or under it the bar is red. */
export const CRITICAL_MASS = 10;

/** The most mass this life has had, after seeing the mass of now. */
export function lifePeak(peak: number, mass: number): number {
  return Number.isFinite(mass) && mass > peak ? mass : peak;
}

/** The bar for a mass, against the best of this life. */
export function lifeBar(mass: number, peak: number): LifeBar {
  const now = Number.isFinite(mass) && mass > 0 ? mass : 0;
  const fill = Math.min(1, now / Math.max(peak, LIFE_FLOOR, 1));
  if (now <= CRITICAL_MASS) return { fill, level: "critical" };
  return { fill, level: fill < LOW_SHARE ? "low" : "good" };
}

/** The mass as the small figure next to the bar: a whole number, 0 for a mass that is nothing or not a number. */
export function lifeMassLabel(mass: number): string {
  return String(Number.isFinite(mass) && mass > 0 ? Math.round(mass) : 0);
}
