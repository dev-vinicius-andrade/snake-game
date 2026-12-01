import { describe, expect, it, vi } from "vitest";
import type { EnemyList } from "@/types/game";
import { parseEnemies } from "@/game/swarm";
import { MITE_COLORS, MITE_FRAMES, drawEnemies, miteSprites, resetMiteSprites, type EnemyContext } from "./enemies";
import { drawFrame } from "./pixelRenderer";

function recorder() {
  const rects: Array<{ x: number; y: number; color: string }> = [];
  const ctx: EnemyContext = {
    fillStyle: "",
    fillRect(x: number, y: number) {
      rects.push({ x, y, color: String(ctx.fillStyle) });
    },
  };
  return { ctx, rects };
}

const mites = (...at: Array<[number, number]>): EnemyList =>
  parseEnemies(at.flatMap(([x, y]) => [1, x, y, 15 << 3]))!;

const pixelsOfAFrame = MITE_FRAMES[0].join("").replace(/\./g, "").length;

describe("drawEnemies", () => {
  it("fills a Mite pixel by pixel, centred on its middle, without a sprite", () => {
    const { ctx, rects } = recorder();

    drawEnemies(ctx, mites([100, 100]), { pixelSize: 5, origin: { x: 0, y: 0 }, timeMs: 0 });

    expect(rects.length).toBe(MITE_FRAMES[0].join("").replace(/\./g, "").length);
    expect(Math.min(...rects.map((rect) => rect.x))).toBe(18);
    expect(Math.min(...rects.map((rect) => rect.y))).toBe(18);
    expect(rects.every((rect) => Object.values(MITE_COLORS).includes(rect.color))).toBe(true);
  });

  it("stamps one sprite made once for each Mite when it can", () => {
    const drawImage = vi.fn();
    const ctx: EnemyContext = { fillStyle: "", fillRect: vi.fn(), drawImage };
    const frames = [{} as CanvasImageSource, {} as CanvasImageSource];

    drawEnemies(ctx, mites([100, 100], [200, 100], [300, 100]), { pixelSize: 5, origin: { x: 0, y: 0 }, timeMs: 0, frames });

    expect(drawImage).toHaveBeenCalledTimes(3);
    expect(ctx.fillRect).not.toHaveBeenCalled();
  });

  it("draws a Mite past the edge of the world where the camera looks across it", () => {
    const { ctx, rects } = recorder();

    drawEnemies(ctx, mites([10, 100]), { pixelSize: 5, origin: { x: 2250, y: 0 }, view: { width: 120, height: 120 }, period: { width: 456, height: 264 }, timeMs: 0 });

    expect(rects.length).toBe(pixelsOfAFrame);
    expect(Math.min(...rects.map((rect) => rect.x))).toBe(6);
  });

  it("leaves out a Mite that is off the canvas", () => {
    const { ctx, rects } = recorder();

    drawEnemies(ctx, mites([1000, 1000]), { pixelSize: 5, origin: { x: 0, y: 0 }, view: { width: 100, height: 100 }, period: { width: 456, height: 264 }, timeMs: 0 });

    expect(rects).toEqual([]);
  });
});

describe("miteSprites", () => {
  it("is none where no canvas can be made", () => {
    resetMiteSprites();
    expect(miteSprites(null)).toBeNull();
  });

  it("draws each frame once", () => {
    resetMiteSprites();
    const make = vi.fn(() => ({ width: 0, height: 0, getContext: () => null }) as unknown as HTMLCanvasElement);

    miteSprites(make);
    miteSprites(make);

    expect(make).toHaveBeenCalledTimes(MITE_FRAMES.length);
    resetMiteSprites();
  });
});

describe("drawFrame and the swarm", () => {
  it("draws the Mites of a survival room, and nothing of them in any other", () => {
    const base = { room: { guid: "r", width: 500, height: 500 }, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null };
    const plain = recorder();
    drawFrame(plain.ctx, base);
    const swarm = recorder();
    drawFrame(swarm.ctx, { ...base, enemies: mites([100, 100]) });

    expect(swarm.rects.length).toBe(plain.rects.length + pixelsOfAFrame);
  });
});
