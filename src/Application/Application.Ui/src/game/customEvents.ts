import { SOUND_IDS, type SoundId } from "@/audio/sounds";
import { offsetTo } from "@/render/prizeCompass";
import { DEFAULT_HEAD_SIZE } from "@/render/pixelRenderer";
import type { GameSnapshot } from "@/types/game";

/**
 * Custom world events (docs/CUSTOM_EVENTS.md, section 3): how each looks arrives once, in the hub message `EventBegin`, and is kept by
 * its instance until `EventEnd`; each snapshot only says which are going on (`ev`). Nothing here knows one event from another.
 */

/** A text in each language the admin wrote it in, by language code (`en`, `pt`). */
export type LocalizedText = Readonly<Record<string, string>>;

export interface EventLook {
  /** The instance (`i`), unique in the room for now. */
  id: number;
  /** The name (`n`). Plain text, shown as text, never as markup. */
  name: LocalizedText;
  /** An icon name for GameIcon (`ic`). */
  icon?: string;
  /** A hex colour (`col`). */
  color: string;
  /** The sound played when the look arrives (`snd`), one the client has. */
  sound?: SoundId;
  /** The banner text (`tx`), with `{n}`, `{s}` and `{d}` to fill in. Left out: the name. */
  text?: LocalizedText;
  /** The screen tint while it is on (`tint`). */
  tint?: { color: string; alpha: number };
  /** Whether the banner points at its area (`cmp`). */
  compass: boolean;
}

/** The looks the client has, by instance. */
export type EventLooks = ReadonlyMap<number, EventLook>;

const DEFAULT_COLOR = "#ffffff";
const HEX = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;
/** A tint darker than this would hide the game. */
const MAX_TINT_ALPHA = 0.7;
/** The longest a name or a text is shown: the banner is one line. */
const MAX_TEXT = 160;
/** The most banners at once. */
export const MAX_EVENT_BANNERS = 2;
/** The most looks kept: a server that forgets to end them must not fill the memory. */
const MAX_LOOKS = 16;

type Dictionary = Record<string, unknown>;
const isDictionary = (value: unknown): value is Dictionary => typeof value === "object" && value !== null && !Array.isArray(value);
const isWhole = (value: unknown): value is number => typeof value === "number" && Number.isInteger(value);

/** A colour, when it is a hex one. */
export function hexColor(value: unknown): string | undefined {
  return typeof value === "string" && HEX.test(value) ? value : undefined;
}

/** A text in languages: an object of strings by language, or one string, which is then the English. Null for none. */
function parseLocalized(raw: unknown): LocalizedText | null {
  if (typeof raw === "string") return raw.trim() ? { en: raw.slice(0, MAX_TEXT) } : null;
  if (!isDictionary(raw)) return null;
  const entries = Object.entries(raw).filter((entry): entry is [string, string] => typeof entry[1] === "string" && entry[1].trim() !== "");
  return entries.length > 0 ? Object.fromEntries(entries.map(([language, text]) => [language, text.slice(0, MAX_TEXT)])) : null;
}

/** The hub message `EventBegin`. Null when it says too little: no instance. */
export function parseEventBegin(raw: unknown): EventLook | null {
  if (!isDictionary(raw) || !isWhole(raw.i)) return null;
  const tint = isDictionary(raw.tint) ? raw.tint : null;
  const tintColor = hexColor(tint?.c);
  const tintAlpha = typeof tint?.a === "number" && Number.isFinite(tint.a) ? Math.min(MAX_TINT_ALPHA, Math.max(0, tint.a)) : 0;
  const sound = SOUND_IDS.find((id) => id === raw.snd);
  const text = parseLocalized(raw.tx);
  return {
    id: raw.i,
    name: parseLocalized(raw.n) ?? {},
    ...(typeof raw.ic === "string" && raw.ic !== "" ? { icon: raw.ic } : {}),
    color: hexColor(raw.col) ?? DEFAULT_COLOR,
    ...(sound ? { sound } : {}),
    ...(text ? { text } : {}),
    ...(tintColor && tintAlpha > 0 ? { tint: { color: tintColor, alpha: tintAlpha } } : {}),
    compass: raw.cmp === true,
  };
}

/** The instance the hub message `EventEnd` ends, or null. */
export function parseEventEnd(raw: unknown): number | null {
  return isDictionary(raw) && isWhole(raw.i) ? raw.i : null;
}

/** The looks with one more (or one told again, replaced). The oldest go past the most kept. */
export function beginLook(looks: EventLooks, look: EventLook): Map<number, EventLook> {
  const next = new Map(looks);
  next.delete(look.id);
  next.set(look.id, look);
  while (next.size > MAX_LOOKS) next.delete(next.keys().next().value as number);
  return next;
}

/** The looks without the one that ended; the same map when it was not there. */
export function endLook(looks: EventLooks, id: number): EventLooks {
  if (!looks.has(id)) return looks;
  const next = new Map(looks);
  next.delete(id);
  return next;
}

/** No looks: what a player has on leaving a room, before joining another. */
export const noLooks = (): EventLooks => new Map();

/** The text in the language shown, else in English, else in any language there is. Empty for none. */
export function pickLocalized(text: LocalizedText | undefined, locale: string): string {
  if (!text) return "";
  return text[locale] ?? text.en ?? Object.values(text)[0] ?? "";
}

export interface PlaceholderValues {
  /** `{n}`: the name. */
  name: string;
  /** `{s}`: whole seconds left of the phase. */
  seconds: number;
  /** `{d}`: whole world units from the own head to the area; left out, nothing is put there. */
  distance?: number;
}

/** The text with its placeholders filled in. One the client does not know (`{hp}`, `{who}`) is taken out. Braces that are no placeholder stay. */
export function fillPlaceholders(template: string, values: PlaceholderValues): string {
  return template
    .replace(/\{(n|s|d|hp|who)\}/g, (_, key: string) => {
      if (key === "n") return values.name;
      if (key === "s") return String(values.seconds);
      if (key === "d") return values.distance === undefined ? "" : String(values.distance);
      return "";
    })
    .replace(/\s{2,}/g, " ")
    .trim();
}

/** What a banner shows for one event going on. */
export interface EventBanner {
  id: number;
  icon?: string;
  color: string;
  /** The text with the placeholders filled in, or the name. Plain text. */
  text: string;
  phase: "warning" | "on";
  /** Whole seconds left of the phase. */
  seconds: number;
  /** Whether the text already says the seconds; else the banner shows them by it. */
  saysSeconds: boolean;
  /** Direction to the area in radians (0 right, positive clockwise on screen), when the look asks for it and there is an area and an own snake. */
  angle?: number;
}

/**
 * The banners for the events going on that the client has the look of, at most two: one without a look is not shown (the event still
 * happens). Distance and direction are from the middle of the own head, the short way round the world.
 */
export function eventBanners(snapshot: GameSnapshot, looks: EventLooks, selfGuid: string | null | undefined, locale: string, fallbackName = ""): EventBanner[] {
  const going = snapshot.ev ?? [];
  if (going.length === 0 || looks.size === 0) return [];
  const own = snapshot.snakes.find((snake) => snake.guid === selfGuid && snake.isAlive);
  const banners: EventBanner[] = [];
  for (const event of going) {
    const look = looks.get(event.id);
    if (!look) continue;
    const half = DEFAULT_HEAD_SIZE / 2;
    const offset = own && event.area ? offsetTo({ x: own.head.x + half, y: own.head.y + half }, event.area.position, snapshot.room) : undefined;
    const name = pickLocalized(look.name, locale) || fallbackName;
    const template = pickLocalized(look.text, locale);
    const seconds = Math.ceil(event.msLeft / 1000);
    const text = template ? fillPlaceholders(template, { name, seconds, distance: offset ? Math.round(Math.hypot(offset.x, offset.y)) : undefined }) : name;
    banners.push({
      id: event.id,
      ...(look.icon ? { icon: look.icon } : {}),
      color: look.color,
      text: text || name,
      phase: event.phase,
      seconds,
      saysSeconds: template.includes("{s}"),
      ...(look.compass && offset ? { angle: Math.atan2(offset.y, offset.x) } : {}),
    });
    if (banners.length >= MAX_EVENT_BANNERS) break;
  }
  return banners;
}

/** The looks that arrived since `played`, whose sound is still to be played; `played` is brought up to date (ended looks leave it). */
export function soundsToPlay(looks: EventLooks, played: Set<number>): SoundId[] {
  for (const id of [...played]) if (!looks.has(id)) played.delete(id);
  const sounds: SoundId[] = [];
  for (const look of looks.values()) {
    if (played.has(look.id)) continue;
    played.add(look.id);
    if (look.sound) sounds.push(look.sound);
  }
  return sounds;
}
