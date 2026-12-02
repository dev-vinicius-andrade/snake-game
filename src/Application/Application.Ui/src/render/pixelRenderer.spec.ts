import { beforeEach, describe, expect, it } from "vitest";
import type { BossSnapshot, FloatingDamage, FoodSnapshot, GameSnapshot, MazeSnapshot, ShotSnapshot, SnakeSnapshot, VaultSnapshot, ZoneSnapshot } from "@/types/game";
import { mazeLayoutOf } from "./maze";
import {
  BOSS_BAR_GOOD_COLOR,
  ZONE_DANGER_COLOR,
  ZONE_FINAL_COLOR,
  ZONE_RING_COLOR,
  BOSS_BAR_HURT_COLOR,
  BOSS_BAR_LOW_COLOR,
  BOSS_BARREL_COLOR,
  BOSS_BODY_COLOR,
  BOSS_SHOT_COLOR,
  LIGHTNING_EDGE_COLOR,
  LIGHTNING_FLASH_COLOR,
  LIGHTNING_RING_COLOR,
  METEOR_BODY_COLOR,
  SPLASH_LIGHTNING_COLORS,
  SPLASH_METEOR_COLORS,
  METEOR_FLASH_COLOR,
  METEOR_RING_COLOR,
  METEOR_SHADOW_COLOR,
  MINE_ARMED_LIGHT_COLOR,
  MINE_ARMED_LIGHT_OFF_COLOR,
  MINE_ARMING_LIGHT_COLOR,
  MINE_ARMING_LIGHT_OFF_COLOR,
  MINE_BLAST_COLOR,
  MINE_BODY_COLOR,
  MINE_DIM_BODY_COLOR,
  MINE_RING_COLOR,
  MINE_RING_NEAR_COLOR,
  MINE_SPIKE_COLOR,
  BOUNTY_CROWN_COLOR,
  BOUNTY_GEM_COLOR,
  MAZE_PRIZE_GLOW_COLOR,
  MAZE_WALL_COLORS,
  MAZE_WALL_LIGHT_COLOR,
  MAZE_WALL_SHADE_COLOR,
  VAULT_COLORS,
  drawFrame,
  logicalSize,
  type PixelContext,
} from "./pixelRenderer";
import type { MineBlast, MineMark, MineView } from "./mines";
import type { StrikeView } from "./strikes";
import { contrastColor, headColor, shadeColor } from "./segmentColor";

class RecordingContext implements PixelContext {
  fillStyle = "";
  calls: Array<{ style: string; x: number; y: number; w: number; h: number }> = [];
  fillRect(x: number, y: number, w: number, h: number) {
    this.calls.push({ style: this.fillStyle, x, y, w, h });
  }
}

const room = { guid: null, width: 1920, height: 1080 };

function snake(overrides: Partial<SnakeSnapshot> = {}): SnakeSnapshot {
  const path = overrides.path ?? [
    { x: 0, y: 0 },
    { x: 15, y: 0 },
    { x: 30, y: 0 },
  ];
  return {
    guid: "s1",
    connectionId: "c1",
    name: "ana",
    head: path[path.length - 1],
    path,
    isAlive: true,
    isBoosting: false,
    perks: [],
    perkTiers: [],
    autoFire: false,
    foodsEaten: 0,
    score: 0,
    color: { fillColor: "#00ff00", border: "#007700" },
    direction: "right",
    ...overrides,
  };
}

function snapshot(parts: Partial<GameSnapshot> = {}): GameSnapshot {
  return { room, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null, ...parts };
}

const food = (value = 1, x = 100, y = 50): FoodSnapshot => ({
  guid: `f${x}${y}`,
  position: { x, y },
  color: { fillColor: "#ffaa00", border: "#aa7700" },
  value,
  kind: "normal",
});
const shot = (x = 200, y = 100): ShotSnapshot => ({ guid: "sh", position: { x, y }, size: 15 });

describe("logicalSize", () => {
  it("divides the world by the pixel size, rounding up", () => {
    expect(logicalSize({ width: 1920, height: 1080 })).toEqual({ width: 384, height: 216 });
    expect(logicalSize({ width: 1921, height: 1081 })).toEqual({ width: 385, height: 217 });
  });

  it("honours a custom pixel size", () => {
    expect(logicalSize({ width: 100, height: 50 }, 10)).toEqual({ width: 10, height: 5 });
  });
});

describe("drawFrame", () => {
  let ctx: RecordingContext;
  beforeEach(() => {
    ctx = new RecordingContext();
  });

  it("clears the whole logical canvas first", () => {
    drawFrame(ctx, snapshot());

    expect(ctx.calls[0]).toEqual({ style: "#16161d", x: 0, y: 0, w: 384, h: 216 });
  });

  it("uses a custom background", () => {
    drawFrame(ctx, snapshot(), { backgroundColor: "#000000" });

    expect(ctx.calls[0].style).toBe("#000000");
  });

  it("draws every segment as a 3x3 pixel block snapped to the pixel grid", () => {
    drawFrame(ctx, snapshot({ snakes: [snake()] }));

    // Segments are centred on their world points: a 3-pixel block (15 world units) at (0,0) starts at pixel (-2,-2).
    const blocks = ctx.calls.slice(1).filter((call) => call.w === 3).map(({ x, y, w, h }) => ({ x, y, w, h }));
    expect(blocks).toEqual([
      { x: -2, y: -2, w: 3, h: 3 },
      { x: 1, y: -2, w: 3, h: 3 },
      { x: 4, y: -2, w: 3, h: 3 },
    ]);
  });

  it("snaps fractional world positions down to the grid", () => {
    drawFrame(ctx, snapshot({ snakes: [snake({ path: [{ x: 503.75, y: 99.9 }] })] }));

    // Centred: (503.75 - 7.5) / 5 = 99.25 → floor 99; (99.9 - 7.5) / 5 = 18.48 → floor 18.
    expect(ctx.calls[1]).toMatchObject({ x: 99, y: 18 });
  });

  it("colours body segments in the colour of the snake, every other one darker, and the head in its own colour", () => {
    drawFrame(ctx, snapshot({ snakes: [snake()] }));

    const styles = ctx.calls.slice(1).filter((call) => call.w === 3).map((call) => call.style);
    // Every other segment, counting from the head, is a little darker so the body shows its segments.
    expect(styles).toEqual(["#00ff00", shadeColor("#00ff00", 0.82), headColor("#00ff00")]);
  });

  it("draws a snake that was hit like any other: its mass is its life, and nothing on it turns red or cracks", () => {
    drawFrame(ctx, snapshot({ snakes: [snake()] }));

    expect(ctx.calls.filter((call) => call.w === 1 && call.style === shadeColor(headColor("#00ff00"), 0.4))).toEqual([]);
    expect(ctx.calls.some((call) => call.style === "#ff2a2a")).toBe(false);
  });

  it("makes the head differ from the body even when the server sends the same fill and border", () => {
    drawFrame(ctx, snapshot({ snakes: [snake({ color: { fillColor: "#3366ff", border: "#3366ff" } })] }));

    const [body, , head] = ctx.calls.slice(1).filter((call) => call.w === 3).map((call) => call.style);
    expect(head).not.toBe(body);
  });

  it("draws the head last so it stays on top", () => {
    drawFrame(ctx, snapshot({ snakes: [snake()] }));

    // Head at world (30,0), centred: (30-7.5)/5 = 4.5 → floor 4.
    const blocks = ctx.calls.filter((call) => call.w === 3);
    expect(blocks[blocks.length - 1]).toMatchObject({ x: 4, style: headColor("#00ff00") });
  });

  it("does not draw dead snakes", () => {
    drawFrame(ctx, snapshot({ snakes: [snake({ isAlive: false })] }));

    expect(ctx.calls).toHaveLength(1);
  });

  it("draws small food as 2x2 and big food as 3x3", () => {
    drawFrame(ctx, snapshot({ foods: [food(1, 100, 50), food(5, 200, 50)] }));

    expect(ctx.calls[1]).toEqual({ style: "#ffaa00", x: 20, y: 10, w: 2, h: 2 });
    expect(ctx.calls[2]).toEqual({ style: "#ffaa00", x: 40, y: 10, w: 3, h: 3 });
  });

  it("draws shots as white 2x2 blocks", () => {
    drawFrame(ctx, snapshot({ shots: [shot(200, 100)] }));

    expect(ctx.calls[1]).toEqual({ style: "#ffffff", x: 40, y: 20, w: 2, h: 2 });
  });

  describe("prize", () => {
    const prize = (x = 100, y = 50): FoodSnapshot => ({ ...food(20, x, y), kind: "prize" });

    it("is a 5x5 gold block, bigger than any food", () => {
      drawFrame(ctx, snapshot({ foods: [prize(100, 50)] }), { timeMs: 0 });

      const block = ctx.calls.find((call) => call.w === 5 && call.h === 5);
      expect(block).toMatchObject({ x: 20, y: 10 });
    });

    it("has a bright heart in the middle", () => {
      drawFrame(ctx, snapshot({ foods: [prize(100, 50)] }), { timeMs: 0 });

      expect(ctx.calls.find((call) => call.x === 22 && call.y === 12 && call.w === 1)?.style).toBe("#ffffff");
    });

    it("is in the colour of its kind: a darker ring and a lighter glow", () => {
      const pink: FoodSnapshot = { ...prize(100, 50), color: { fillColor: "#ff00aa", border: "#ff00aa" } };

      drawFrame(ctx, snapshot({ foods: [pink] }), { timeMs: 0 });

      expect(ctx.calls.find((call) => call.w === 5 && call.h === 5)?.style).toBe(shadeColor("#ff00aa", 0.7));
      expect(ctx.calls.filter((call) => call.w === 1 && call.style === "#ff00aa").length).toBeGreaterThan(5);
    });

    it("glows: the gold changes with time", () => {
      const first = new RecordingContext();
      const later = new RecordingContext();

      drawFrame(first, snapshot({ foods: [prize()] }), { timeMs: 0 });
      drawFrame(later, snapshot({ foods: [prize()] }), { timeMs: 400 });

      expect(later.calls).not.toEqual(first.calls);
    });

    it("does not make ordinary food glow", () => {
      const first = new RecordingContext();
      const later = new RecordingContext();

      drawFrame(first, snapshot({ foods: [food(5)] }), { timeMs: 0 });
      drawFrame(later, snapshot({ foods: [food(5)] }), { timeMs: 400 });

      expect(later.calls).toEqual(first.calls);
    });
  });

  describe("damage numbers", () => {
    const damage = (overrides: Partial<FloatingDamage> = {}): FloatingDamage => ({
      shooterGuid: "s1",
      targetGuid: "other",
      x: 100,
      y: 50,
      damage: 23,
      kind: "hit",
      bornMs: 1000,
      ...overrides,
    });

    it("draws the number in the colour of who it is for, over everything else", () => {
      drawFrame(ctx, snapshot({ snakes: [snake()] }), { selfGuid: "s1", timeMs: 1100, damage: [damage()] });

      const gold = ctx.calls.filter((call) => call.style === "#ffd23f" && call.w === 1 && call.h === 1);
      expect(gold.length).toBeGreaterThan(8);
      expect(ctx.calls.indexOf(gold[0])).toBeGreaterThan(ctx.calls.findIndex((call) => call.w === 3));
    });

    it("moves up as time goes by", () => {
      const early = new RecordingContext();
      const late = new RecordingContext();

      drawFrame(early, snapshot(), { selfGuid: "s1", timeMs: 1000, damage: [damage()] });
      drawFrame(late, snapshot(), { selfGuid: "s1", timeMs: 1400, damage: [damage()] });

      const top = (context: RecordingContext) => Math.min(...context.calls.filter((call) => call.style === "#ffd23f").map((call) => call.y));
      expect(top(late)).toBeLessThan(top(early));
    });

    it("is gone once its time is up", () => {
      drawFrame(ctx, snapshot(), { selfGuid: "s1", timeMs: 5000, damage: [damage()] });

      expect(ctx.calls.filter((call) => call.style === "#ffd23f")).toHaveLength(0);
    });

    it("draws nothing without a clock, so a still frame stays still", () => {
      drawFrame(ctx, snapshot(), { selfGuid: "s1", damage: [damage()] });

      expect(ctx.calls.filter((call) => call.style === "#ffd23f")).toHaveLength(0);
    });
  });

  it("draws foods, then shots, then snakes", () => {
    drawFrame(ctx, snapshot({ foods: [food()], shots: [shot()], snakes: [snake()] }));

    const styles = ctx.calls.slice(1).map((call) => call.style);
    expect(styles[0]).toBe("#ffaa00");
    expect(styles[1]).toBe("#ffffff");
    expect(styles[2]).toBe("#00ff00");
  });

  it("draws the own snake after the others", () => {
    const mine = snake({ guid: "me", color: { fillColor: "#0000ff", border: "#000077" } });
    const other = snake({ guid: "other", path: [{ x: 600, y: 600 }] });

    drawFrame(ctx, snapshot({ snakes: [mine, other] }), { selfGuid: "me" });

    const blocks = ctx.calls.filter((call) => call.w === 3);
    expect(blocks[blocks.length - 1].style).toBe(headColor("#0000ff"));
  });

  describe("lightning", () => {
    const centre = { x: 500, y: 400 };
    const at = (call: { x: number; y: number }) => ({ x: call.x * 5, y: call.y * 5 });
    const distance = (call: { x: number; y: number }) => Math.hypot(at(call).x - centre.x, at(call).y - centre.y);
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);

    it("draws nothing for lightning without a view", () => {
      drawFrame(ctx, snapshot());

      expect(ctx.calls).toHaveLength(1);
    });

    it("marks where the strike will reach, and grows a ring toward it", () => {
      drawFrame(ctx, snapshot(), { strikes: { rings: [{ kind: "lightning", center: centre, radius: 90, progress: 0.5 }], flashes: [], splashes: [] }, timeMs: 0 });

      const edge = styled(LIGHTNING_EDGE_COLOR);
      const ring = styled(LIGHTNING_RING_COLOR);
      expect(edge.length).toBeGreaterThan(20);
      expect(ring.length).toBeGreaterThan(10);
      edge.forEach((call) => expect(Math.abs(distance(call) - 90)).toBeLessThanOrEqual(8));
      ring.forEach((call) => expect(Math.abs(distance(call) - 45)).toBeLessThanOrEqual(8));
      expect(edge.every((call) => call.w === 1 && call.h === 1)).toBe(true);
    });

    it("flickers between yellow and white when the strike is close", () => {
      const close: StrikeView = { rings: [{ kind: "lightning", center: centre, radius: 90, progress: 0.95 }], flashes: [], splashes: [] };

      drawFrame(ctx, snapshot(), { strikes: close, timeMs: 0 });
      expect(styled(LIGHTNING_RING_COLOR).length).toBeGreaterThan(0);
      expect(styled(LIGHTNING_FLASH_COLOR)).toHaveLength(0);

      ctx.calls = [];
      drawFrame(ctx, snapshot(), { strikes: close, timeMs: 100 });
      expect(styled(LIGHTNING_FLASH_COLOR).length).toBeGreaterThan(0);
      expect(styled(LIGHTNING_RING_COLOR)).toHaveLength(0);
    });

    it("fills the struck circle with a flash that thins out as it ages", () => {
      drawFrame(ctx, snapshot(), { strikes: { rings: [], splashes: [], flashes: [{ kind: "lightning", center: centre, radius: 90, age: 0 }] } });
      const fresh = styled(LIGHTNING_FLASH_COLOR).length;
      ctx.calls = [];
      drawFrame(ctx, snapshot(), { strikes: { rings: [], splashes: [], flashes: [{ kind: "lightning", center: centre, radius: 90, age: 0.6 }] } });
      const fading = ctx.calls.slice(1).length;

      expect(fresh).toBeGreaterThan(Math.PI * 18 * 18 * 0.9);
      expect(fading).toBeGreaterThan(0);
      expect(fading).toBeLessThan(fresh);
    });

    it("draws the warning under the snakes and the flash over them", () => {
      drawFrame(ctx, snapshot({ snakes: [snake({ path: [{ x: 500, y: 400 }] })] }), {
        strikes: { rings: [{ kind: "lightning", center: centre, radius: 90, progress: 0.5 }], flashes: [{ kind: "lightning", center: centre, radius: 90, age: 0 }], splashes: [] },
        timeMs: 0,
      });

      const styles = ctx.calls.map((call) => call.style);
      const head = styles.lastIndexOf(headColor("#00ff00"));
      expect(styles.indexOf(LIGHTNING_EDGE_COLOR)).toBeLessThan(head);
      expect(styles.lastIndexOf(LIGHTNING_FLASH_COLOR)).toBeGreaterThan(head);
    });
  });

  describe("splashes", () => {
    const view = (age: number, kind: "lightning" | "meteor" = "lightning"): StrikeView => ({
      rings: [],
      flashes: [],
      splashes: [{ kind, center: { x: 500, y: 400 }, age, seed: 3 }],
    });
    const colours = (list: readonly string[]) => ctx.calls.filter((call) => list.includes(call.style));

    it("throws bits of light from the body that was struck, in the colours of lightning", () => {
      drawFrame(ctx, snapshot(), { strikes: view(0.3) });

      expect(colours(SPLASH_LIGHTNING_COLORS).length).toBeGreaterThanOrEqual(8);
      expect(colours(SPLASH_METEOR_COLORS.filter((colour) => !SPLASH_LIGHTNING_COLORS.includes(colour)))).toHaveLength(0);
    });

    it("throws burning bits for a meteor", () => {
      drawFrame(ctx, snapshot(), { strikes: view(0.3, "meteor") });

      expect(colours(SPLASH_METEOR_COLORS.filter((colour) => !SPLASH_LIGHTNING_COLORS.includes(colour))).length).toBeGreaterThanOrEqual(8);
    });

    it("draws a bright blob where it starts, and the bits spread as it ages", () => {
      drawFrame(ctx, snapshot(), { strikes: view(0) });
      const early = colours(SPLASH_LIGHTNING_COLORS).filter((call) => call.w === 2).length;
      const spreadAt = (age: number) => {
        ctx.calls = [];
        drawFrame(ctx, snapshot(), { strikes: view(age) });
        return Math.max(...colours(SPLASH_LIGHTNING_COLORS).map((call) => Math.hypot(call.x * 5 - 500, call.y * 5 - 400)));
      };

      expect(early).toBeGreaterThan(0);
      expect(spreadAt(0.6)).toBeGreaterThan(spreadAt(0.1));
    });

    it("draws nothing without splashes", () => {
      drawFrame(ctx, snapshot(), { strikes: { rings: [], flashes: [], splashes: [] } });

      expect(ctx.calls).toHaveLength(1);
    });
  });

  describe("meteors", () => {
    const centre = { x: 500, y: 400 };
    const rain = (progress: number) => ({ rings: [{ kind: "meteor" as const, center: centre, radius: 130, progress }], flashes: [], splashes: [] });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);
    const world = (call: { x: number; y: number }) => ({ x: call.x * 5, y: call.y * 5 });
    const area = (calls: Array<{ w: number; h: number }>) => calls.reduce((sum, call) => sum + call.w * call.h, 0);

    it("throws a shadow on the ground over the impact circle, in dark stripes that stay inside it", () => {
      drawFrame(ctx, snapshot(), { strikes: rain(0.2), timeMs: 0 });

      const shadow = styled(METEOR_SHADOW_COLOR);
      expect(shadow.length).toBeGreaterThan(10);
      expect(shadow.every((call) => call.h === 1)).toBe(true);
      shadow.forEach((call) => {
        const left = world({ x: call.x, y: call.y });
        const right = world({ x: call.x + call.w, y: call.y });
        expect(Math.hypot(left.x - centre.x, left.y - centre.y)).toBeLessThanOrEqual(130 + 8);
        expect(Math.hypot(right.x - centre.x, right.y - centre.y)).toBeLessThanOrEqual(130 + 8);
      });
    });

    it("grows a ring in its own colours toward the edge of the shadow", () => {
      drawFrame(ctx, snapshot(), { strikes: rain(0.5), timeMs: 0 });

      const ring = styled(METEOR_RING_COLOR);
      expect(ring.length).toBeGreaterThan(10);
      ring.forEach((call) => expect(Math.abs(Math.hypot(world(call).x - centre.x, world(call).y - centre.y) - 65)).toBeLessThanOrEqual(8));
      expect(styled(LIGHTNING_RING_COLOR)).toHaveLength(0);
    });

    it("lets the meteor fall from above onto the marked spot", () => {
      drawFrame(ctx, snapshot(), { strikes: rain(0.1), timeMs: 0 });
      const early = styled(METEOR_BODY_COLOR)[0];
      ctx.calls = [];
      drawFrame(ctx, snapshot(), { strikes: rain(0.9), timeMs: 0 });
      const late = styled(METEOR_BODY_COLOR)[0];

      expect(early.y).toBeLessThan(late.y);
      expect(Math.hypot(world(late).x - centre.x, world(late).y - centre.y)).toBeLessThan(Math.hypot(world(early).x - centre.x, world(early).y - centre.y));
    });

    it("leaves a streak behind the falling meteor", () => {
      drawFrame(ctx, snapshot(), { strikes: rain(0.5), timeMs: 0 });

      const distinct = new Set(ctx.calls.slice(1).filter((call) => call.w === 3 || call.w === 2).map((call) => call.style));
      expect(distinct.size).toBeGreaterThanOrEqual(2);
    });

    it("has landed when the progress is full: no meteor left in the air", () => {
      drawFrame(ctx, snapshot(), { strikes: rain(1), timeMs: 0 });

      expect(styled(METEOR_BODY_COLOR)).toHaveLength(0);
    });

    it("flashes in fire colours where it lands, thinning out as it ages", () => {
      const flash = (age: number) => ({ rings: [], splashes: [], flashes: [{ kind: "meteor" as const, center: centre, radius: 130, age }] });
      drawFrame(ctx, snapshot(), { strikes: flash(0) });
      const fresh = area(styled(METEOR_FLASH_COLOR));
      ctx.calls = [];
      drawFrame(ctx, snapshot(), { strikes: flash(0.6) });

      expect(fresh).toBeGreaterThan(Math.PI * 26 * 26 * 0.9);
      const fading = area(ctx.calls.slice(1));
      expect(fading).toBeGreaterThan(0);
      expect(fading).toBeLessThan(fresh);
      expect(styled(LIGHTNING_FLASH_COLOR)).toHaveLength(0);
    });

    it("draws a storm of many warnings", () => {
      const view = { rings: [0, 1, 2, 3].map((index) => ({ kind: "lightning" as const, center: { x: 100 + index * 300, y: 400 }, radius: 90, progress: 0.5 })), flashes: [], splashes: [] };

      drawFrame(ctx, snapshot(), { strikes: view, timeMs: 0 });

      expect(styled(LIGHTNING_RING_COLOR).length).toBeGreaterThan(40);
    });
  });

  describe("safe zone", () => {
    const zone = (overrides: Partial<ZoneSnapshot> = {}): ZoneSnapshot => ({
      position: { x: 960, y: 540 },
      radius: 300,
      finalRadius: 160,
      phase: "closing",
      msLeft: 10000,
      ...overrides,
    });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);
    const distance = (call: { x: number; y: number }) => Math.hypot(call.x * 5 - 960, call.y * 5 - 540);

    it("draws nothing without a zone", () => {
      drawFrame(ctx, snapshot());

      expect(styled(ZONE_RING_COLOR)).toHaveLength(0);
      expect(styled(ZONE_FINAL_COLOR)).toHaveLength(0);
    });

    it("only marks the safe spot while it warns: a dashed circle at the final radius, no ring and no danger", () => {
      drawFrame(ctx, snapshot({ zone: zone({ phase: "warning", radius: 700 }) }), { timeMs: 0 });

      const marks = styled(ZONE_FINAL_COLOR);
      expect(marks.length).toBeGreaterThan(20);
      marks.forEach((call) => expect(Math.abs(distance(call) - 160)).toBeLessThanOrEqual(8));
      expect(styled(ZONE_RING_COLOR)).toHaveLength(0);
      expect(styled(ZONE_DANGER_COLOR)).toHaveLength(0);
    });

    it("draws the edge of the zone while it closes, with the final circle inside it", () => {
      drawFrame(ctx, snapshot({ zone: zone() }), { timeMs: 0 });

      const ring = styled(ZONE_RING_COLOR);
      expect(ring.length).toBeGreaterThan(100);
      ring.forEach((call) => expect(Math.abs(distance(call) - 300)).toBeLessThanOrEqual(8));
      expect(styled(ZONE_FINAL_COLOR).length).toBeGreaterThan(20);
    });

    it("tints the ground just outside the edge as danger, in dots, and never inside", () => {
      drawFrame(ctx, snapshot({ zone: zone() }), { timeMs: 0 });

      const danger = styled(ZONE_DANGER_COLOR);
      expect(danger.length).toBeGreaterThan(100);
      danger.forEach((call) => {
        expect(distance(call)).toBeGreaterThan(300);
        expect(distance(call)).toBeLessThan(300 + 40);
      });
    });

    it("keeps the edge at the final radius while it holds, and needs no second circle", () => {
      drawFrame(ctx, snapshot({ zone: zone({ phase: "holding", radius: 160 }) }), { timeMs: 0 });

      const ring = styled(ZONE_RING_COLOR);
      expect(ring.length).toBeGreaterThan(20);
      ring.forEach((call) => expect(Math.abs(distance(call) - 160)).toBeLessThanOrEqual(8));
    });

    it("draws the zone under the snakes", () => {
      drawFrame(ctx, snapshot({ zone: zone(), snakes: [snake({ path: [{ x: 960, y: 240 }] })] }), { timeMs: 0 });

      const styles = ctx.calls.map((call) => call.style);
      expect(styles.lastIndexOf(ZONE_RING_COLOR)).toBeLessThan(styles.lastIndexOf(headColor("#00ff00")));
    });
  });

  describe("boss", () => {
    const turret = (overrides: Partial<BossSnapshot> = {}): BossSnapshot => ({
      guid: "b1",
      position: { x: 800, y: 400 },
      size: 60,
      hpRatio: 1,
      angle: 0,
      arms: 4,
      ...overrides,
    });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);

    it("draws the body as a square as big as the boss, on the pixel grid", () => {
      drawFrame(ctx, snapshot({ boss: turret() }));

      expect(styled(BOSS_BODY_COLOR)).toContainEqual({ style: BOSS_BODY_COLOR, x: 154, y: 74, w: 12, h: 12 });
    });

    it("draws its barrels over the body, reaching past it", () => {
      drawFrame(ctx, snapshot({ boss: turret({ arms: 4, angle: 0 }) }));

      const barrels = styled(BOSS_BARREL_COLOR);
      expect(barrels.length).toBeGreaterThan(12);
      expect(Math.max(...barrels.map((call) => call.x))).toBeGreaterThan(166);
      expect(ctx.calls.indexOf(styled(BOSS_BARREL_COLOR)[0])).toBeGreaterThan(ctx.calls.indexOf(styled(BOSS_BODY_COLOR)[0]));
    });

    it("shows a hit point bar above it as wide as what is left, green, then amber, then red", () => {
      const width = (hpRatio: number, style: string) => {
        ctx.calls = [];
        drawFrame(ctx, snapshot({ boss: turret({ hpRatio }) }));
        return Math.max(0, ...styled(style).map((call) => call.w));
      };

      expect(width(0.9, BOSS_BAR_GOOD_COLOR)).toBe(11);
      expect(width(0.4, BOSS_BAR_HURT_COLOR)).toBe(5);
      expect(width(0.1, BOSS_BAR_LOW_COLOR)).toBe(2);
      expect(width(0.9, BOSS_BAR_LOW_COLOR)).toBe(0);
    });

    it("keeps the bar above the body", () => {
      drawFrame(ctx, snapshot({ boss: turret() }));

      expect(Math.max(...styled(BOSS_BAR_GOOD_COLOR).map((call) => call.y))).toBeLessThan(74);
    });

    it("draws the shots of the boss in their own colour and the others in white", () => {
      drawFrame(ctx, snapshot({ boss: turret(), shots: [{ guid: "s1", position: { x: 100, y: 50 }, size: 15, ownerGuid: "b1" }, shot(300, 150)] }));

      expect(styled(BOSS_SHOT_COLOR)).toEqual([{ style: BOSS_SHOT_COLOR, x: 20, y: 10, w: 2, h: 2 }]);
      expect(ctx.calls).toContainEqual({ style: "#ffffff", x: 60, y: 30, w: 2, h: 2 });
    });

    it("draws the boss under the snakes", () => {
      drawFrame(ctx, snapshot({ boss: turret(), snakes: [snake({ path: [{ x: 800, y: 400 }] })] }));

      const styles = ctx.calls.map((call) => call.style);
      expect(styles.lastIndexOf(BOSS_BODY_COLOR)).toBeLessThan(styles.lastIndexOf(headColor("#00ff00")));
    });

    it("draws nothing without a boss", () => {
      drawFrame(ctx, snapshot());

      expect(styled(BOSS_BODY_COLOR)).toHaveLength(0);
    });
  });

  describe("vault", () => {
    const safe = (overrides: Partial<VaultSnapshot> = {}): VaultSnapshot => ({
      guid: "v1",
      position: { x: 800, y: 400 },
      size: 60,
      hpRatio: 1,
      msLeft: 60000,
      ...overrides,
    });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);

    it("draws a safe as big as the vault, on the pixel grid: an outline, a gold dial in the middle and hinges on the left", () => {
      drawFrame(ctx, snapshot({ vault: safe() }));

      // 60 units at 5 a pixel is 12 pixels, from 770 / 5 = 154 to 165.
      expect(styled(VAULT_COLORS.e)).toContainEqual({ style: VAULT_COLORS.e, x: 154, y: 74, w: 1, h: 1 });
      expect(styled(VAULT_COLORS.e)).toContainEqual({ style: VAULT_COLORS.e, x: 165, y: 85, w: 1, h: 1 });
      expect(styled(VAULT_COLORS.c)).toContainEqual({ style: VAULT_COLORS.c, x: 159, y: 79, w: 1, h: 1 });
      expect(styled(VAULT_COLORS.d)).toHaveLength(12);
      expect(styled(VAULT_COLORS.h)).toEqual([
        { style: VAULT_COLORS.h, x: 154, y: 77, w: 1, h: 1 },
        { style: VAULT_COLORS.h, x: 154, y: 82, w: 1, h: 1 },
      ]);
      expect(ctx.calls.filter((call) => call.x >= 154 && call.x <= 165 && call.y >= 74 && call.y <= 85 && call.w === 1)).toHaveLength(144);
    });

    it("looks nothing like the turret: none of its colours", () => {
      drawFrame(ctx, snapshot({ vault: safe() }));

      for (const color of [BOSS_BODY_COLOR, BOSS_BARREL_COLOR]) expect(styled(color)).toHaveLength(0);
    });

    it("shows a hit point bar above it like the turret's, green, then amber, then red", () => {
      const width = (hpRatio: number, style: string) => {
        ctx.calls = [];
        drawFrame(ctx, snapshot({ vault: safe({ hpRatio }) }));
        return Math.max(0, ...styled(style).map((call) => call.w));
      };

      expect(width(0.9, BOSS_BAR_GOOD_COLOR)).toBe(11);
      expect(width(0.4, BOSS_BAR_HURT_COLOR)).toBe(5);
      expect(width(0.1, BOSS_BAR_LOW_COLOR)).toBe(2);
      expect(Math.max(...styled(BOSS_BAR_LOW_COLOR).map((call) => call.y))).toBeLessThan(74);
    });

    it("draws the vault under the snakes and the shots", () => {
      drawFrame(ctx, snapshot({ vault: safe(), shots: [shot(800, 400)], snakes: [snake({ path: [{ x: 800, y: 400 }] })] }));

      const styles = ctx.calls.map((call) => call.style);
      expect(styles.lastIndexOf(VAULT_COLORS.c)).toBeLessThan(styles.lastIndexOf(headColor("#00ff00")));
      expect(styles.lastIndexOf(VAULT_COLORS.c)).toBeLessThan(styles.lastIndexOf("#ffffff"));
    });

    it("draws nothing without a vault, as from a server that sends none", () => {
      drawFrame(ctx, snapshot());
      drawFrame(ctx, snapshot({ vault: null }));

      expect(styled(VAULT_COLORS.d)).toHaveLength(0);
    });
  });

  describe("maze", () => {
    const maze: MazeSnapshot = { position: { x: 300, y: 200 }, columns: 6, rows: 5, corridor: 3, twistiness: 50, seed: 12345, unit: 15, msLeft: 60000 };
    const layout = mazeLayoutOf(maze);
    const wallCount = layout.toAscii().join("").split("#").length - 1;
    const walls = () => ctx.calls.filter((call) => MAZE_WALL_COLORS.includes(call.style));

    it("draws nothing for a room without a maze", () => {
      drawFrame(ctx, snapshot(), { timeMs: 0 });

      expect(walls()).toEqual([]);
      expect(ctx.calls.filter((call) => call.style === MAZE_WALL_LIGHT_COLOR || call.style === MAZE_WALL_SHADE_COLOR)).toEqual([]);
    });

    it("draws one block of stone for every wall block, a block being a head size (3 pixels)", () => {
      drawFrame(ctx, snapshot({ maze }), { timeMs: 0 });

      expect(walls()).toHaveLength(wallCount);
      walls().forEach((call) => expect([call.w, call.h]).toEqual([3, 3]));
    });

    it("puts the first block at the corner of the maze, in pixels (300 / 5, 200 / 5)", () => {
      drawFrame(ctx, snapshot({ maze }), { timeMs: 0 });

      expect(walls()).toContainEqual(expect.objectContaining({ x: 60, y: 40 }));
    });

    it("lights the top of a wall that has floor above it and shades the bottom of one with floor below", () => {
      drawFrame(ctx, snapshot({ maze }), { timeMs: 0 });

      const lit = ctx.calls.filter((call) => call.style === MAZE_WALL_LIGHT_COLOR);
      const shaded = ctx.calls.filter((call) => call.style === MAZE_WALL_SHADE_COLOR);
      expect(lit.length).toBeGreaterThan(0);
      expect(shaded.length).toBeGreaterThan(0);
      lit.forEach((call) => expect([call.w, call.h]).toEqual([3, 1]));
      // The top row of the maze is lit from above: a row of light along y = 40.
      expect(lit).toContainEqual(expect.objectContaining({ x: 60, y: 40 }));
    });

    it("draws only what the camera shows when there is a view", () => {
      drawFrame(ctx, snapshot({ maze }), { timeMs: 0, origin: { x: 295, y: 195 }, view: { width: 10, height: 10 } });

      expect(walls().length).toBeGreaterThan(0);
      expect(walls().length).toBeLessThan(wallCount / 4);
    });

    it("lets the prize glow gold, over the floor", () => {
      const colors = new Set([0, 200, 400, 600].flatMap((timeMs) => {
        ctx.calls = [];
        drawFrame(ctx, snapshot({ maze }), { timeMs });
        return ctx.calls.map((call) => call.style);
      }));

      expect(colors.has(MAZE_PRIZE_GLOW_COLOR)).toBe(true);
    });
  });

  describe("mines", () => {
    const mark = (armed = true, center = { x: 500, y: 400 }): MineMark => ({ center, radius: 60, armed });
    const mines = (marks: MineMark[], blasts: MineBlast[] = []): MineView => ({ mines: marks, blasts });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);
    const distance = (call: { x: number; y: number }) => Math.hypot(call.x * 5 - 500, call.y * 5 - 400);
    const area = (calls: Array<{ w: number; h: number }>) => calls.reduce((sum, call) => sum + call.w * call.h, 0);
    /** The colours drawn at every moment of a few blinks. */
    const colorsOver = (view: MineView, parts: Partial<GameSnapshot> = {}) =>
      new Set(
        [0, 100, 200, 300, 400, 500, 600, 700, 800].flatMap((timeMs) => {
          ctx.calls = [];
          drawFrame(ctx, snapshot(parts), { mines: view, timeMs });
          return ctx.calls.map((call) => call.style);
        })
      );

    it("draws a dark body with spikes round it, on the spot of the mine", () => {
      drawFrame(ctx, snapshot(), { mines: mines([mark()]), timeMs: 0 });

      const body = styled(MINE_BODY_COLOR);
      const spikes = styled(MINE_SPIKE_COLOR);
      expect(body.length).toBeGreaterThanOrEqual(6);
      expect(spikes.length).toBeGreaterThanOrEqual(6);
      [...body, ...spikes].forEach((call) => expect(distance(call)).toBeLessThanOrEqual(15));
    });

    it("blinks a red light on an armed mine", () => {
      const colors = colorsOver(mines([mark()]));

      expect(colors.has(MINE_ARMED_LIGHT_COLOR)).toBe(true);
      expect(colors.has(MINE_ARMED_LIGHT_OFF_COLOR)).toBe(true);
    });

    it("draws a mine that is not armed yet grey and dim, blinking, without the red light", () => {
      const colors = colorsOver(mines([mark(false)]));

      expect(colors.has(MINE_ARMED_LIGHT_COLOR)).toBe(false);
      expect(colors.has(MINE_BODY_COLOR)).toBe(false);
      expect(colors.has(MINE_DIM_BODY_COLOR)).toBe(true);
      expect(colors.has(MINE_ARMING_LIGHT_COLOR)).toBe(true);
      expect(colors.has(MINE_ARMING_LIGHT_OFF_COLOR)).toBe(true);
    });

    it("always marks the blast with a faint dashed ring", () => {
      drawFrame(ctx, snapshot(), { mines: mines([mark()]), timeMs: 0 });

      const ring = styled(MINE_RING_COLOR);
      expect(ring.length).toBeGreaterThan(10);
      ring.forEach((call) => expect(Math.abs(distance(call) - 60)).toBeLessThanOrEqual(8));
    });

    it("turns the ring of an armed mine to danger when a snake's head is near it", () => {
      const near = { snakes: [snake({ path: [{ x: 590, y: 392.5 }] })] };
      drawFrame(ctx, snapshot(near), { mines: mines([mark()]), timeMs: 0 });

      expect(styled(MINE_RING_NEAR_COLOR).length).toBeGreaterThan(10);
      expect(styled(MINE_RING_COLOR)).toHaveLength(0);

      ctx.calls = [];
      drawFrame(ctx, snapshot(near), { mines: mines([mark(false)]), timeMs: 0 });
      expect(styled(MINE_RING_NEAR_COLOR)).toHaveLength(0);
    });

    it("blows up over the blast radius, thinning out as it ages", () => {
      const blast = (age: number) => mines([], [{ center: { x: 500, y: 400 }, radius: 60, age }]);
      drawFrame(ctx, snapshot(), { mines: blast(0) });
      const fresh = area(styled(MINE_BLAST_COLOR));
      ctx.calls = [];
      drawFrame(ctx, snapshot(), { mines: blast(0.6) });

      expect(fresh).toBeGreaterThan(Math.PI * 12 * 12 * 0.9);
      const fading = area(ctx.calls.slice(1));
      expect(fading).toBeGreaterThan(0);
      expect(fading).toBeLessThan(fresh);
    });

    it("draws mines under the snakes and the blast over them", () => {
      const parts = { snakes: [snake({ path: [{ x: 500, y: 400 }] })] };
      drawFrame(ctx, snapshot(parts), { mines: mines([mark()], [{ center: { x: 500, y: 400 }, radius: 60, age: 0 }]), timeMs: 0 });

      const styles = ctx.calls.map((call) => call.style);
      const head = styles.lastIndexOf(headColor("#00ff00"));
      expect(styles.lastIndexOf(MINE_BODY_COLOR)).toBeLessThan(head);
      expect(styles.lastIndexOf(MINE_BLAST_COLOR)).toBeGreaterThan(head);
    });

    it("draws nothing without mines", () => {
      drawFrame(ctx, snapshot(), { timeMs: 0 });

      expect(styled(MINE_BODY_COLOR)).toHaveLength(0);
      expect(styled(MINE_RING_COLOR)).toHaveLength(0);
    });
  });

  describe("bounty", () => {
    const wanted = (guid = "s1", x = 500) => snake({ guid, path: [{ x, y: 400 }] });
    const styled = (style: string) => ctx.calls.filter((call) => call.style === style);

    it("puts a crown above the head of the wanted snake, centred on it", () => {
      drawFrame(ctx, snapshot({ snakes: [wanted()], bounty: { guid: "s1", msLeft: 9000, rewardMass: 150 } }), { timeMs: 0 });

      const crown = styled(BOUNTY_CROWN_COLOR);
      expect(crown.length).toBeGreaterThan(10);
      // Head centred at (500,400): corner pixel (98,78). Crown sits above and centred on that block.
      crown.forEach((call) => {
        expect(call.y).toBeLessThan(78);
        expect(call.y).toBeGreaterThanOrEqual(68);
        expect(Math.abs(call.x + 0.5 - 99.5)).toBeLessThanOrEqual(3.5);
      });
      expect(styled(BOUNTY_GEM_COLOR).length).toBeGreaterThan(0);
    });

    it("marks only the wanted snake", () => {
      drawFrame(ctx, snapshot({ snakes: [wanted("a", 200), wanted("b", 1000)], bounty: { guid: "b", msLeft: 9000, rewardMass: 150 } }), { timeMs: 0 });

      styled(BOUNTY_CROWN_COLOR).forEach((call) => expect(call.x).toBeGreaterThan(190));
    });

    it("bobs up and down", () => {
      const parts = { snakes: [wanted()], bounty: { guid: "s1", msLeft: 9000, rewardMass: 150 } };
      const top = (timeMs: number) => {
        ctx.calls = [];
        drawFrame(ctx, snapshot(parts), { timeMs });
        return Math.min(...styled(BOUNTY_CROWN_COLOR).map((call) => call.y));
      };

      expect(new Set([0, 200, 400, 600, 800].map(top)).size).toBe(2);
    });

    it("draws the crown over the snakes", () => {
      drawFrame(ctx, snapshot({ snakes: [wanted()], bounty: { guid: "s1", msLeft: 9000, rewardMass: 150 } }), { timeMs: 0 });

      const styles = ctx.calls.map((call) => call.style);
      expect(styles.indexOf(BOUNTY_CROWN_COLOR)).toBeGreaterThan(styles.lastIndexOf(headColor("#00ff00")));
    });

    it("draws no crown without a bounty, or when the wanted snake is dead", () => {
      drawFrame(ctx, snapshot({ snakes: [wanted()] }), { timeMs: 0 });
      drawFrame(ctx, snapshot({ snakes: [snake({ guid: "s1", isAlive: false })], bounty: { guid: "s1", msLeft: 9000, rewardMass: 150 } }), { timeMs: 0 });

      expect(styled(BOUNTY_CROWN_COLOR)).toHaveLength(0);
    });
  });

  it("does not mutate the snapshot", () => {
    const frame = snapshot({ foods: [food()], snakes: [snake()] });
    const before = JSON.stringify(frame);

    drawFrame(ctx, frame);

    expect(JSON.stringify(frame)).toBe(before);
  });
});

describe("drawFrame with a camera", () => {
  let ctx: RecordingContext;
  beforeEach(() => {
    ctx = new RecordingContext();
  });

  const view = { width: 100, height: 60 };
  // The room is 1920 x 1080 world units: 384 x 216 logical pixels, and it wraps around.
  const draw = (parts: Partial<GameSnapshot>, origin: { x: number; y: number }) => drawFrame(ctx, snapshot(parts), { view, origin });
  /** Everything except the background and the grid dots. */
  const sprites = () => ctx.calls.slice(1).filter((call) => !(call.w === 1 && call.h === 1));

  it("fills the whole view with the arena colour first, and shows no void and no walls", () => {
    draw({}, { x: 0, y: 0 });

    expect(ctx.calls[0]).toMatchObject({ x: 0, y: 0, w: 100, h: 60 });
    expect(new Set(ctx.calls.map((call) => call.style).slice(1)).size).toBe(1);
  });

  it("shifts everything by the camera origin", () => {
    draw({ foods: [food(1, 600, 350)] }, { x: 500, y: 300 });

    expect(sprites()[0]).toMatchObject({ x: 20, y: 10 });
  });

  it("draws the head where the snake is relative to the camera", () => {
    draw({ snakes: [snake({ path: [{ x: 500, y: 300 }] })] }, { x: 450, y: 250 });

    // Head centred at (500,300), origin (450,250): (500-7.5-450)/5 = 8.5 → floor 8; same for y.
    expect(sprites()[0]).toMatchObject({ x: 8, y: 8 });
  });

  it("shows the far side of the world in front of an edge: past the right wall comes the left wall", () => {
    // The view covers x = 1700 .. 2200; 2200 - 1920 = 280 is where the left side of the world continues.
    draw({ foods: [food(1, 100, 0)] }, { x: 1700, y: 0 });

    expect(sprites()[0]).toMatchObject({ x: 64, y: 0 });
  });

  it("does the same past the left wall and the top and bottom walls", () => {
    draw({ foods: [food(1, 1900, 1070)] }, { x: -50, y: -50 });

    expect(sprites()[0]).toMatchObject({ x: 6, y: 8 });
  });

  it("draws a sprite across the seam on both sides of it", () => {
    // Head centred at world (497.5, 300): corner (490, 292.5) → pixel (98, 8). Block is 3px wide, reaching pixel 100,
    // one past the 100px-wide view edge. The wrapped copy at 98-384=-286 is off-screen. Only the non-wrapped copy shows.
    draw({ snakes: [snake({ path: [{ x: 497.5, y: 300 }] })] }, { x: 0, y: 250 });

    expect(sprites().map((call) => call.x)).toEqual([98]);
  });

  it("does not draw what is far outside the view", () => {
    draw({ foods: [food(1, 1000, 500)] }, { x: 0, y: 0 });

    expect(sprites()).toHaveLength(0);
  });

  it("keeps the own snake in the same place on screen when it wraps to the other side of the world", () => {
    const before = snake({ path: [{ x: 1905, y: 500 }] });
    const after = snake({ path: [{ x: 0, y: 500 }] });

    drawFrame(ctx, snapshot({ snakes: [before] }), { view, origin: { x: 1905 + 7.5 - 250, y: 500 + 7.5 - 150 } });
    const first = sprites()[0];
    ctx.calls.length = 0;
    drawFrame(ctx, snapshot({ snakes: [after] }), { view, origin: { x: 0 + 7.5 - 250, y: 500 + 7.5 - 150 } });

    expect(sprites()[0]).toMatchObject({ x: first.x, y: first.y });
  });

  it("draws a faint grid fixed to the world, so moving through the arena is visible", () => {
    draw({}, { x: 0, y: 0 });

    const dots = ctx.calls.filter((call) => call.w === 1 && call.h === 1);
    expect(dots).toContainEqual(expect.objectContaining({ x: 24, y: 24 }));
    expect(dots).toContainEqual(expect.objectContaining({ x: 48, y: 24 }));
  });

  it("moves the grid with the camera", () => {
    draw({}, { x: 60, y: 0 });

    const dots = ctx.calls.filter((call) => call.w === 1 && call.h === 1);
    expect(dots).toContainEqual(expect.objectContaining({ x: 12, y: 24 }));
  });

  it("without a view it still clears the whole room with one fill and does not wrap", () => {
    drawFrame(ctx, snapshot({ foods: [food(1, 1900, 1070)] }));

    expect(ctx.calls).toHaveLength(2);
    expect(ctx.calls[0]).toMatchObject({ x: 0, y: 0, w: 384, h: 216 });
  });
});

describe("how a snake looks", () => {
  let ctx: RecordingContext;
  beforeEach(() => {
    ctx = new RecordingContext();
  });

  const eyes = () => ctx.calls.filter((call) => call.w === 1 && call.h === 1);
  const along = (head: { x: number; y: number }, step: { x: number; y: number }) =>
    snake({ path: [{ x: head.x - 2 * step.x, y: head.y - 2 * step.y }, { x: head.x - step.x, y: head.y - step.y }, head] });

  it("alternates the shade of the body segments, counting from the head, so a straight snake does not look like a bar", () => {
    drawFrame(ctx, snapshot({ snakes: [snake({ path: [0, 15, 30, 45, 60].map((x) => ({ x, y: 0 })) })] }));

    const styles = ctx.calls.slice(1).filter((call) => call.w === 3).map((call) => call.style);
    expect(styles[3]).toBe(shadeColor("#00ff00", 0.82));
    expect(styles[2]).toBe("#00ff00");
    expect(styles[1]).toBe(shadeColor("#00ff00", 0.82));
    expect(styles[0]).toBe("#00ff00");
  });

  it("puts two eyes on the front of the head when it moves right", () => {
    drawFrame(ctx, snapshot({ snakes: [along({ x: 100, y: 100 }, { x: 15, y: 0 })] }));

    // Head centred at (100,100): corner (92.5,92.5) → pixel (18,18). Eyes at far=2 offset: (20,18) and (20,20).
    expect(eyes().map(({ x, y }) => ({ x, y }))).toEqual([
      { x: 20, y: 18 },
      { x: 20, y: 20 },
    ]);
  });

  it("puts them on the left when it moves left", () => {
    drawFrame(ctx, snapshot({ snakes: [along({ x: 100, y: 100 }, { x: -15, y: 0 })] }));

    expect(eyes().map(({ x, y }) => ({ x, y }))).toEqual([
      { x: 18, y: 18 },
      { x: 18, y: 20 },
    ]);
  });

  it("puts them at the top when it moves up and at the bottom when it moves down", () => {
    drawFrame(ctx, snapshot({ snakes: [along({ x: 100, y: 100 }, { x: 0, y: -15 })] }));
    expect(eyes().map(({ x, y }) => ({ x, y }))).toEqual([
      { x: 18, y: 18 },
      { x: 20, y: 18 },
    ]);

    ctx.calls.length = 0;
    drawFrame(ctx, snapshot({ snakes: [along({ x: 100, y: 100 }, { x: 0, y: 15 })] }));
    expect(eyes().map(({ x, y }) => ({ x, y }))).toEqual([
      { x: 18, y: 20 },
      { x: 20, y: 20 },
    ]);
  });

  it("draws the eyes on top of the head, in a colour that shows against it", () => {
    drawFrame(ctx, snapshot({ snakes: [along({ x: 100, y: 100 }, { x: 15, y: 0 })] }));

    const calls = ctx.calls;
    // Head centred: corner pixel x = floor((100-7.5)/5) = 18.
    const head = calls.findIndex((call) => call.w === 3 && call.x === 18);
    expect(calls.slice(head + 1).every((call) => call.w === 1)).toBe(true);
    expect(calls[calls.length - 1].style).toBe(contrastColor(headColor("#00ff00")));
  });

  it("knows which way the snake faces when it has just crossed the edge of the world", () => {
    // The head wrapped from the right edge to the left: it still moves right.
    drawFrame(ctx, snapshot({ snakes: [snake({ path: [{ x: 1890, y: 100 }, { x: 1905, y: 100 }, { x: 0, y: 100 }] })] }));

    // Head at world (0,100), centred: (-7.5,92.5) → pixel (-2,18). Eye at far=2 dx: -2+2=0.
    expect(eyes()[0].x).toBe(0);
  });

  it("draws no eyes on a snake that has nothing to tell its direction by", () => {
    drawFrame(ctx, snapshot({ snakes: [snake({ path: [{ x: 100, y: 100 }] })] }));

    expect(eyes()).toHaveLength(0);
  });
});

describe("positions that sit exactly on a pixel boundary", () => {
  const view = { width: 100, height: 60 };
  const body = snake({ path: [{ x: 600, y: 300 }, { x: 615, y: 300 }, { x: 630, y: 300 }] });

  function draw(originX: number) {
    const ctx = new RecordingContext();
    drawFrame(ctx, snapshot({ snakes: [body], foods: [food(1, 700, 350)] }), { view, origin: { x: originX, y: 250 } });
    return ctx.calls.map(({ x, y, w, h }) => ({ x, y, w, h }));
  }

  it("are drawn in the same place however tiny the rounding error of the camera is", () => {
    const exact = draw(500);

    expect(draw(500 + 1e-10)).toEqual(exact);
    expect(draw(500 - 1e-10)).toEqual(exact);
    expect(draw(500 + 1e-13)).toEqual(exact);
    expect(draw(500 - 1e-13)).toEqual(exact);
  });

  it("are drawn at the pixel they are on", () => {
    const calls = draw(500);

    // Centred: (600 - 7.5 - 500) / 5 = 18.5 → floor 18; (300 - 7.5 - 250) / 5 = 8.5 → floor 8.
    expect(calls.find((call) => call.w === 3)).toMatchObject({ x: 18, y: 8 });
  });
});

describe("drawFrame fat snakes", () => {
  it("draws a snake twice as wide with 6x6 blocks around the same middles", () => {
    const ctx = new RecordingContext();
    const fat = snake({ widthScale: 2, path: [{ x: 30, y: 30 }, { x: 45, y: 30 }] });

    drawFrame(ctx, { room, snakes: [fat], foods: [], shots: [], strikes: [] } as unknown as GameSnapshot);

    // Centred: (30-15)/5=3, (45-15)/5=6; y: (30-15)/5=3.
    const blocks = ctx.calls.slice(1).filter((call) => call.w === 6).map(({ x, y, w, h }) => ({ x, y, w, h }));
    expect(blocks).toEqual([
      { x: 3, y: 3, w: 6, h: 6 },
      { x: 6, y: 3, w: 6, h: 6 },
    ]);
  });

  it("puts the eyes in the corners of the wide head", () => {
    const ctx = new RecordingContext();
    const fat = snake({ widthScale: 2, path: [{ x: 30, y: 30 }, { x: 45, y: 30 }] });

    drawFrame(ctx, { room, snakes: [fat], foods: [], shots: [], strikes: [] } as unknown as GameSnapshot);

    // Head centred at (45,30): corner pixel (6,3). Eyes at far=5 offset right: (11,3) and (11,8).
    const eyes = ctx.calls.filter((call) => call.w === 1 && call.h === 1).map(({ x, y }) => ({ x, y }));
    expect(eyes).toEqual([
      { x: 11, y: 3 },
      { x: 11, y: 8 },
    ]);
  });

  it("draws a snake that says nothing about its width as before", () => {
    const ctx = new RecordingContext();

    drawFrame(ctx, { room, snakes: [snake()], foods: [], shots: [], strikes: [] } as unknown as GameSnapshot);

    expect(ctx.calls.slice(1).filter((call) => call.w === 3)).toHaveLength(3);
  });
});
