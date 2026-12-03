import { describe, expect, it } from "vitest";
import { levelPercent, parseLevel, parseStanding, parseXpEarned } from "./progress";

describe("parseLevel", () => {
  it("reads a level from 1 and drops fractions", () => {
    expect(parseLevel(7)).toBe(7);
    expect(parseLevel(3.8)).toBe(3);
  });

  it.each([null, undefined, 0, -2, "4", Number.NaN])("gives nothing for %o", (raw) => {
    expect(parseLevel(raw)).toBeNull();
  });
});

describe("parseStanding", () => {
  it("reads where an account stands", () => {
    expect(parseStanding({ total: 350, level: 3, intoLevel: 50, forNext: 300 })).toEqual({ total: 350, level: 3, intoLevel: 50, forNext: 300 });
  });

  it("makes what is missing zero, as long as there is a level", () => {
    expect(parseStanding({ level: 30 })).toEqual({ total: 0, level: 30, intoLevel: 0, forNext: 0 });
  });

  it.each([null, "level", {}, { level: 0 }, { total: 10 }])("gives nothing for %o", (raw) => {
    expect(parseStanding(raw)).toBeNull();
  });
});

describe("parseXpEarned", () => {
  it("reads the experience a life gave and the standing after it", () => {
    expect(parseXpEarned({ earned: 230, total: 230, level: 2, intoLevel: 130, forNext: 200, leveledUp: true })).toEqual({
      earned: 230,
      total: 230,
      level: 2,
      intoLevel: 130,
      forNext: 200,
      leveledUp: true,
    });
  });

  it("reads the part of the rule mechanics, and leaves it out when none or not a number", () => {
    expect(parseXpEarned({ earned: 190, level: 2, rules: 90.7 })?.rules).toBe(90);
    expect(parseXpEarned({ earned: 190, level: 2, rules: 0 })).not.toHaveProperty("rules");
    expect(parseXpEarned({ earned: 190, level: 2, rules: "90" })).not.toHaveProperty("rules");
  });

  it("takes a level up only from true", () => {
    expect(parseXpEarned({ earned: 5, level: 2, leveledUp: "yes" })?.leveledUp).toBe(false);
  });

  it.each([null, {}, { earned: 0, level: 2 }, { earned: 12 }, { earned: "5", level: 2 }])("gives nothing for %o", (raw) => {
    expect(parseXpEarned(raw)).toBeNull();
  });
});

describe("levelPercent", () => {
  it("is the share of the level that is done", () => {
    expect(levelPercent({ total: 350, level: 3, intoLevel: 50, forNext: 300 })).toBe(17);
  });

  it("is full at the highest level, and never beyond", () => {
    expect(levelPercent({ total: 50_000, level: 30, intoLevel: 0, forNext: 0 })).toBe(100);
    expect(levelPercent({ total: 0, level: 1, intoLevel: 500, forNext: 100 })).toBe(100);
  });
});
