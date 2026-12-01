import { describe, expect, it } from "vitest";
import { beginLook, noLooks, type EventLook } from "@/game/customEvents";
import type { GameSnapshot, StrikeSnapshot } from "@/types/game";
import { AREA_FILL_ALPHA, customEventView, mixColor, strikeGroups, tintedPainter, withAlpha, type EventPainter } from "./customEvents";
import { LIGHTNING_EDGE_COLOR, drawFrame, type PixelContext } from "./pixelRenderer";
import { StrikeTracker, type StrikeView } from "./strikes";

class RecordingContext implements PixelContext {
  fillStyle = "";
  calls: Array<{ style: string; x: number; y: number; w: number; h: number }> = [];
  fillRect(x: number, y: number, w: number, h: number) {
    this.calls.push({ style: this.fillStyle, x, y, w, h });
  }
}

const room = { guid: null, width: 1920, height: 1080 };
const snapshot = (parts: Partial<GameSnapshot> = {}): GameSnapshot => ({ room, snakes: [], foods: [], shots: [], strikes: [], boss: null, zone: null, ...parts });
const look = (overrides: Partial<EventLook> = {}): EventLook => ({ id: 7, name: { en: "Gold rush" }, color: "#ffd23f", compass: false, ...overrides });
const area = { position: { x: 960, y: 540 }, radius: 100 };

describe("customEventView", () => {
  it("is undefined without looks", () => {
    expect(customEventView(snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1, area }] }), noLooks())).toBeUndefined();
    expect(customEventView(snapshot(), undefined)).toBeUndefined();
  });

  it("draws the areas of events it has the look of, at most two, in their colour", () => {
    let looks = noLooks();
    for (const id of [1, 2, 3, 4]) looks = beginLook(looks, look({ id, color: `#00000${id}` }));
    const ev = [9, 1, 2, 3].map((id) => ({ id, phase: "on" as const, msLeft: 1, area }));
    expect(customEventView(snapshot({ ev }), looks)!.areas).toEqual([
      { center: area.position, radius: 100, color: "#000001" },
      { center: area.position, radius: 100, color: "#000002" },
    ]);
  });

  it("tints the screen only while an event with a tint is on, and not on a slow device", () => {
    const looks = beginLook(noLooks(), look({ tint: { color: "#000000", alpha: 0.4 } }));
    expect(customEventView(snapshot({ ev: [{ id: 7, phase: "warning", msLeft: 1 }] }), looks)!.tint).toBeUndefined();
    expect(customEventView(snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1 }] }), looks)!.tint).toEqual({ color: "#000000", alpha: 0.4 });
    expect(customEventView(snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1 }] }), looks, true)!.tint).toBeUndefined();
  });

  it("knows the colour of each event for its strikes, even with no ev", () => {
    expect(customEventView(snapshot(), beginLook(noLooks(), look()))!.strikeColors.get(7)).toBe("#ffd23f");
  });
});

describe("colours", () => {
  it("mixes hex colours and gives back what is not one", () => {
    expect(mixColor("#000000", "#ffffff", 0.5)).toBe("#808080");
    expect(mixColor("#ffffff", "#ff0000", 1)).toBe("#ff0000");
    expect(mixColor("rgba(1,2,3,0.5)", "#ff0000", 0.5)).toBe("rgba(1,2,3,0.5)");
    expect(withAlpha("#ffd23f", 0.12)).toBe("rgba(255, 210, 63, 0.12)");
    expect(withAlpha("#fff", 1)).toBe("rgba(255, 255, 255, 1)");
  });

  it("a tinted painter draws every colour toward the tint", () => {
    const drawn: string[] = [];
    const painter: EventPainter = { block: (color) => drawn.push(color), pixel: (color) => drawn.push(color), row: (color) => drawn.push(color) };
    const tinted = tintedPainter(painter, "#ff0000", 1);
    tinted.block("#00ff00", { x: 0, y: 0 }, 1);
    tinted.pixel("#0000ff", { x: 0, y: 0 }, 1, 0, 0);
    tinted.row("#ffffff", { x: 0, y: 0 }, 2);
    expect(drawn).toEqual(["#ff0000", "#ff0000", "#ff0000"]);
  });
});

describe("strikeGroups", () => {
  const ring = (event?: number) => ({ kind: "lightning" as const, center: { x: 0, y: 0 }, radius: 50, progress: 0, ...(event === undefined ? {} : { event }) });
  const view = (rings: StrikeView["rings"]): StrikeView => ({ rings, flashes: [], splashes: [] });
  const events = customEventView(snapshot(), beginLook(noLooks(), look()));

  it("keeps the view as it is with no strike of a known event", () => {
    const plain = view([ring(), ring(99)]);
    expect(strikeGroups(plain, events)).toEqual([{ view: plain }]);
    expect(strikeGroups(plain, undefined)[0].view).toBe(plain);
  });

  it("splits the strikes of an event into their own group, in its colour", () => {
    const groups = strikeGroups(view([ring(), ring(7), ring(99)]), events);
    expect(groups).toEqual([
      { view: view([ring(), ring(99)]) },
      { view: view([ring(7)]), color: "#ffd23f" },
    ]);
  });
});

describe("StrikeTracker and custom events", () => {
  it("carries the event of a strike to its ring and its flash", () => {
    const tracker = new StrikeTracker();
    const strike: StrikeSnapshot = { guid: "1,2", kind: "lightning", position: { x: 1, y: 2 }, radius: 50, msLeft: 500, event: 7 };
    tracker.observe([strike], 0);
    expect(tracker.view(0).rings[0].event).toBe(7);
    tracker.observe([], 10);
    expect(tracker.view(10).flashes[0].event).toBe(7);
  });

  it("leaves a built-in strike without an event", () => {
    const tracker = new StrikeTracker();
    tracker.observe([{ guid: "1,2", kind: "meteor", position: { x: 1, y: 2 }, radius: 50, msLeft: 500 }], 0);
    expect("event" in tracker.view(0).rings[0]).toBe(false);
  });
});

describe("drawFrame with custom events", () => {
  const looks = beginLook(noLooks(), look({ tint: { color: "#000000", alpha: 0.4 } }));

  it("draws an area with a light fill and a rim in the event colour", () => {
    const ctx = new RecordingContext();
    const current = snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1, area }] });
    drawFrame(ctx, current, { customEvents: customEventView(current, looks) });
    expect(ctx.calls.some((call) => call.style === withAlpha("#ffd23f", AREA_FILL_ALPHA))).toBe(true);
    expect(ctx.calls.some((call) => call.style === "#ffd23f")).toBe(true);
  });

  it("keeps only the rim and drops the tint on a slow device", () => {
    const ctx = new RecordingContext();
    const current = snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1, area }] });
    drawFrame(ctx, current, { customEvents: customEventView(current, looks, true) });
    expect(ctx.calls.some((call) => call.style === withAlpha("#ffd23f", AREA_FILL_ALPHA))).toBe(false);
    expect(ctx.calls.some((call) => call.style === "#ffd23f")).toBe(true);
    expect(ctx.calls.some((call) => call.style === withAlpha("#000000", 0.4))).toBe(false);
  });

  it("tints the whole screen while the event is on", () => {
    const ctx = new RecordingContext();
    const current = snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1 }] });
    drawFrame(ctx, current, { customEvents: customEventView(current, looks) });
    expect(ctx.calls.at(-1)).toEqual({ style: "rgba(0, 0, 0, 0.4)", x: 0, y: 0, w: 384, h: 216 });
  });

  it("draws the strike of an event as the built-in one, in the event colour", () => {
    const ctx = new RecordingContext();
    const strikes: StrikeView = { rings: [{ kind: "lightning", center: { x: 500, y: 500 }, radius: 90, progress: 0, event: 7 }], flashes: [], splashes: [] };
    drawFrame(ctx, snapshot(), { strikes, customEvents: customEventView(snapshot(), looks) });
    const styles = new Set(ctx.calls.map((call) => call.style));
    expect(styles.has(LIGHTNING_EDGE_COLOR)).toBe(false);
    expect(styles.has(mixColor(LIGHTNING_EDGE_COLOR, "#ffd23f", 0.65))).toBe(true);
  });

  it("draws nothing new without custom events", () => {
    const plain = new RecordingContext();
    const withNone = new RecordingContext();
    drawFrame(plain, snapshot(), {});
    drawFrame(withNone, snapshot({ ev: [{ id: 7, phase: "on", msLeft: 1, area }] }), { customEvents: customEventView(snapshot(), noLooks()) });
    expect(withNone.calls).toEqual(plain.calls);
  });
});
