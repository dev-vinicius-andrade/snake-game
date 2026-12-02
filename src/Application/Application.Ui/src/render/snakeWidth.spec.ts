import { describe, expect, it } from "vitest";
import { cameraZoom, widenedCorner, widthPixels, widthScaleOf } from "./snakeWidth";

describe("widthScaleOf", () => {
  it("is 1 for a snake that says nothing, and never less", () => {
    expect(widthScaleOf({})).toBe(1);
    expect(widthScaleOf({ widthScale: 0.4 })).toBe(1);
    expect(widthScaleOf({ widthScale: 1.73 })).toBe(1.73);
  });
});

describe("widthPixels", () => {
  it("is the plain block for a new snake", () => {
    expect(widthPixels(3, 1)).toBe(3);
  });

  it("grows in whole pixels with the width of the snake", () => {
    expect(widthPixels(3, 1.5)).toBe(5);
    expect(widthPixels(3, 2)).toBe(6);
    expect(widthPixels(3, 3)).toBe(9);
  });

  it("is never thinner than the plain block", () => {
    expect(widthPixels(3, 0.5)).toBe(3);
  });
});

describe("widenedCorner", () => {
  it("centres every block on its point so the visual matches the server hitbox", () => {
    // A 6-pixel block at pixelSize 5 is 30 world units wide; its corner sits 15 units left/up of the centre.
    expect(widenedCorner({ x: 100, y: 100 }, 3, 6, 5)).toEqual({ x: 85, y: 85 });
  });

  it("centres a plain block too, not just widened ones", () => {
    // A 3-pixel block at pixelSize 5 is 15 world units wide; half of that is 7.5.
    expect(widenedCorner({ x: 100, y: 100 }, 3, 3, 5)).toEqual({ x: 92.5, y: 92.5 });
  });
});

describe("cameraZoom", () => {
  it("shows the usual part of the world to a new snake", () => {
    expect(cameraZoom(1)).toBe(1);
    expect(cameraZoom(0.2)).toBe(1);
  });

  it("shows more of the world the fatter the snake is", () => {
    expect(cameraZoom(2)).toBe(1.5);
    expect(cameraZoom(3)).toBe(2);
  });
});
