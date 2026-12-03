import { describe, expect, it } from "vitest";
import { coinParts, parseCoinsEarned } from "./coins";

describe("parseCoinsEarned", () => {
  it("reads the coins a life gave and the balance", () => {
    expect(parseCoinsEarned({ earned: 32, balance: 480 })).toEqual({ earned: 32, balance: 480 });
  });

  it.each([null, undefined, "coins", {}, { earned: 0, balance: 10 }, { earned: -3 }, { earned: "5" }, { earned: Number.NaN }])("gives nothing for %o", (raw) => {
    expect(parseCoinsEarned(raw)).toBeNull();
  });

  it("reads what the coins are for, when the server says", () => {
    expect(parseCoinsEarned({ earned: 59, balance: 480, life: 14, achievements: 25, daily: 20 })).toEqual({
      earned: 59,
      balance: 480,
      parts: { life: 14, achievements: 25, daily: 20 },
    });
  });

  it("reads the part of the rule mechanics, and leaves it out when none", () => {
    expect(parseCoinsEarned({ earned: 40, balance: 90, rules: 40 })?.parts).toEqual({ life: 0, achievements: 0, daily: 0, rules: 40 });
    expect(parseCoinsEarned({ earned: 14, balance: 90, life: 14, rules: 0 })?.parts).toEqual({ life: 14, achievements: 0, daily: 0 });
  });

  it("has no parts when an older server says none", () => {
    expect(parseCoinsEarned({ earned: 32, balance: 480 })?.parts).toBeUndefined();
  });

  it("lists the parts that gave something, the life first", () => {
    expect(coinParts({ earned: 45, balance: 0, parts: { life: 0, achievements: 25, daily: 20 } })).toEqual([
      { part: "achievements", coins: 25 },
      { part: "daily", coins: 20 },
    ]);
    expect(coinParts({ earned: 14, balance: 0, parts: { life: 14, achievements: 0, daily: 0 } })).toEqual([{ part: "life", coins: 14 }]);
    expect(coinParts({ earned: 14, balance: 0 })).toEqual([]);
  });

  it("makes a balance that is not a number zero, and drops fractions", () => {
    expect(parseCoinsEarned({ earned: 5.9, balance: "many" })).toEqual({ earned: 5, balance: 0 });
  });
});
