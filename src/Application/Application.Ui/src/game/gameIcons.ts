import extra from "./extraIcons.json";
import pack from "./gameIcons.json";

/** Names of the icons of game-icons.net (CC BY 3.0) are written `game-icons:name`; the ones that ship are in gameIconNames.json. */
export const GAME_ICON_PREFIX = "game-icons:";

const bodies = pack.icons as Record<string, string>;

/** The size, in its own units, the bodies are drawn in. */
export const GAME_ICON_SIZE = pack.width;

/** `arrow-cluster` for `game-icons:arrow-cluster`; null for anything else. */
export function gameIconName(icon: string | null | undefined): string | null {
  return icon && icon.startsWith(GAME_ICON_PREFIX) && icon.length > GAME_ICON_PREFIX.length ? icon.slice(GAME_ICON_PREFIX.length) : null;
}

/** The drawing of a game icon that ships, as the inside of an svg. Null when it is not one of ours. */
export function gameIconBody(icon: string | null | undefined): string | null {
  const name = gameIconName(icon);
  return name !== null && Object.prototype.hasOwnProperty.call(bodies, name) ? bodies[name] : null;
}

/**
 * The two other sets that ship, by their Iconify prefix: Pixelarticons (MIT, true pixel art on a 24 grid, so it is drawn with crisp edges) and Phosphor (MIT, on a 256 grid).
 * Their names are in extraIconNames.json and their bodies in extraIcons.json, both built by `npm run icons`.
 */
export const EXTRA_ICON_SETS: readonly { prefix: string; size: number; crisp: boolean; bodies: Record<string, string> }[] = [
  { prefix: "pixelarticons:", size: extra.pixelarticons.width, crisp: true, bodies: extra.pixelarticons.icons },
  { prefix: "ph:", size: extra.ph.width, crisp: false, bodies: extra.ph.icons },
];

export interface ExtraIconSource {
  kind: "extra";
  body: string;
  /** The side of the grid the body is drawn on, for the view box. */
  size: number;
  /** True for pixel art: drawn with crisp edges, never smoothed. */
  crisp: boolean;
}

/** How to draw an icon of Pixelarticons or Phosphor that ships; null for any other name, or one of those sets that we do not ship. */
export function extraIconSource(icon: string | null | undefined): ExtraIconSource | null {
  if (!icon) return null;
  for (const set of EXTRA_ICON_SETS) {
    if (!icon.startsWith(set.prefix)) continue;
    const name = icon.slice(set.prefix.length);
    return Object.prototype.hasOwnProperty.call(set.bodies, name) ? { kind: "extra", body: set.bodies[name], size: set.size, crisp: set.crisp } : null;
  }
  return null;
}

export type IconSource = { kind: "game"; body: string } | ExtraIconSource | { kind: "mdi"; name: string };

const FALLBACK = "mdi-star-four-points";

/** How to draw an icon name: a game, Pixelarticons or Phosphor icon from its body, a Material Design icon by its name, a star when there is nothing to draw. */
export function iconSource(icon: string | null | undefined): IconSource {
  const body = gameIconBody(icon);
  if (body) return { kind: "game", body };
  const other = extraIconSource(icon);
  if (other) return other;
  return icon && icon.startsWith("mdi-") ? { kind: "mdi", name: icon } : { kind: "mdi", name: FALLBACK };
}
