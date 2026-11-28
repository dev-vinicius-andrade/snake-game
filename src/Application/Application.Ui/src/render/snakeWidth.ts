import type { GamePoint } from "@/types/game";

/** How much more of the world the camera shows for each time the own snake is wider than a new one. */
const ZOOM_PER_WIDTH = 0.5;

/** How many times wider than a new snake a snake is. The server leaves it out for a new snake. */
export function widthScaleOf(snake: { widthScale?: number }): number {
  return Math.max(1, snake.widthScale ?? 1);
}

/** The side of a segment's block in logical pixels: the plain block of `basePixels`, made wider in whole pixels. */
export function widthPixels(basePixels: number, scale: number): number {
  return Math.max(basePixels, Math.round(basePixels * Math.max(1, scale)));
}

/**
 * Where the block of `pixels` goes so its middle is the middle of the plain block at `point`: a snake gets fatter around its path, which
 * is what the server measures hits from.
 */
export function widenedCorner(point: GamePoint, basePixels: number, pixels: number, pixelSize: number): GamePoint {
  const out = ((pixels - basePixels) / 2) * pixelSize;
  return out === 0 ? point : { x: point.x - out, y: point.y - out };
}

/** How many times as much of the world the camera shows to a snake this wide: the fatter it is, the farther it sees. */
export function cameraZoom(widthScale: number): number {
  return 1 + (Math.max(1, widthScale) - 1) * ZOOM_PER_WIDTH;
}
