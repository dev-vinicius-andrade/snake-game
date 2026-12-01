import type { EventLooks } from "@/game/customEvents";
import type { GamePoint, GameSnapshot } from "@/types/game";
import { discRows, ringPoints, type StrikeView } from "./strikes";

/**
 * The canvas side of custom world events (docs/CUSTOM_EVENTS.md, section 3): a circle for each area in the event's colour, one screen
 * tint while an event is on, and the strikes of an event drawn as the built-in ones in its colour. Nothing here knows one event from another.
 */

/** The most areas drawn at once. */
export const MAX_EVENT_AREAS = 2;
/** How much of the event colour the light fill of an area has. */
export const AREA_FILL_ALPHA = 0.12;
/** How much a strike of an event takes of its colour: its shape and its light and dark stay those of the built-in. */
export const STRIKE_TINT = 0.65;

export interface CustomEventArea {
  center: GamePoint;
  radius: number;
  color: string;
}

export interface CustomEventView {
  /** At most two. */
  areas: CustomEventArea[];
  /** The screen tint of the first event that is on and has one; left out on a slow device. */
  tint?: { color: string; alpha: number };
  /** The colour of each event the client has the look of, by instance, for its strikes. */
  strikeColors: ReadonlyMap<number, string>;
  /** On a slow device the areas have no fill, only their rim. */
  lite: boolean;
}

/** What to draw of the custom events for a snapshot. Undefined when there is nothing: no looks, so nothing can be drawn. */
export function customEventView(snapshot: GameSnapshot, looks: EventLooks | undefined, lite = false): CustomEventView | undefined {
  if (!looks || looks.size === 0) return undefined;
  const areas: CustomEventArea[] = [];
  let tint: CustomEventView["tint"];
  for (const event of snapshot.ev ?? []) {
    const look = looks.get(event.id);
    if (!look) continue;
    if (event.area && areas.length < MAX_EVENT_AREAS) areas.push({ center: event.area.position, radius: event.area.radius, color: look.color });
    if (!tint && !lite && event.phase === "on" && look.tint) tint = look.tint;
  }
  const strikeColors = new Map<number, string>();
  for (const look of looks.values()) strikeColors.set(look.id, look.color);
  return { areas, ...(tint ? { tint } : {}), strikeColors, lite };
}

/** What draws blocks of pixels on the canvas; the renderer's painter is one. */
export interface EventPainter {
  block(color: string, world: GamePoint, pixels: number): void;
  pixel(color: string, world: GamePoint, pixels: number, dx: number, dy: number): void;
  row(color: string, world: GamePoint, width: number): void;
}

const rgbOf = (hex: string): [number, number, number] | null => {
  const full = hex.length === 4 ? `#${hex[1]}${hex[1]}${hex[2]}${hex[2]}${hex[3]}${hex[3]}` : hex;
  if (!/^#[0-9a-fA-F]{6}$/.test(full)) return null;
  return [parseInt(full.slice(1, 3), 16), parseInt(full.slice(3, 5), 16), parseInt(full.slice(5, 7), 16)];
};

/** A hex colour with an alpha, as the canvas takes it. The colour itself when it is not a hex one. */
export function withAlpha(hex: string, alpha: number): string {
  const rgb = rgbOf(hex);
  return rgb ? `rgba(${rgb[0]}, ${rgb[1]}, ${rgb[2]}, ${alpha})` : hex;
}

const mixed = new Map<string, string>();

/** `base` taken `amount` (0..1) of the way to `toward`. A colour that is not a hex one is given back as it is. Remembered, as a frame asks the same many times. */
export function mixColor(base: string, toward: string, amount: number): string {
  const key = `${base}|${toward}|${amount}`;
  const known = mixed.get(key);
  if (known) return known;
  const from = rgbOf(base);
  const to = rgbOf(toward);
  if (!from || !to) return base;
  const channel = (index: number) => Math.round(from[index] + (to[index] - from[index]) * amount).toString(16).padStart(2, "0");
  const result = `#${channel(0)}${channel(1)}${channel(2)}`;
  if (mixed.size > 512) mixed.clear();
  mixed.set(key, result);
  return result;
}

/** A painter that draws everything in `color`'s hue: each colour it is asked for is mixed toward it. */
export function tintedPainter(painter: EventPainter, color: string, amount = STRIKE_TINT): EventPainter {
  return {
    block: (base, world, pixels) => painter.block(mixColor(base, color, amount), world, pixels),
    pixel: (base, world, pixels, dx, dy) => painter.pixel(mixColor(base, color, amount), world, pixels, dx, dy),
    row: (base, world, width) => painter.row(mixColor(base, color, amount), world, width),
  };
}

/**
 * The strikes split by the colour they are drawn in: first the built-in ones and those of an event the client has no look of, as they
 * are, then those of each event in its colour. With no strike of an event, the view as it is.
 */
export function strikeGroups(view: StrikeView, events: CustomEventView | undefined): Array<{ view: StrikeView; color?: string }> {
  const colorOf = (item: { event?: number }) => (item.event === undefined ? undefined : events?.strikeColors.get(item.event));
  if (!events || ![...view.rings, ...view.flashes, ...view.splashes].some((item) => colorOf(item) !== undefined)) return [{ view }];
  const groups = new Map<string | undefined, StrikeView>([[undefined, { rings: [], flashes: [], splashes: [] }]]);
  const groupOf = (color: string | undefined) => {
    let group = groups.get(color);
    if (!group) groups.set(color, (group = { rings: [], flashes: [], splashes: [] }));
    return group;
  };
  view.rings.forEach((ring) => groupOf(colorOf(ring)).rings.push(ring));
  view.flashes.forEach((flash) => groupOf(colorOf(flash)).flashes.push(flash));
  view.splashes.forEach((splash) => groupOf(colorOf(splash)).splashes.push(splash));
  return [...groups].map(([color, grouped]) => (color === undefined ? { view: grouped } : { view: grouped, color }));
}

/** Each area: a light fill in the event colour (not on a slow device) and a dashed rim in it. */
export function drawCustomAreas(painter: EventPainter, view: CustomEventView, pixelSize: number) {
  for (const area of view.areas) {
    if (!view.lite) {
      const fill = withAlpha(area.color, AREA_FILL_ALPHA);
      discRows(area.center, area.radius, pixelSize).forEach((row) => painter.row(fill, { x: row.x, y: row.y }, row.width));
    }
    ringPoints(area.center, area.radius, pixelSize).forEach((point, index) => {
      if (index % 2 === 0) painter.block(area.color, point, 1);
    });
  }
}

/** The tint over the whole screen, while an event that has one is on. */
export function drawCustomTint(ctx: { fillStyle: string | CanvasGradient | CanvasPattern; fillRect(x: number, y: number, width: number, height: number): void }, view: CustomEventView, width: number, height: number) {
  if (!view.tint) return;
  ctx.fillStyle = withAlpha(view.tint.color, view.tint.alpha);
  ctx.fillRect(0, 0, width, height);
}
