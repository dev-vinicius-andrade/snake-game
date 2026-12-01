import { describe, expect, it } from "vitest";
import { hudPlace, mapSizeLabel, samePlace } from "./hudPlace";

describe("hudPlace", () => {
  it("is the head in whole world units", () => {
    expect(hudPlace({ x: 1234.6, y: 99.4 })).toEqual({ x: 1235, y: 99 });
  });

  it("is nothing without a snake, or with a head that is no place", () => {
    expect(hudPlace(null)).toBeNull();
    expect(hudPlace(undefined)).toBeNull();
    expect(hudPlace({ x: Number.NaN, y: 3 })).toBeNull();
  });
});

describe("samePlace", () => {
  it("tells whether the HUD would show the same numbers", () => {
    expect(samePlace({ x: 1, y: 2 }, { x: 1, y: 2 })).toBe(true);
    expect(samePlace({ x: 1, y: 2 }, { x: 1, y: 3 })).toBe(false);
    expect(samePlace(null, null)).toBe(true);
    expect(samePlace(null, { x: 1, y: 2 })).toBe(false);
  });
});

describe("mapSizeLabel", () => {
  it("writes the width and the height of the room", () => {
    expect(mapSizeLabel({ width: 5760, height: 3240 })).toBe("5760 x 3240");
  });

  it("is nothing while the room is not known", () => {
    expect(mapSizeLabel(null)).toBeNull();
    expect(mapSizeLabel({ width: 0, height: 3240 })).toBeNull();
  });
});
