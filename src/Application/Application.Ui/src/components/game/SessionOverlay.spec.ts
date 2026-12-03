import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { coinParts, parseCoinsEarned } from "@/game/coins";
import { parseXpEarned, xpParts } from "@/game/progress";

/**
 * What the death screen (SessionOverlay.vue) shows of a life's coins and experience: one line per part that gave something, the part of the rule
 * mechanics among them (docs/RULE_MECHANICS.md), each with a text in every language.
 */
describe("the death screen's parts", () => {
  it("shows the part of the rules among the coins, after the others", () => {
    const coins = parseCoinsEarned({ earned: 94, balance: 300, life: 14, achievements: 0, daily: 20, rules: 60 })!;

    expect(coinParts(coins)).toEqual([
      { part: "life", coins: 14 },
      { part: "daily", coins: 20 },
      { part: "rules", coins: 60 },
    ]);
  });

  it("shows the part of the rules in the experience, and nothing when there is none", () => {
    expect(xpParts(parseXpEarned({ earned: 190, total: 190, level: 2, intoLevel: 90, forNext: 200, rules: 90 })!)).toEqual([{ part: "rules", xp: 90 }]);
    expect(xpParts(parseXpEarned({ earned: 100, total: 100, level: 2, intoLevel: 0, forNext: 200 })!)).toEqual([]);
  });

  it.each([
    ["en", en],
    ["pt", pt],
  ])("has a text in %s for every part, none of them about bots", (_, messages) => {
    for (const part of ["life", "achievements", "daily", "rules"] as const) {
      expect(messages.shop.earnedFor[part]).toContain("{coins}");
      expect(messages.shop.earnedFor[part].toLowerCase()).not.toContain("bot");
    }
    expect(messages.progress.earnedFor.rules).toContain("{xp}");
    expect(messages.progress.earnedFor.rules.toLowerCase()).not.toContain("bot");
  });
});
