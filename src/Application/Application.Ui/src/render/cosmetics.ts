import type { GameSnapshot, SnakeSnapshot } from "@/types/game";

/** The kinds of cosmetic (docs/COSMETICS.md). A player wears one of each at most. */
export const COSMETIC_KINDS = ["skin", "glow", "background"] as const;
export type CosmeticKind = (typeof COSMETIC_KINDS)[number];

/**
 * Something a player buys with coins and wears. It changes how something is drawn and nothing else. `colors` are `#rrggbb`: of a
 * skin, the colours that repeat along the body, `step` segments each; of a glow, the colours it flickers through; of a background,
 * the floor and its dots.
 */
export interface Cosmetic {
  id: string;
  kind: CosmeticKind;
  price: number;
  colors: string[];
  step: number;
  /** The names an administrator gave it, by language. Empty for a built-in one: the site has those. */
  names: Record<string, string>;
}

/** Finds the cosmetic of an id a snake says it wears, of the kind it is worn as. Nothing for an id this client does not know. */
export type CosmeticLookup = (id: string | undefined, kind: CosmeticKind) => Cosmetic | undefined;

const HEX = /^#[0-9a-f]{6}$/i;
const MAX_COLORS = 8;
const MAX_STEP = 20;

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;
const isKind = (value: unknown): value is CosmeticKind => COSMETIC_KINDS.includes(value as CosmeticKind);

function parseNames(raw: unknown): Record<string, string> {
  if (!isRecord(raw)) return {};
  return Object.fromEntries(Object.entries(raw).filter((entry): entry is [string, string] => typeof entry[1] === "string" && entry[1].trim() !== ""));
}

/** The shop as the manager lists it (`GET /cosmetics`). What this client could not draw is left out. */
export function parseCosmetics(data: unknown): Cosmetic[] {
  if (!Array.isArray(data)) return [];
  return data.flatMap((raw) => {
    if (!isRecord(raw)) return [];
    const { id, kind, price, colors, step, names } = raw;
    if (typeof id !== "string" || id === "" || !isKind(kind)) return [];
    const drawn = Array.isArray(colors) ? colors.filter((color): color is string => typeof color === "string" && HEX.test(color)) : [];
    if (!Array.isArray(colors) || drawn.length !== colors.length || drawn.length === 0 || drawn.length > MAX_COLORS) return [];
    if (kind === "background" && drawn.length !== 2) return [];
    return [
      {
        id,
        kind,
        price: typeof price === "number" && Number.isFinite(price) && price >= 0 ? Math.floor(price) : 0,
        colors: drawn,
        step: typeof step === "number" && Number.isInteger(step) && step >= 1 && step <= MAX_STEP ? step : 1,
        names: parseNames(names),
      },
    ];
  });
}

export function cosmeticLookup(cosmetics: readonly Cosmetic[]): CosmeticLookup {
  const byId = new Map(cosmetics.map((cosmetic) => [cosmetic.id, cosmetic]));
  return (id, kind) => {
    const found = id === undefined ? undefined : byId.get(id);
    return found?.kind === kind ? found : undefined;
  };
}

/** The colour of the segment `fromHead` segments behind the head (0 is the head) of a snake that wears the skin. */
export function skinColorAt(skin: Cosmetic, fromHead: number): string {
  return skin.colors[Math.floor(Math.max(0, fromHead) / skin.step) % skin.colors.length];
}

/** A glow moves on to its next colour this often. */
export const GLOW_FLICKER_MS = 120;

/** The colour of the glow around one segment at a moment: each segment a colour ahead of the one before, so the light runs along the body. */
export function glowColorAt(glow: Cosmetic, timeMs: number, segment: number): string {
  return glow.colors[(Math.floor(Math.max(0, timeMs) / GLOW_FLICKER_MS) + Math.max(0, segment)) % glow.colors.length];
}

/** The render options a background gives: its floor and the dots on it. Nothing for no background. */
export function floorOf(background: Cosmetic | undefined): { backgroundColor?: string; gridColor?: string } {
  return background?.kind === "background" ? { backgroundColor: background.colors[0], gridColor: background.colors[1] } : {};
}

const PREVIEW_ROOM = { width: 300, height: 120 };
const PREVIEW_SEGMENTS = 14;
const PREVIEW_COLOR = "#5ad17a";

/** A small room with one snake that wears what is given, for the shop to show a cosmetic with the renderer of the game. */
export function previewSnapshot(worn: { skin?: string; glow?: string }): GameSnapshot {
  const path = Array.from({ length: PREVIEW_SEGMENTS }, (_, index) => ({
    x: 45 + index * 15,
    y: 55 + Math.round(Math.sin(index / 2) * 2) * 5,
  }));
  const snake: SnakeSnapshot = {
    guid: "preview",
    connectionId: "preview",
    name: "",
    head: path[path.length - 1],
    path,
    segmentHealth: path.map(() => 1),
    isAlive: true,
    isBoosting: false,
    perks: [],
    perkTiers: [],
    autoFire: false,
    foodsEaten: 0,
    score: 0,
    color: { fillColor: PREVIEW_COLOR, border: PREVIEW_COLOR },
    direction: "right",
    skin: worn.skin,
    glow: worn.glow,
  };
  return { room: { guid: null, ...PREVIEW_ROOM }, snakes: [snake], foods: [], shots: [], strikes: [], boss: null, zone: null };
}
