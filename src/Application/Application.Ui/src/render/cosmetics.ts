import type { GamePoint, GameSnapshot, RoomDimensions, SnakeSnapshot } from "@/types/game";
import { SOUND_STYLES } from "@/audio/soundRecipes";
import { mixColor, shadeColor } from "./segmentColor";

/** The kinds of cosmetic (docs/COSMETICS.md). A player wears one of each at most. */
export const COSMETIC_KINDS = ["skin", "glow", "background", "eyes", "trail", "burst", "music", "eat", "kill"] as const;
export type CosmeticKind = (typeof COSMETIC_KINDS)[number];

/** The kinds that are sound: made of notes by this browser, heard by the player who wears them alone, with no colours (docs/SOUND.md). */
export const SOUND_KINDS = ["music", "eat", "kill"] as const;
export type SoundKind = (typeof SOUND_KINDS)[number];
export const isSoundKind = (kind: string): kind is SoundKind => (SOUND_KINDS as readonly string[]).includes(kind);

/** How a cosmetic of a kind is drawn besides its plain way. A style this client does not know is drawn the plain way. */
export const COSMETIC_STYLES: Partial<Record<CosmeticKind, readonly string[]>> = {
  skin: ["flow", "gradient"],
  background: ["lines", "cross", "none"],
  eyes: ["cyclops", "visor"],
  music: SOUND_STYLES.music,
  eat: SOUND_STYLES.eat,
  kill: SOUND_STYLES.kill,
};

/**
 * Something a player buys with coins and wears. It changes how something is drawn and nothing else. `colors` are `#rrggbb`: of a
 * skin, the colours that repeat along the body, `step` segments each; of a glow, the colours it flickers through; of a background,
 * the floor and its dots; of eyes, a trail or a burst, the colours they go through.
 */
export interface Cosmetic {
  id: string;
  kind: CosmeticKind;
  /** What it costs today. */
  price: number;
  colors: string[];
  step: number;
  /** The names an administrator gave it, by language. Empty for a built-in one: the site has those. */
  names: Record<string, string>;
  /** One of `COSMETIC_STYLES` of its kind. Left out: the plain way. */
  style?: string;
  /** The achievement that gives it: it cannot be bought. Left out: it is sold. */
  unlockedBy?: string;
  /** What it costs on any other day, when it is the offer of today. Left out otherwise. */
  was?: number;
  /** When it leaves the shop, in milliseconds since 1970, for one that is there for a while only. Left out: it stays. */
  until?: number;
  /** Only one account can own it. Left out: anyone can. */
  unique?: boolean;
  /** Its only copy is already somebody's. Left out otherwise. */
  soldOut?: boolean;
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
    const { id, kind, price, colors, step, names, style, unlockedBy, was, until, unique, soldOut } = raw;
    if (typeof id !== "string" || id === "" || !isKind(kind)) return [];
    const drawn = Array.isArray(colors) ? colors.filter((color): color is string => typeof color === "string" && HEX.test(color)) : [];
    // A sound has no colours: it is made of notes, and the style names the recipe.
    if (!isSoundKind(kind)) {
      if (!Array.isArray(colors) || drawn.length !== colors.length || drawn.length === 0 || drawn.length > MAX_COLORS) return [];
      if (kind === "background" && drawn.length !== 2) return [];
    }
    const cosmetic: Cosmetic = {
      id,
      kind,
      price: typeof price === "number" && Number.isFinite(price) && price >= 0 ? Math.floor(price) : 0,
      colors: isSoundKind(kind) ? [] : drawn,
      step: typeof step === "number" && Number.isInteger(step) && step >= 1 && step <= MAX_STEP ? step : 1,
      names: parseNames(names),
    };
    if (typeof style === "string" && COSMETIC_STYLES[kind]?.includes(style)) cosmetic.style = style;
    if (typeof unlockedBy === "string" && unlockedBy !== "") cosmetic.unlockedBy = unlockedBy;
    if (typeof was === "number" && Number.isFinite(was) && was > cosmetic.price) cosmetic.was = Math.floor(was);
    const leaves = typeof until === "string" ? Date.parse(until) : NaN;
    if (Number.isFinite(leaves)) cosmetic.until = leaves;
    if (unique === true) cosmetic.unique = true;
    if (soldOut === true) cosmetic.soldOut = true;
    return [cosmetic];
  });
}

export function cosmeticLookup(cosmetics: readonly Cosmetic[]): CosmeticLookup {
  const byId = new Map(cosmetics.map((cosmetic) => [cosmetic.id, cosmetic]));
  return (id, kind) => {
    const found = id === undefined ? undefined : byId.get(id);
    return found?.kind === kind ? found : undefined;
  };
}

/** What a snake wears of a kind that is not its skin or its glow (eyes, a trail, a burst). Nothing when it wears none this client knows. */
export function wornOf(find: CosmeticLookup, snake: Pick<SnakeSnapshot, "wears">, kind: CosmeticKind): Cosmetic | undefined {
  if (!snake.wears) return undefined;
  for (const id of snake.wears) {
    const found = find(id, kind);
    if (found) return found;
  }
  return undefined;
}

/** The colours of a flowing skin move one segment this often. */
export const FLOW_MS = 150;
/** A gradient has this many shades between two of its colours: few, so the colours worked out are few too. */
const GRADIENT_SHADES = 8;

/** The colour `share` (0..1) of the way from one colour to another. */
const mix = (from: string, to: string, share: number) => mixColor(from, to, share);

/**
 * The colour of the segment `fromHead` segments behind the head (0 is the head) of a snake that wears the skin. A plain skin repeats
 * its colours along the body. A `flow` skin does the same and slides them along it in time. A `gradient` skin fades from its first
 * colour at the head to its last at the tail, and for that needs the `length` of the snake.
 */
export function skinColorAt(skin: Cosmetic, fromHead: number, timeMs = 0, length = 0): string {
  const at = Math.max(0, fromHead);
  const count = skin.colors.length;
  if (skin.style === "gradient") {
    if (count === 1 || length < 2) return skin.colors[0];
    const along = (Math.min(at, length - 1) / (length - 1)) * (count - 1);
    const first = Math.min(count - 2, Math.floor(along));
    return mix(skin.colors[first], skin.colors[first + 1], Math.round((along - first) * GRADIENT_SHADES) / GRADIENT_SHADES);
  }
  const moved = skin.style === "flow" ? Math.floor(Math.max(0, timeMs) / FLOW_MS) : 0;
  return skin.colors[Math.floor((at + moved) / skin.step) % count];
}

/** A glow moves on to its next colour this often. */
export const GLOW_FLICKER_MS = 120;

/** The colour of the glow around one segment at a moment: each segment a colour ahead of the one before, so the light runs along the body. */
export function glowColorAt(glow: Cosmetic, timeMs: number, segment: number): string {
  return glow.colors[(Math.floor(Math.max(0, timeMs) / GLOW_FLICKER_MS) + Math.max(0, segment)) % glow.colors.length];
}

/** Eyes of more than one colour move on to the next this often. */
export const EYE_BLINK_MS = 400;
/** Eyes this close in lightness to the head would not show on it. */
const EYE_CONTRAST = 0.2;

const luminance = (color: string) =>
  (0.2126 * parseInt(color.slice(1, 3), 16) + 0.7152 * parseInt(color.slice(3, 5), 16) + 0.0722 * parseInt(color.slice(5, 7), 16)) / 255;

/**
 * The colour of the eyes a snake wears, on a head of the colour given. Nothing when it would not show on that head: the eyes say
 * which way a snake goes, so they are then drawn in the colour the game would use.
 */
export function eyeColorOn(eyes: Cosmetic, head: string, timeMs: number): string | undefined {
  const color = eyes.colors[Math.floor(Math.max(0, timeMs) / EYE_BLINK_MS) % eyes.colors.length];
  return HEX.test(head) && Math.abs(luminance(color) - luminance(head)) < EYE_CONTRAST ? undefined : color;
}

/** How many blocks a trail has behind the tail, and behind the tail of a snake that boosts. */
export const TRAIL_LENGTH = 3;
export const TRAIL_BOOST_LENGTH = 6;

const shortest = (delta: number, size: number) => (delta > size / 2 ? delta - size : delta < -size / 2 ? delta + size : delta);

/**
 * Where the blocks of a trail go: behind the tail, on the line of its last step, one step apart, nearest first. `path` is tail to
 * head. Nothing for a snake too short to say which way its tail goes.
 */
export function trailPoints(path: readonly GamePoint[], count: number, world: RoomDimensions): GamePoint[] {
  if (path.length < 2 || count < 1) return [];
  const step = { x: shortest(path[0].x - path[1].x, world.width), y: shortest(path[0].y - path[1].y, world.height) };
  if (step.x === 0 && step.y === 0) return [];
  return Array.from({ length: count }, (_, index) => ({ x: path[0].x + step.x * (index + 1), y: path[0].y + step.y * (index + 1) }));
}

/** The colour of the block of a trail `index` blocks behind the tail (0 is the nearest) of `count`: darker the farther it is. */
export function trailColorAt(trail: Cosmetic, index: number, count: number): string {
  return shadeColor(trail.colors[index % trail.colors.length], 1 - (index + 1) / (count + 1));
}

/** The render options a background gives: its floor, the marks on it and their shape. Nothing for no background. */
export function floorOf(background: Cosmetic | undefined): { backgroundColor?: string; gridColor?: string; gridStyle?: string } {
  if (background?.kind !== "background") return {};
  const floor = { backgroundColor: background.colors[0], gridColor: background.colors[1] };
  return background.style ? { ...floor, gridStyle: background.style } : floor;
}

const PREVIEW_ROOM = { width: 300, height: 120 };
const PREVIEW_SEGMENTS = 12;
const PREVIEW_COLOR = "#5ad17a";

/** A small room with one snake that wears what is given, for the shop to show a cosmetic with the renderer of the game. */
export function previewSnapshot(worn: { skin?: string; glow?: string; wears?: string[]; boosting?: boolean }): GameSnapshot {
  const path = Array.from({ length: PREVIEW_SEGMENTS }, (_, index) => ({
    x: 90 + index * 15,
    y: 55 + Math.round(Math.sin(index / 2) * 2) * 5,
  }));
  const snake: SnakeSnapshot = {
    guid: "preview",
    connectionId: "preview",
    name: "",
    head: path[path.length - 1],
    path,
    isAlive: true,
    isBoosting: worn.boosting === true,
    perks: [],
    perkTiers: [],
    autoFire: false,
    foodsEaten: 0,
    score: 0,
    color: { fillColor: PREVIEW_COLOR, border: PREVIEW_COLOR },
    direction: "right",
    skin: worn.skin,
    glow: worn.glow,
    wears: worn.wears,
  };
  return { room: { guid: null, ...PREVIEW_ROOM }, snakes: [snake], foods: [], shots: [], strikes: [], boss: null, zone: null };
}
