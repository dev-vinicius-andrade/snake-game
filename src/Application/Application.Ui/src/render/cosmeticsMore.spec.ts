import { describe, expect, it } from "vitest";
import type { GameSnapshot, SnakeSnapshot } from "@/types/game";
import { BURST_MS, BURST_REACH, BURST_SPARKS, BurstTracker, burstSparks } from "./bursts";
import {
  EYE_BLINK_MS,
  FLOW_MS,
  TRAIL_BOOST_LENGTH,
  TRAIL_LENGTH,
  cosmeticLookup,
  eyeColorOn,
  floorOf,
  parseCosmetics,
  previewSnapshot,
  skinColorAt,
  trailColorAt,
  trailPoints,
  wornOf,
  type Cosmetic,
} from "./cosmetics";
import { drawFrame, type PixelContext } from "./pixelRenderer";
import { contrastColor, headColor, shadeColor } from "./segmentColor";

class RecordingContext implements PixelContext {
  fillStyle = "";
  calls: Array<{ style: string; x: number; y: number; w: number; h: number }> = [];
  fillRect(x: number, y: number, w: number, h: number) {
    this.calls.push({ style: this.fillStyle, x, y, w, h });
  }
}

const cosmetic = (overrides: Partial<Cosmetic> = {}): Cosmetic => ({ id: "skin-red", kind: "skin", price: 100, colors: ["#ff0000"], step: 1, names: {}, ...overrides });
const flow = cosmetic({ id: "skin-flow", colors: ["#ffffff", "#ff0000"], style: "flow" });
const fade = cosmetic({ id: "skin-fade", colors: ["#ff0000", "#0000ff"], style: "gradient" });
const cyclops = cosmetic({ id: "eyes-one", kind: "eyes", colors: ["#ff00ff"], style: "cyclops" });
const visor = cosmetic({ id: "eyes-visor", kind: "eyes", colors: ["#0000ff"], style: "visor" });
const pale = cosmetic({ id: "eyes-pale", kind: "eyes", colors: ["#909090"], style: "visor" });
const ember = cosmetic({ id: "eyes-ember", kind: "eyes", colors: ["#ff00ff", "#ffff00"] });
const comet = cosmetic({ id: "trail-comet", kind: "trail", colors: ["#ffffff", "#ff8800"] });
const sparks = cosmetic({ id: "burst-sparks", kind: "burst", colors: ["#ffff00", "#ffffff"] });
const lookup = cosmeticLookup([flow, fade, cyclops, visor, pale, ember, comet, sparks]);

const ROOM = { width: 1920, height: 1080 };

function snake(overrides: Partial<SnakeSnapshot> = {}): SnakeSnapshot {
  const path = [0, 15, 30, 45, 60].map((x) => ({ x: x + 300, y: 300 }));
  return {
    guid: "s1", connectionId: "c1", name: "ana", head: path[path.length - 1], path, isAlive: true, isBoosting: false,
    perks: [], perkTiers: [], autoFire: false, foodsEaten: 0, score: 0, color: { fillColor: "#00ff00", border: "#00ff00" }, direction: "right", ...overrides,
  };
}

const snapshotOf = (...snakes: SnakeSnapshot[]): GameSnapshot => ({ room: { guid: null, ...ROOM }, snakes, foods: [], shots: [], strikes: [], boss: null, zone: null });

function draw(snapshot: GameSnapshot, options: Parameters<typeof drawFrame>[2] = {}) {
  const ctx = new RecordingContext();
  drawFrame(ctx, snapshot, { cosmetics: lookup, ...options });
  return ctx.calls;
}

describe("parseCosmetics with styles, unlocks and offers", () => {
  it("reads the new kinds, a style of the kind, what unlocks one and what the offer cost before", () => {
    const parsed = parseCosmetics([
      { id: "eyes-one", kind: "eyes", price: 0, colors: ["#ffffff"], style: "cyclops", unlockedBy: "sharpshooter" },
      { id: "trail-comet", kind: "trail", price: 70, colors: ["#ffffff"], was: 100 },
      { id: "burst-sparks", kind: "burst", price: 5, colors: ["#ffffff"] },
    ]);

    expect(parsed.map((entry) => entry.kind)).toEqual(["eyes", "trail", "burst"]);
    expect(parsed[0]).toMatchObject({ style: "cyclops", unlockedBy: "sharpshooter" });
    expect(parsed[1].was).toBe(100);
    expect(parsed[2]).toEqual({ id: "burst-sparks", kind: "burst", price: 5, colors: ["#ffffff"], step: 1, names: {} });
  });

  it("draws the plain way a style it does not know or of another kind, and takes no offer that is not cheaper", () => {
    const parsed = parseCosmetics([
      { id: "a", kind: "skin", price: 10, colors: ["#ffffff"], style: "lines", was: 10 },
      { id: "b", kind: "glow", price: 10, colors: ["#ffffff"], style: "sparkle", unlockedBy: "" },
    ]);

    expect(parsed.map((entry) => [entry.style, entry.was, entry.unlockedBy])).toEqual([[undefined, undefined, undefined], [undefined, undefined, undefined]]);
  });
});

describe("skinColorAt with a style", () => {
  it("slides the colours of a flowing skin along the body in time", () => {
    expect([0, 1, 2].map((fromHead) => skinColorAt(flow, fromHead, 0))).toEqual(["#ffffff", "#ff0000", "#ffffff"]);
    expect([0, 1, 2].map((fromHead) => skinColorAt(flow, fromHead, FLOW_MS))).toEqual(["#ff0000", "#ffffff", "#ff0000"]);
  });

  it("fades a gradient from its first colour at the head to its last at the tail, whatever the length", () => {
    expect(skinColorAt(fade, 0, 0, 5)).toBe("#ff0000");
    expect(skinColorAt(fade, 4, 0, 5)).toBe("#0000ff");
    expect(skinColorAt(fade, 2, 0, 5)).toBe("#800080");
    expect(skinColorAt(fade, 99, 9999, 5)).toBe("#0000ff");
    expect(skinColorAt(fade, 3, 0, 1)).toBe("#ff0000");
  });

  it("works out few colours for a long gradient", () => {
    const colors = new Set(Array.from({ length: 192 }, (_, fromHead) => skinColorAt(fade, fromHead, 0, 192)));
    expect(colors.size).toBeLessThanOrEqual(9);
  });
});

describe("wornOf", () => {
  it("finds what a snake wears of a kind among the other things it wears, and nothing for none", () => {
    expect(wornOf(lookup, { wears: ["no-such", "trail-comet", "eyes-one"] }, "eyes")).toBe(cyclops);
    expect(wornOf(lookup, { wears: ["trail-comet"] }, "burst")).toBeUndefined();
    expect(wornOf(lookup, {}, "eyes")).toBeUndefined();
  });
});

describe("eyeColorOn", () => {
  it("is the colour of the eyes, moving on in time when they have more than one", () => {
    expect(eyeColorOn(ember, "#000000", 0)).toBe("#ff00ff");
    expect(eyeColorOn(ember, "#000000", EYE_BLINK_MS)).toBe("#ffff00");
  });

  it("is nothing on a head it would not show on", () => {
    expect(eyeColorOn(cosmetic({ kind: "eyes", colors: ["#ffffff"] }), "#f0f0f0", 0)).toBeUndefined();
  });
});

describe("trailPoints", () => {
  it("puts the blocks behind the tail, on the line of its last step, nearest first", () => {
    expect(trailPoints([{ x: 30, y: 50 }, { x: 45, y: 50 }, { x: 60, y: 50 }], 2, ROOM)).toEqual([{ x: 15, y: 50 }, { x: 0, y: 50 }]);
    expect(trailPoints([{ x: 30, y: 50 }, { x: 30, y: 35 }], 1, ROOM)).toEqual([{ x: 30, y: 65 }]);
  });

  it("goes the short way round where the tail just crossed an edge of the world", () => {
    expect(trailPoints([{ x: 1910, y: 50 }, { x: 5, y: 50 }], 1, ROOM)).toEqual([{ x: 1895, y: 50 }]);
  });

  it("is nothing for a snake of one segment or one that does not move", () => {
    expect(trailPoints([{ x: 30, y: 50 }], 3, ROOM)).toEqual([]);
    expect(trailPoints([{ x: 30, y: 50 }, { x: 30, y: 50 }], 3, ROOM)).toEqual([]);
  });

  it("gets darker with every block", () => {
    expect([0, 1, 2].map((index) => trailColorAt(comet, index, 3))).toEqual([shadeColor("#ffffff", 0.75), shadeColor("#ff8800", 0.5), shadeColor("#ffffff", 0.25)]);
  });
});

describe("floorOf with a style", () => {
  it("says the shape of the marks of the floor, and nothing of it for dots", () => {
    const lines = cosmetic({ kind: "background", colors: ["#000011", "#111122"], style: "lines" });
    expect(floorOf(lines)).toEqual({ backgroundColor: "#000011", gridColor: "#111122", gridStyle: "lines" });
    expect(floorOf(cosmetic({ kind: "background", colors: ["#000011", "#111122"] }))).toEqual({ backgroundColor: "#000011", gridColor: "#111122" });
  });
});

describe("burstSparks", () => {
  const burst = { center: { x: 100, y: 100 }, colors: ["#ffff00", "#ffffff"], age: 0, turn: 0 };

  it("starts where the snake died and never flies farther than its reach", () => {
    expect(burstSparks(burst).every((spark) => spark.at.x === 100 && spark.at.y === 100)).toBe(true);
    const far = burstSparks({ ...burst, age: 1 }).map((spark) => Math.hypot(spark.at.x - 100, spark.at.y - 100));
    expect(far).toHaveLength(BURST_SPARKS);
    expect(Math.max(...far)).toBeLessThanOrEqual(BURST_REACH + 1e-9);
    expect(Math.min(...far)).toBeGreaterThan(0);
  });

  it("uses the colours in turn and goes darker with age", () => {
    expect(burstSparks(burst).slice(0, 3).map((spark) => spark.color)).toEqual(["#ffff00", "#ffffff", "#ffff00"]);
    expect(burstSparks({ ...burst, age: 1 })[1].color).toBe(shadeColor("#ffffff", 0.3));
  });
});

describe("BurstTracker", () => {
  const worn = snake({ wears: ["burst-sparks"] });

  it("bursts where a snake that wears one died, for a short while", () => {
    const tracker = new BurstTracker();
    tracker.observe(snapshotOf(worn), 0);
    expect(tracker.view(0, lookup)).toEqual([]);

    tracker.observe(snapshotOf({ ...worn, isAlive: false }), 100);

    const [burst] = tracker.view(100 + BURST_MS / 2, lookup);
    expect(burst).toMatchObject({ center: worn.head, colors: sparks.colors, age: 0.5 });
    expect(tracker.view(100 + BURST_MS, lookup)).toEqual([]);
  });

  it("bursts once for a snake that stays dead in the snapshots that follow", () => {
    const tracker = new BurstTracker();
    tracker.observe(snapshotOf(worn), 0);
    tracker.observe(snapshotOf({ ...worn, isAlive: false }), 10);
    tracker.observe(snapshotOf({ ...worn, isAlive: false }), 20);

    expect(tracker.view(30, lookup)).toHaveLength(1);
  });

  it("leaves nothing for a snake that wears no burst, one that only left the view, one never seen alive, or without the catalogue", () => {
    const tracker = new BurstTracker();
    tracker.observe(snapshotOf(worn, snake({ guid: "s2" }), snake({ guid: "s3", wears: ["burst-sparks"] })), 0);
    tracker.observe(snapshotOf({ ...worn, isAlive: false }, snake({ guid: "s2", isAlive: false }), snake({ guid: "s4", wears: ["burst-sparks"], isAlive: false })), 10);

    expect(tracker.view(20, lookup)).toHaveLength(1);
    expect(tracker.view(20, undefined)).toEqual([]);
    expect(tracker.view(20, cosmeticLookup([]))).toEqual([]);
  });

  it("forgets everything when cleared", () => {
    const tracker = new BurstTracker();
    tracker.observe(snapshotOf(worn), 0);
    tracker.observe(snapshotOf({ ...worn, isAlive: false }), 10);
    tracker.clear();

    expect(tracker.view(20, lookup)).toEqual([]);
  });
});

describe("drawFrame with the other cosmetics", () => {
  const head = headColor("#00ff00");
  const eyePixels = (calls: ReturnType<typeof draw>, style: string) => calls.filter((call) => call.style === style && call.w === 1 && call.h === 1);

  it("draws the eyes a snake wears in their colour and shape, inside the head", () => {
    const one = eyePixels(draw(snapshotOf(snake({ wears: ["eyes-one"] }))), "#ff00ff");
    const bar = eyePixels(draw(snapshotOf(snake({ wears: ["eyes-visor"] }))), "#0000ff");

    // Head at world (360,300), centred: corner pixel (70,58). Eyes at far=2 offset right: x=72.
    expect(one).toEqual([{ style: "#ff00ff", x: 72, y: 59, w: 1, h: 1 }]);
    expect(bar.map((call) => [call.x, call.y])).toEqual([[72, 58], [72, 59], [72, 60]]);
  });

  it("draws the eyes of the game for a snake that wears none, and for eyes that would not show on its head", () => {
    const plain = eyePixels(draw(snapshotOf(snake())), contrastColor(head));
    const hidden = draw(snapshotOf(snake({ color: { fillColor: "#ffffff", border: "#ffffff" }, wears: ["eyes-pale"] })));

    // Head at world (360,300), centred: corner pixel (70,58). Eyes at far=2 offset right: x=72.
 expect(plain.map((call) => [call.x, call.y])).toEqual([[72, 58], [72, 60]]);
    expect(eyePixels(hidden, "#909090")).toEqual([]);
    expect(eyePixels(hidden, contrastColor(headColor("#ffffff")))).toHaveLength(3);
  });

  it("draws a trail behind the tail before the snake, longer while it boosts", () => {
    const calls = draw(snapshotOf(snake({ wears: ["trail-comet"] })));
    const first = calls.findIndex((call) => call.style === trailColorAt(comet, 0, TRAIL_LENGTH));
    const body = calls.findIndex((call) => call.style === "#00ff00");
    const boosting = draw(snapshotOf(snake({ wears: ["trail-comet"], isBoosting: true })));

    // Trail segments centred like body segments: shifted -2 pixels on each axis from old top-left anchoring.
    expect(calls[first]).toMatchObject({ x: 55, y: 58, w: 3, h: 3 });
    expect(first).toBeGreaterThanOrEqual(0);
    expect(first).toBeLessThan(body);
    expect(boosting.filter((call) => call.x < 58 && call.y === 58 && call.w === 3)).toHaveLength(TRAIL_BOOST_LENGTH);
    expect(calls.filter((call) => call.x < 58 && call.y === 58 && call.w === 3)).toHaveLength(TRAIL_LENGTH);
  });

  it("draws a burst as single pixels, before the snakes", () => {
    const burst = { center: { x: 500, y: 500 }, colors: ["#123456"], age: 0.5, turn: 0 };
    const calls = draw(snapshotOf(snake()), { bursts: [burst] });
    const drawn = calls.filter((call) => call.style === shadeColor("#123456", 0.65));

    expect(drawn).toHaveLength(BURST_SPARKS);
    expect(drawn.every((call) => call.w === 1 && call.h === 1)).toBe(true);
    expect(calls.indexOf(drawn[drawn.length - 1])).toBeLessThan(calls.findIndex((call) => call.style === "#00ff00"));
  });

  it("draws the floor with lines, with crosses, or bare", () => {
    const view = { view: { width: 100, height: 60 }, origin: { x: 0, y: 0 }, gridColor: "#111122" };
    const marks = (gridStyle?: string) => draw(snapshotOf(), { ...view, gridStyle }).filter((call) => call.style === "#111122");

    expect(marks("none")).toEqual([]);
    expect(marks().every((call) => call.w === 1 && call.h === 1)).toBe(true);
    expect(marks("lines")).toContainEqual({ style: "#111122", x: 24, y: 0, w: 1, h: 60 });
    expect(marks("lines")).toContainEqual({ style: "#111122", x: 0, y: 24, w: 100, h: 1 });
    expect(marks("cross")).toContainEqual({ style: "#111122", x: 23, y: 24, w: 3, h: 1 });
    expect(marks("cross")).toContainEqual({ style: "#111122", x: 24, y: 23, w: 1, h: 3 });
  });

  it("slides a flowing skin and fades a gradient along the body", () => {
    // Segments centred: y shifted from 60 to 58, x shifted from 69 to 67 and 60 to 58.
    const flowing = (timeMs: number) => draw(snapshotOf(snake({ skin: "skin-flow" })), { timeMs }).filter((call) => call.w === 3 && call.y === 58 && call.x === 67);
    const faded = draw(snapshotOf(snake({ skin: "skin-fade" })));

    expect(flowing(0)[0].style).not.toBe(flowing(FLOW_MS)[0].style);
    expect(faded.find((call) => call.x === 58 && call.w === 3)?.style).toBe("#0000ff");
  });
});

describe("previewSnapshot with the other cosmetics", () => {
  it("wears what is previewed and boosts when asked, with room behind the tail for a trail", () => {
    const preview = previewSnapshot({ wears: ["trail-comet"], boosting: true });

    expect(preview.snakes[0]).toMatchObject({ wears: ["trail-comet"], isBoosting: true });
    expect(trailPoints(preview.snakes[0].path, TRAIL_BOOST_LENGTH, preview.room).every((point) => point.x >= 0)).toBe(true);
  });
});
