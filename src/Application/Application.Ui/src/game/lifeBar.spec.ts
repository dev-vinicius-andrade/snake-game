import { describe, expect, it } from "vitest";
import { CRITICAL_MASS, LIFE_FLOOR, lifeBar, lifeMassLabel, lifePeak } from "./lifeBar";

describe("lifePeak", () => {
  it("keeps the most mass this life has had", () => {
    expect(lifePeak(0, 12)).toBe(12);
    expect(lifePeak(120, 80)).toBe(120);
    expect(lifePeak(120, Number.NaN)).toBe(120);
  });
});

describe("lifeBar", () => {
  it("is full at the best of this life and shorter after a loss", () => {
    expect(lifeBar(200, 200)).toEqual({ fill: 1, level: "good" });
    expect(lifeBar(150, 200)).toEqual({ fill: 0.75, level: "good" });
  });

  it("turns low under four tenths of the best", () => {
    expect(lifeBar(60, 200).level).toBe("low");
    expect(lifeBar(80, 200).level).toBe("good");
  });

  it("is critical when one shot on the head may be the last, whatever the best was", () => {
    expect(lifeBar(CRITICAL_MASS, 12).level).toBe("critical");
    expect(lifeBar(CRITICAL_MASS + 1, 12).level).not.toBe("critical");
  });

  it("starts low for a new snake and fills by eating", () => {
    expect(lifeBar(0, 0)).toEqual({ fill: 0, level: "critical" });
    expect(lifeBar(LIFE_FLOOR / 2, LIFE_FLOOR / 2).fill).toBe(0.5);
    expect(lifeBar(LIFE_FLOOR, LIFE_FLOOR).fill).toBe(1);
  });

  it("never leaves 0 to 1, whatever it is given", () => {
    expect(lifeBar(500, 100).fill).toBe(1);
    expect(lifeBar(-5, 100).fill).toBe(0);
    expect(lifeBar(Number.NaN, 100).fill).toBe(0);
  });
});

describe("lifeMassLabel", () => {
  it("is the mass as a whole number for the small figure next to the bar", () => {
    expect(lifeMassLabel(120)).toBe("120");
    expect(lifeMassLabel(37.6)).toBe("38");
  });

  it("is 0 for a mass that is nothing, negative or not a number", () => {
    expect(lifeMassLabel(0)).toBe("0");
    expect(lifeMassLabel(-3)).toBe("0");
    expect(lifeMassLabel(Number.NaN)).toBe("0");
  });
});
