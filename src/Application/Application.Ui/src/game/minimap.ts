import type { EventLooks } from "@/game/customEvents";
import { mazePrizeCenter } from "@/render/maze";
import { wantedSnake } from "@/render/bounty";
import type { GamePoint, GameSnapshot, MinimapGrid, RoomDimensions } from "@/types/game";

/**
 * The minimap (docs/GAME_DESIGN.md): the logic of what it shows and where, as plain functions. The component only paints the marks
 * these give, a few times a second.
 */

/** The longer side of the minimap, in its own pixels. The component shows each one as two screen pixels (one on a phone). */
export const MINIMAP_LONG_SIDE = 96;

/** A list of heads older than this is not drawn: the server tells about twice a second, so a longer silence is a room with no news. */
export const MINIMAP_MAX_AGE_MS = 3000;

/** The most columns and heads read: a longer list is not one this server sends. */
const MAX_COLUMNS = 256;
const MAX_HEADS = 1024;

/** The colours of the marks, the ones the game already uses for each thing (its hint in the HUD). */
export const MINIMAP_COLORS = {
  zone: "#5fd0ff",
  boss: "#ff9ab0",
  vault: "#ffe08a",
  prize: "#ffd23f",
  wanted: "#ff5a5a",
  self: "#5fd67a",
  crowd: "#c9ceff",
  screen: "#ffffff",
  event: "#ffffff",
} as const;

export interface MinimapSize {
  width: number;
  height: number;
}

/** A place on the minimap, in its pixels. */
export interface MinimapPoint {
  x: number;
  y: number;
}

export interface MinimapRect extends MinimapPoint, MinimapSize {}

/** What the minimap is drawn from. */
export interface MinimapInput {
  snapshot: GameSnapshot;
  /** The last list of heads, already checked for age (`freshGrid`); null: none to show. */
  crowd: MinimapGrid | null;
  selfGuid: string | null | undefined;
  /** The part of the world on screen: its top left corner and its size, in world units. Null while the camera is not there. */
  screen: { origin: GamePoint; size: MinimapSize } | null;
  looks: EventLooks;
}

/** One thing to paint, in minimap pixels, in the order of the list. */
export type MinimapMark =
  | { kind: "area"; x: number; y: number; r: number; color: string; filled: boolean; dashed: boolean }
  | { kind: "screen"; x: number; y: number; width: number; height: number }
  | { kind: "dot"; x: number; y: number }
  | { kind: "spot"; what: "vault" | "boss" | "prize" | "wanted"; x: number; y: number }
  | { kind: "self"; x: number; y: number };

type AreaLook = { color: string; filled: boolean; dashed: boolean };

const isWhole = (value: unknown): value is number => typeof value === "number" && Number.isInteger(value);
const wrap = (value: number, size: number) => ((value % size) + size) % size;

/**
 * The list `mm` of a snapshot: the number of columns, then one number per head, each the distance up from the one before (the first
 * from 0). Null when it is not one: nothing to say, a columns number out of range, a step that is not a whole number or goes back.
 */
export function decodeMinimapGrid(raw: unknown): MinimapGrid | null {
  if (!Array.isArray(raw) || raw.length < 2 || raw.length > MAX_HEADS + 1) return null;
  const [columns, ...steps] = raw as unknown[];
  if (!isWhole(columns) || columns < 2 || columns > MAX_COLUMNS) return null;
  const cells: number[] = [];
  let at = 0;
  for (const step of steps) {
    if (!isWhole(step) || step < 0) return null;
    at += step;
    cells.push(at);
  }
  return { columns, cells };
}

/** The list kept from the last snapshot that had one, if it is not stale: the snapshots in between do not carry it. */
export function freshGrid(kept: { grid: MinimapGrid; at: number } | null, now: number, maxAgeMs = MINIMAP_MAX_AGE_MS): MinimapGrid | null {
  return kept && now - kept.at <= maxAgeMs ? kept.grid : null;
}

/** The minimap in the shape of the room, its longer side `longSide` pixels. */
export function minimapSize(room: RoomDimensions | null | undefined, longSide = MINIMAP_LONG_SIDE): MinimapSize {
  if (!room || !(room.width > 0) || !(room.height > 0)) return { width: longSide, height: Math.round((longSide * 9) / 16) };
  const short = (side: number, other: number) => Math.max(1, Math.round((longSide * side) / other));
  return room.width >= room.height ? { width: longSide, height: short(room.height, room.width) } : { width: short(room.width, room.height), height: longSide };
}

/** A world place on the minimap. The world wraps, so a place past an edge is on the other side of the map. */
export function toMinimap(point: GamePoint, room: RoomDimensions, size: MinimapSize): MinimapPoint {
  return { x: (wrap(point.x, room.width) * size.width) / room.width, y: (wrap(point.y, room.height) * size.height) / room.height };
}

/** The middle of each cell of a list of heads, on the minimap. Cells outside the room (a list from a room that is not this one) are left out. */
export function cellDots(grid: MinimapGrid, room: RoomDimensions, size: MinimapSize): MinimapPoint[] {
  const cell = room.width / grid.columns;
  const rows = Math.ceil(room.height / cell);
  const dots: MinimapPoint[] = [];
  for (const index of grid.cells) {
    const row = Math.floor(index / grid.columns);
    if (row >= rows) continue;
    const middle = { x: ((index % grid.columns) + 0.5) * cell, y: (row + 0.5) * cell };
    dots.push(toMinimap(middle, room, size));
  }
  return dots;
}

/** The ranges a stretch of the world takes on one axis of the map: one, or two when it goes over the edge and comes back on the other side. */
function spans(start: number, length: number, world: number): Array<[number, number]> {
  if (length >= world) return [[0, world]];
  const from = wrap(start, world);
  const end = from + length;
  return end <= world
    ? [[from, end]]
    : [
        [from, world],
        [0, end - world],
      ];
}

/** Where the screen is on the minimap: the part of the world in view as rectangles (up to four, where the view goes over an edge). */
export function screenRects(screen: { origin: GamePoint; size: MinimapSize }, room: RoomDimensions, size: MinimapSize): MinimapRect[] {
  const rects: MinimapRect[] = [];
  const toX = size.width / room.width;
  const toY = size.height / room.height;
  for (const [x0, x1] of spans(screen.origin.x, screen.size.width, room.width))
    for (const [y0, y1] of spans(screen.origin.y, screen.size.height, room.height))
      rects.push({ x: x0 * toX, y: y0 * toY, width: (x1 - x0) * toX, height: (y1 - y0) * toY });
  return rects;
}

/** The places a circle is drawn at so that the part of it that goes over an edge shows on the other side: its own, and the sides it reaches. */
function wrappedCenters(center: MinimapPoint, radius: number, size: MinimapSize): MinimapPoint[] {
  const xs = [0, ...(center.x - radius < 0 ? [size.width] : []), ...(center.x + radius > size.width ? [-size.width] : [])];
  const ys = [0, ...(center.y - radius < 0 ? [size.height] : []), ...(center.y + radius > size.height ? [-size.height] : [])];
  return xs.flatMap((dx) => ys.map((dy) => ({ x: center.x + dx, y: center.y + dy })));
}

function areaMarks(center: GamePoint, radius: number, room: RoomDimensions, size: MinimapSize, look: AreaLook): MinimapMark[] {
  if (!(radius > 0)) return [];
  const r = (radius * size.width) / room.width;
  const middle = toMinimap(center, room, size);
  return wrappedCenters(middle, r, size).map((at) => ({ kind: "area" as const, x: at.x, y: at.y, r, ...look }));
}

/** The prize: the one at the end of a maze while one stands, otherwise each prize food of the room (all of them are always told of). */
function prizePlaces(snapshot: GameSnapshot): GamePoint[] {
  if (snapshot.maze) return [mazePrizeCenter(snapshot.maze)];
  return snapshot.foods.filter((food) => food.kind === "prize").map((food) => food.position);
}

/**
 * What the minimap shows, in the order it is painted: first the areas (running custom events, the zone and what it will close to),
 * then the crowd as dots, the screen, the things worth going to (vault, turret boss, prize, the wanted snake) and last the own snake,
 * so it is never covered. The crowd is the same dot for every snake, whatever it is; the own head is among them and is drawn over.
 */
export function minimapMarks(input: MinimapInput, size: MinimapSize): MinimapMark[] {
  const { snapshot } = input;
  const room = snapshot.room;
  if (!(room.width > 0) || !(room.height > 0)) return [];
  const marks: MinimapMark[] = [];

  for (const event of snapshot.ev ?? []) {
    if (!event.area) continue;
    const color = input.looks.get(event.id)?.color ?? MINIMAP_COLORS.event;
    marks.push(...areaMarks(event.area.position, event.area.radius, room, size, { color, filled: event.phase === "on", dashed: event.phase !== "on" }));
  }
  const zone = snapshot.zone;
  if (zone) {
    // While it only warns the zone covers the whole room: only where it will close to is worth a mark.
    if (zone.phase !== "warning") marks.push(...areaMarks(zone.position, zone.radius, room, size, { color: MINIMAP_COLORS.zone, filled: true, dashed: false }));
    if (zone.phase !== "holding") marks.push(...areaMarks(zone.position, zone.finalRadius, room, size, { color: MINIMAP_COLORS.zone, filled: false, dashed: true }));
  }

  if (input.crowd) for (const dot of cellDots(input.crowd, room, size)) marks.push({ kind: "dot", x: dot.x, y: dot.y });
  if (input.screen) for (const rect of screenRects(input.screen, room, size)) marks.push({ kind: "screen", ...rect });

  const spot = (what: "vault" | "boss" | "prize" | "wanted", at: GamePoint) => marks.push({ kind: "spot", what, ...toMinimap(at, room, size) });
  if (snapshot.vault) spot("vault", snapshot.vault.position);
  if (snapshot.boss) spot("boss", snapshot.boss.position);
  for (const place of prizePlaces(snapshot)) spot("prize", place);
  const wanted = wantedSnake(snapshot);
  if (wanted) spot("wanted", wanted.head);

  const own = snapshot.snakes.find((snake) => snake.guid === input.selfGuid && snake.isAlive);
  if (own) marks.push({ kind: "self", ...toMinimap(own.head, room, size) });
  return marks;
}

/** The key that shows or hides the minimap. */
export const MINIMAP_KEY = "KeyM";

/** Whether a key press is the one for the minimap: not while the player types somewhere, not with another key held, not a key held down. */
export function isMinimapKey(event: {
  code: string;
  repeat?: boolean;
  ctrlKey?: boolean;
  altKey?: boolean;
  metaKey?: boolean;
  shiftKey?: boolean;
  target?: unknown;
}): boolean {
  if (event.code !== MINIMAP_KEY || event.repeat || event.ctrlKey || event.altKey || event.metaKey || event.shiftKey) return false;
  const target = event.target as { tagName?: string; isContentEditable?: boolean } | null | undefined;
  const tag = target?.tagName?.toLowerCase();
  return !(tag === "input" || tag === "textarea" || tag === "select" || target?.isContentEditable);
}
