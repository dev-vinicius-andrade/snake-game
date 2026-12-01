import type { EnemyList, GamePoint } from "@/types/game";

/**
 * The Mite, this game's own small pest of the swarm (docs/SURVIVAL_MODE.md): 4 by 4 pixels, `o` the dark of its shell and legs, `b` its
 * body, `e` its eye. Two frames, the legs one way then the other, so a pile seems to scuttle.
 */
export const MITE_FRAMES: readonly (readonly string[])[] = [
  [".bb.", "bebb", "bbbb", "o..o"],
  [".bb.", "bbeb", "bbbb", ".oo."],
];
export const MITE_COLORS: Readonly<Record<string, string>> = { o: "#3b1030", b: "#e0457b", e: "#fff1c1" };
export const MITE_PIXELS = 4;
/** Each Mite changes frame this often, offset by its id so a pile does not move as one. */
const MITE_FRAME_MS = 180;

/** What the swarm is drawn on: a 2D context, which can stamp a sprite made once (`drawImage`) or, in tests, only fill rectangles. */
export interface EnemyContext {
  fillStyle: string | CanvasGradient | CanvasPattern;
  fillRect(x: number, y: number, width: number, height: number): void;
  drawImage?(image: CanvasImageSource, dx: number, dy: number): void;
}

/** The frames drawn once on canvases of their own, made the first time they are asked for where the page can make a canvas. */
let sprites: CanvasImageSource[] | null | undefined;

/** A frame of the Mite on a canvas of its own, or null where there is no document (tests, workers). */
export function miteSprites(make: (() => HTMLCanvasElement) | null = defaultCanvas()): CanvasImageSource[] | null {
  if (sprites !== undefined) return sprites;
  if (!make) return null;
  sprites = MITE_FRAMES.map((frame) => {
    const canvas = make();
    canvas.width = MITE_PIXELS;
    canvas.height = MITE_PIXELS;
    const context = canvas.getContext("2d");
    if (context) paintFrame(context, frame, 0, 0);
    return canvas;
  });
  return sprites;
}

/** Forgets the frames made, so the next draw makes them again. For tests. */
export function resetMiteSprites() {
  sprites = undefined;
}

function defaultCanvas(): (() => HTMLCanvasElement) | null {
  return typeof document === "undefined" ? null : () => document.createElement("canvas");
}

function paintFrame(context: Pick<EnemyContext, "fillStyle" | "fillRect">, frame: readonly string[], left: number, top: number) {
  for (let dy = 0; dy < frame.length; dy++)
    for (let dx = 0; dx < frame[dy].length; dx++) {
      const cell = frame[dy][dx];
      if (cell === ".") continue;
      context.fillStyle = MITE_COLORS[cell];
      context.fillRect(left + dx, top + dy, 1, 1);
    }
}

export interface EnemyDrawing {
  pixelSize: number;
  origin: GamePoint;
  /** The canvas in logical pixels, and the world in logical pixels; left out, the whole room is drawn once, without wrapping. */
  view?: { width: number; height: number };
  period?: { width: number; height: number };
  timeMs: number;
  /** The frames to stamp; left out or null, each Mite is filled pixel by pixel. */
  frames?: CanvasImageSource[] | null;
}

const mod = (value: number, period: number) => ((value % period) + period) % period;

/**
 * Every enemy of the list, its sprite centred on its middle. The world wraps, so an enemy near an edge is drawn on both sides of it when
 * both are on the canvas. One stamp of a frame made once per enemy, and nothing made per enemy per frame.
 */
export function drawEnemies(ctx: EnemyContext, enemies: EnemyList, drawing: EnemyDrawing) {
  const { pixelSize, origin, view, period, timeMs } = drawing;
  const frames = drawing.frames && ctx.drawImage ? drawing.frames : null;
  const half = MITE_PIXELS / 2;
  for (let index = 0; index < enemies.count; index++) {
    const frame = (Math.floor(timeMs / MITE_FRAME_MS) + enemies.ids[index]) & 1;
    let left = Math.floor((enemies.xs[index] - origin.x) / pixelSize - half);
    let top = Math.floor((enemies.ys[index] - origin.y) / pixelSize - half);
    if (!view || !period) {
      stamp(ctx, frames, frame, left, top);
      continue;
    }
    left = Math.floor(mod(left, period.width));
    top = Math.floor(mod(top, period.height));
    drawWrapped(ctx, frames, frame, left, top, view, period);
  }
}

/** The sprite at each of the places it shows on one canvas: where it is in one copy of the world, and one copy to the left and above. */
function drawWrapped(
  ctx: EnemyContext,
  frames: CanvasImageSource[] | null,
  frame: number,
  left: number,
  top: number,
  view: { width: number; height: number },
  period: { width: number; height: number }
) {
  for (let x = left; x > -MITE_PIXELS - period.width; x -= period.width) {
    if (x + MITE_PIXELS <= 0 || x >= view.width) continue;
    for (let y = top; y > -MITE_PIXELS - period.height; y -= period.height) {
      if (y + MITE_PIXELS <= 0 || y >= view.height) continue;
      stamp(ctx, frames, frame, x, y);
    }
  }
}

function stamp(ctx: EnemyContext, frames: CanvasImageSource[] | null, frame: number, left: number, top: number) {
  if (frames && ctx.drawImage) ctx.drawImage(frames[frame], left, top);
  else paintFrame(ctx, MITE_FRAMES[frame], left, top);
}
