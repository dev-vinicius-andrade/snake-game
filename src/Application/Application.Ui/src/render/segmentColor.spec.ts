import { describe, expect, it } from "vitest";
import { contrastColor, headColor, lightenColor, mixColor, shadeColor } from "./segmentColor";

describe("mixColor", () => {
  it("is the first colour at nothing of the way", () => {
    expect(mixColor("#00ff00", "#ff0000", 0)).toBe("#00ff00");
  });

  it("is the second colour at all of the way", () => {
    expect(mixColor("#00ff00", "#ff0000", 1)).toBe("#ff0000");
  });

  it("blends halfway at half the way", () => {
    expect(mixColor("#000000", "#ff0000", 0.5)).toBe("#800000");
  });

  it("moves steadily toward the second colour", () => {
    const greens = [0, 0.25, 0.5, 0.75, 1].map((share) => parseInt(mixColor("#00ff00", "#ff0000", share).slice(3, 5), 16));

    expect(greens).toEqual([...greens].sort((a, b) => b - a));
  });

  it("accepts shorthand and upper case hex", () => {
    expect(mixColor("#0f0", "#f00", 0)).toBe("#00ff00");
    expect(mixColor("#00FF00", "#FF0000", 0)).toBe("#00ff00");
  });

  it("clamps the share, and takes NaN as none of the way", () => {
    expect(mixColor("#00ff00", "#ff0000", 3)).toBe("#ff0000");
    expect(mixColor("#00ff00", "#ff0000", -2)).toBe("#00ff00");
    expect(mixColor("#00ff00", "#ff0000", Number.NaN)).toBe("#00ff00");
  });

  it.each(["red", "rgb(1,2,3)", "", "#12", "#gggggg"])("returns an unparsable colour %j unchanged", (base) => {
    expect(mixColor(base, "#ff0000", 0.2)).toBe(base);
  });

  it("returns the first colour unchanged when the second cannot be read", () => {
    expect(mixColor("#00ff00", "nope", 0.5)).toBe("#00ff00");
  });
});

describe("headColor", () => {
  const luminance = (hex: string) => {
    const [r, g, b] = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16) / 255);
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
  };

  it("is a lighter version of a dark or mid colour", () => {
    expect(headColor("#007700")).not.toBe("#007700");
    expect(luminance(headColor("#007700"))).toBeGreaterThan(luminance("#007700"));
  });

  it("is a darker version of a very light colour, so it still stands out", () => {
    expect(luminance(headColor("#f5f5f5"))).toBeLessThan(luminance("#f5f5f5"));
  });

  it("always differs enough from the body to see", () => {
    ["#00ff00", "#ff0000", "#3366ff", "#ffffff", "#000000", "#ffff00", "#808080"].forEach((body) => {
      expect(Math.abs(luminance(headColor(body)) - luminance(body))).toBeGreaterThan(0.08);
    });
  });

  it("returns a valid hex colour", () => {
    expect(headColor("#00ff00")).toMatch(/^#[0-9a-f]{6}$/);
  });

  it("accepts the short form", () => {
    expect(headColor("#0f0")).toBe(headColor("#00ff00"));
  });

  it.each(["red", "", "#12"])("returns an unparsable colour %j unchanged", (base) => {
    expect(headColor(base)).toBe(base);
  });
});

describe("shadeColor", () => {
  it("darkens by the factor", () => {
    expect(shadeColor("#80c0ff", 0.5)).toBe("#4060 80".replace(" ", ""));
  });

  it("leaves a colour alone at factor 1", () => {
    expect(shadeColor("#80c0ff", 1)).toBe("#80c0ff");
  });

  it("clamps the factor into 0..1", () => {
    expect(shadeColor("#80c0ff", 3)).toBe("#80c0ff");
    expect(shadeColor("#80c0ff", -1)).toBe("#000000");
  });

  it("accepts the short form", () => {
    expect(shadeColor("#fff", 0.5)).toBe("#808080");
  });

  it.each(["red", "", "#12"])("returns an unparsable colour %j unchanged", (base) => {
    expect(shadeColor(base, 0.5)).toBe(base);
  });
});

describe("contrastColor", () => {
  it("is dark on a light colour and light on a dark colour", () => {
    expect(contrastColor("#f0f0f0")).toBe("#0b0d17");
    expect(contrastColor("#101010")).toBe("#ffffff");
  });

  it("treats a bright green as light", () => {
    expect(contrastColor("#00ff00")).toBe("#0b0d17");
  });

  it("falls back to dark for an unparsable colour", () => {
    expect(contrastColor("nope")).toBe("#0b0d17");
  });
});

describe("lightenColor", () => {
  it("moves a colour toward white by the given share", () => {
    expect(lightenColor("#000000", 0.5)).toBe("#808080");
    expect(lightenColor("#ff0000", 0.5)).toBe("#ff8080");
  });

  it("leaves a colour alone at 0 and makes it white at 1", () => {
    expect(lightenColor("#336699", 0)).toBe("#336699");
    expect(lightenColor("#336699", 1)).toBe("#ffffff");
  });

  it("keeps a share outside 0..1 inside it", () => {
    expect(lightenColor("#000000", 5)).toBe("#ffffff");
    expect(lightenColor("#336699", -2)).toBe("#336699");
  });

  it("returns what is not a hex colour unchanged", () => {
    expect(lightenColor("red", 0.5)).toBe("red");
  });
});
