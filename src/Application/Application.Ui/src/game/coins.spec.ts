import { describe, expect, it } from "vitest";
import { parseCoinsEarned } from "./coins";

describe("parseCoinsEarned", () => {
  it("reads the coins a life gave and the balance", () => {
    expect(parseCoinsEarned({ earned: 32, balance: 480 })).toEqual({ earned: 32, balance: 480 });
  });

  it.each([null, undefined, "coins", {}, { earned: 0, balance: 10 }, { earned: -3 }, { earned: "5" }, { earned: Number.NaN }])("gives nothing for %o", (raw) => {
    expect(parseCoinsEarned(raw)).toBeNull();
  });

  it("makes a balance that is not a number zero, and drops fractions", () => {
    expect(parseCoinsEarned({ earned: 5.9, balance: "many" })).toEqual({ earned: 5, balance: 0 });
  });
});
