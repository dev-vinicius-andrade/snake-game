import { describe, expect, it } from "vitest";
import fixture from "./__fixtures__/gameState.json";
import { parseSnapshot } from "./snapshot";

const clone = <T>(value: T): T => JSON.parse(JSON.stringify(value));

describe("parseSnapshot, custom events", () => {
  it("has no ev key when the server sends none", () => {
    const snapshot = parseSnapshot(fixture)!;
    expect(snapshot.ev).toBeUndefined();
    expect("ev" in snapshot).toBe(false);
  });

  it("has no ev key when ev is empty or holds nothing usable", () => {
    for (const ev of [[], ["nope", { p: 1 }, { i: 1.5 }], "nope", { i: 1 }]) {
      const raw = clone(fixture) as Record<string, unknown>;
      raw.ev = ev;
      expect(parseSnapshot(raw)!.ev).toBeUndefined();
    }
  });

  it("reads each custom event: the instance, the phase, the time left and the area", () => {
    const raw = clone(fixture) as Record<string, unknown>;
    raw.ev = [
      { i: 7, p: 0, t: 38400, a: { x: 960, y: 540, r: 400 } },
      { i: 8, p: 1, t: 1200 },
    ];
    expect(parseSnapshot(raw)!.ev).toEqual([
      { id: 7, phase: "warning", msLeft: 38400, area: { position: { x: 960, y: 540 }, radius: 400 } },
      { id: 8, phase: "on", msLeft: 1200 },
    ]);
  });

  it("reads an unusable area as the whole map and a bad time as none left", () => {
    const raw = clone(fixture) as Record<string, unknown>;
    raw.ev = [{ i: 3, p: 1, t: -5, a: { x: 1, y: 2, r: 0 } }, { i: 4, p: 7, t: "x", a: { x: "1", y: 2, r: 9 } }];
    expect(parseSnapshot(raw)!.ev).toEqual([
      { id: 3, phase: "on", msLeft: 0 },
      { id: 4, phase: "warning", msLeft: 0 },
    ]);
  });

  it("reads the custom event of a strike, and none for a built-in one", () => {
    const raw = clone(fixture) as Record<string, unknown>;
    raw.strikes = [{ x: 1, y: 2, r: 90, t: 500, k: 1, e: 7 }, { x: 3, y: 4, r: 90, t: 500 }, { x: 5, y: 6, r: 90, t: 500, e: "7" }];
    const strikes = parseSnapshot(raw)!.strikes;
    expect(strikes[0]).toEqual({ guid: "1,2", kind: "meteor", position: { x: 1, y: 2 }, radius: 90, msLeft: 500, event: 7 });
    expect("event" in strikes[1]).toBe(false);
    expect("event" in strikes[2]).toBe(false);
  });
});
