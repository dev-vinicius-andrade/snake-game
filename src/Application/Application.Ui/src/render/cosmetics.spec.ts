import { describe, expect, it } from "vitest";
import type { GameSnapshot, SnakeSnapshot } from "@/types/game";
import { GLOW_FLICKER_MS, cosmeticLookup, floorOf, glowColorAt, parseCosmetics, previewSnapshot, skinColorAt, type Cosmetic } from "./cosmetics";
import { drawFrame, type PixelContext } from "./pixelRenderer";
import { headColor, shadeColor } from "./segmentColor";

class RecordingContext implements PixelContext {
  fillStyle = "";
  calls: Array<{ style: string; x: number; y: number; w: number; h: number }> = [];
  fillRect(x: number, y: number, w: number, h: number) {
    this.calls.push({ style: this.fillStyle, x, y, w, h });
  }
}

const cosmetic = (overrides: Partial<Cosmetic> = {}): Cosmetic => ({ id: "skin-red", kind: "skin", price: 100, colors: ["#ff0000"], step: 1, names: {}, ...overrides });
const stripes = cosmetic({ id: "skin-stripes", colors: ["#ffffff", "#ff0000"], step: 2 });
const fire = cosmetic({ id: "glow-fire", kind: "glow", colors: ["#ff7b00", "#ffd23f"] });
const midnight = cosmetic({ id: "bg-midnight", kind: "background", colors: ["#0b1026", "#1c2550"] });
const lookup = cosmeticLookup([cosmetic(), stripes, fire, midnight]);

function snake(overrides: Partial<SnakeSnapshot> = {}): SnakeSnapshot {
  const path = [0, 15, 30, 45, 60].map((x) => ({ x: x + 30, y: 30 }));
  return {
    guid: "s1", connectionId: "c1", name: "ana", head: path[path.length - 1], path, segmentHealth: path.map(() => 1), isAlive: true, isBoosting: false,
    perks: [], perkTiers: [], autoFire: false, foodsEaten: 0, score: 0, color: { fillColor: "#00ff00", border: "#00ff00" }, direction: "right", ...overrides,
  };
}

const snapshotOf = (...snakes: SnakeSnapshot[]): GameSnapshot => ({ room: { guid: null, width: 1920, height: 1080 }, snakes, foods: [], shots: [], strikes: [], boss: null, zone: null });

function draw(snapshot: GameSnapshot, options: Parameters<typeof drawFrame>[2] = {}) {
  const ctx = new RecordingContext();
  drawFrame(ctx, snapshot, { cosmetics: lookup, ...options });
  return ctx.calls;
}

describe("parseCosmetics", () => {
  it("reads what the manager lists and drops what it cannot draw", () => {
    const parsed = parseCosmetics([
      { id: "skin-red", kind: "skin", price: 100, colors: ["#ff0000"], step: 2, names: { pt: "Vermelho", en: 5 } },
      { id: "hat", kind: "hat", price: 1, colors: ["#ffffff"] },
      { id: "no-colors", kind: "skin", price: 1, colors: [] },
      { id: "bad-color", kind: "glow", price: 1, colors: ["red"] },
      { id: "one-colour-floor", kind: "background", price: 1, colors: ["#000000"] },
      "nonsense",
    ]);

    expect(parsed).toEqual([{ id: "skin-red", kind: "skin", price: 100, colors: ["#ff0000"], step: 2, names: { pt: "Vermelho" } }]);
  });

  it("gives nothing for an answer that is not a list, and a step of one when none is said", () => {
    expect(parseCosmetics({})).toEqual([]);
    expect(parseCosmetics([{ id: "g", kind: "glow", price: 0, colors: ["#ffffff"] }])[0].step).toBe(1);
  });
});

describe("cosmeticLookup", () => {
  it("finds a cosmetic of the kind asked for, and nothing for another kind, an unknown id or no id", () => {
    expect(lookup("skin-red", "skin")).toEqual(cosmetic());
    expect(lookup("skin-red", "glow")).toBeUndefined();
    expect(lookup("no-such", "skin")).toBeUndefined();
    expect(lookup(undefined, "skin")).toBeUndefined();
  });
});

describe("skinColorAt", () => {
  it("repeats the colours along the body from the head, each over `step` segments", () => {
    expect([0, 1, 2, 3, 4, 5].map((fromHead) => skinColorAt(stripes, fromHead))).toEqual(["#ffffff", "#ffffff", "#ff0000", "#ff0000", "#ffffff", "#ffffff"]);
  });
});

describe("glowColorAt", () => {
  it("flickers through its colours in time, each segment a step ahead of the one before", () => {
    expect(glowColorAt(fire, 0, 0)).toBe("#ff7b00");
    expect(glowColorAt(fire, GLOW_FLICKER_MS, 0)).toBe("#ffd23f");
    expect(glowColorAt(fire, 0, 1)).toBe("#ffd23f");
  });

  it("is steady with one colour", () => {
    const soft = cosmetic({ kind: "glow", colors: ["#ffffff"] });
    expect([0, 500, 9999].map((time) => glowColorAt(soft, time, 3))).toEqual(["#ffffff", "#ffffff", "#ffffff"]);
  });
});

describe("floorOf", () => {
  it("is the floor and the dots of a background, and nothing for no background", () => {
    expect(floorOf(midnight)).toEqual({ backgroundColor: "#0b1026", gridColor: "#1c2550" });
    expect(floorOf(undefined)).toEqual({});
    expect(floorOf(cosmetic())).toEqual({});
  });
});

describe("drawFrame with cosmetics", () => {
  it("draws a snake that wears a skin in the colours of the skin, head included", () => {
    const calls = draw(snapshotOf(snake({ skin: "skin-red" })));

    const styles = calls.filter((call) => call.w === 3).map((call) => call.style);
    expect(styles).toContain("#ff0000");
    expect(styles).toContain(shadeColor("#ff0000", 0.82));
    expect(styles).toContain(headColor("#ff0000"));
    expect(styles).not.toContain("#00ff00");
  });

  it("draws a snake whose skin it does not know, or without the catalogue, in its plain colour", () => {
    const unknown = draw(snapshotOf(snake({ skin: "skin-from-the-future" })));
    const without = new RecordingContext();
    drawFrame(without, snapshotOf(snake({ skin: "skin-red", glow: "glow-fire" })));

    expect(unknown.map((call) => call.style)).toContain("#00ff00");
    expect(without.calls.map((call) => call.style)).toContain("#00ff00");
    expect(without.calls.some((call) => call.w === 5)).toBe(false);
  });

  it("still fades a hurt segment of a skin to red", () => {
    const hurt = snake({ skin: "skin-red", segmentHealth: [1, 1, 0, 1, 1] });

    const styles = draw(snapshotOf(hurt), { damageColor: "#0000ff" }).map((call) => call.style);

    expect(styles).toContain("#0000ff");
  });

  it("draws a glow one pixel around every segment, before the snake and before the food", () => {
    const state = snapshotOf(snake({ glow: "glow-fire" }));
    state.foods = [{ guid: "f", position: { x: 300, y: 300 }, color: { fillColor: "#ffaa00", border: "#ffaa00" }, value: 1, kind: "normal" }];

    const calls = draw(state, { timeMs: 0 });

    const glow = calls.filter((call) => call.w === 5 && call.h === 5);
    expect(glow).toHaveLength(5);
    expect(glow[0]).toMatchObject({ x: 5, y: 5 });
    expect(new Set(glow.map((call) => call.style))).toEqual(new Set(["#ff7b00", "#ffd23f"]));
    const lastGlow = calls.lastIndexOf(glow[glow.length - 1]);
    expect(lastGlow).toBeLessThan(calls.findIndex((call) => call.style === "#ffaa00"));
    expect(lastGlow).toBeLessThan(calls.findIndex((call) => call.w === 3));
  });

  it("draws no glow around a dead snake or one without a glow", () => {
    const calls = draw(snapshotOf(snake({ glow: "glow-fire", isAlive: false }), snake({ guid: "s2" })));

    expect(calls.some((call) => call.w === 5)).toBe(false);
  });

  it("draws the dots of the floor in the colour given", () => {
    const calls = draw(snapshotOf(), { ...floorOf(midnight), view: { width: 100, height: 60 }, origin: { x: 0, y: 0 } });

    expect(calls[0].style).toBe("#0b1026");
    expect(calls.slice(1).every((call) => call.style === "#1c2550" && call.w === 1)).toBe(true);
    expect(calls.length).toBeGreaterThan(1);
  });
});

describe("previewSnapshot", () => {
  it("is one living snake that wears what is previewed, long enough to show a pattern", () => {
    const preview = previewSnapshot({ skin: "skin-stripes", glow: "glow-fire" });

    expect(preview.snakes).toHaveLength(1);
    expect(preview.snakes[0]).toMatchObject({ skin: "skin-stripes", glow: "glow-fire", isAlive: true });
    expect(preview.snakes[0].path.length).toBeGreaterThanOrEqual(10);
    expect(preview.snakes[0].path.every((point) => point.x >= 0 && point.x < preview.room.width && point.y >= 0 && point.y < preview.room.height)).toBe(true);
  });
});
