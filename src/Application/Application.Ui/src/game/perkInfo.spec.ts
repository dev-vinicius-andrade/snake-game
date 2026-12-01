import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { ABILITY_EFFECTS, LASTING_ABILITY_EFFECTS, PERK_EFFECTS, PERK_ICON_CHOICES, RESISTANCE_TARGETS, isAbilityEffect, perkIcon, perkIconOf, perkParams, perkTooltipKey, tierInfo, tierLabel } from "./perkInfo";
import { gameIconBody } from "./gameIcons";

describe("perkInfo", () => {
  it("knows an icon for every effect the server has, from the game icons, and a fallback for others", () => {
    for (const effect of PERK_EFFECTS) expect(perkIcon(effect)).toMatch(/^game-icons:/);
    expect(perkIcon("SomethingNew")).toBe("game-icons:sparkles");
  });

  it("gives every effect its own icon", () => {
    expect(new Set(PERK_EFFECTS.map((effect) => perkIcon(effect))).size).toBe(PERK_EFFECTS.length);
  });

  it("shows the icon a perk was given, else the icon of its first effect", () => {
    expect(perkIconOf({ icon: "mdi-skull", effects: [{ effect: "Magnet" }] })).toBe("mdi-skull");
    expect(perkIconOf({ icon: "", effects: [{ effect: "Magnet" }] })).toBe(perkIcon("Magnet"));
    expect(perkIconOf({ effects: [{ effect: "Armor" }] })).toBe(perkIcon("Armor"));
    expect(perkIconOf({ effects: [] })).toBe("game-icons:sparkles");
  });

  it("shows an icon of the game icons too", () => {
    expect(perkIconOf({ icon: "game-icons:crown", effects: [{ effect: "Magnet" }] })).toBe("game-icons:crown");
  });

  it("ignores an icon that is not a Material Design Icons or game icons name", () => {
    expect(perkIconOf({ icon: "skull", effects: [{ effect: "Magnet" }] })).toBe(perkIcon("Magnet"));
    expect(perkIconOf({ icon: "mdi-x y", effects: [] })).toBe("game-icons:sparkles");
    expect(perkIconOf({ icon: "game-icons:Crown", effects: [] })).toBe("game-icons:sparkles");
    expect(perkIconOf({ icon: "game-icons:", effects: [] })).toBe("game-icons:sparkles");
  });

  it("offers only valid, different game icons to pick from, every one of which can be drawn", () => {
    expect(new Set(PERK_ICON_CHOICES).size).toBe(PERK_ICON_CHOICES.length);
    for (const name of PERK_ICON_CHOICES) {
      expect(name).toMatch(/^game-icons:[a-z0-9]+(-[a-z0-9]+)*$/);
      expect(gameIconBody(name), name).toBeTruthy();
    }
  });

  it("has a name, a help text and a tooltip for every effect in both languages", () => {
    for (const messages of [en, pt]) {
      for (const effect of PERK_EFFECTS) {
        const text = (messages as any).perkEffects[effect];
        expect(text?.name, effect).toBeTruthy();
        expect(text?.help, effect).toBeTruthy();
        expect(text?.tooltip, effect).toBeTruthy();
      }
    }
  });

  it("points at the tooltip text of an effect", () => {
    expect(perkTooltipKey("Magnet")).toBe("perkEffects.Magnet.tooltip");
  });

  it("turns an amount into the numbers a tooltip talks about", () => {
    expect(perkParams({ effect: "FasterReload", amount: 0.35, foodsRequired: 25 })).toMatchObject({ amount: 0.35, percent: 35, foods: 25 });
    expect(perkParams({ effect: "ShotSpeed", amount: 0.5, foodsRequired: 12 }).percent).toBe(50);
    expect(perkParams({ effect: "BurstShot", amount: 2, foodsRequired: 30 }).count).toBe(3);
    expect(perkParams({ effect: "ExtraShots", amount: 1, foodsRequired: 15 }).count).toBe(2);
  });

  it("says what regeneration gives a minute, and how many hits on the body a heal pulse gives back, a snake's mass being its life", () => {
    expect(perkParams({ effect: "Regeneration", amount: 3, foodsRequired: 40 }).perMinute).toBe(9);
    expect(perkParams({ effect: "Regeneration", amount: 3, foodsRequired: 40 }, 2).perMinute).toBe(18);
    expect(perkParams({ effect: "HealPulse", amount: 60, foodsRequired: 38, cooldownSeconds: 25 }).hits).toBe(1.5);
    expect(perkParams({ effect: "HealPulse", amount: 60, foodsRequired: 38, cooldownSeconds: 25 }, 2).hits).toBe(3);
  });

  it("rounds odd amounts so a tooltip stays readable", () => {
    expect(perkParams({ effect: "Armor", amount: 0.3333333, foodsRequired: 20 }).percent).toBe(33);
    expect(perkParams({ effect: "BoostSpeed", amount: 0.25000001, foodsRequired: 8 }).amount).toBe(0.25);
  });
});

describe("perkInfo for rewards", () => {
  it("knows the new effects and which of them are cooldown abilities", () => {
    for (const effect of ["Precision", "ExtraLife", "EventResistance", "Plunder", "ShieldBurst", "Dash", "HealPulse", "VacuumBurst"])
      expect(PERK_EFFECTS).toContain(effect);
    expect(ABILITY_EFFECTS).toEqual(["ShieldBurst", "Dash", "HealPulse", "VacuumBurst"]);
    expect(isAbilityEffect("Dash")).toBe(true);
    expect(isAbilityEffect("Armor")).toBe(false);
  });

  it("asks for a duration of the abilities that last, and not of the heal pulse", () => {
    expect(LASTING_ABILITY_EFFECTS).not.toContain("HealPulse");
    expect(LASTING_ABILITY_EFFECTS).toContain("ShieldBurst");
  });

  it("points an event resistance with a target at its own sentence", () => {
    expect(perkTooltipKey("EventResistance", "zone")).toBe("perkEffects.EventResistance.tooltipTarget");
    expect(perkTooltipKey("EventResistance", null)).toBe("perkEffects.EventResistance.tooltip");
    expect(perkTooltipKey("Armor", "zone")).toBe("perkEffects.Armor.tooltip");
  });

  it("has a sentence for each target in both languages", () => {
    for (const messages of [en, pt]) {
      expect((messages as any).perkEffects.EventResistance.tooltipTarget).toBeTruthy();
      for (const target of RESISTANCE_TARGETS) expect((messages as any).game.events[target], target).toBeTruthy();
    }
  });

  it("turns the new amounts into the numbers a tooltip talks about", () => {
    expect(perkParams({ effect: "Precision", amount: 0.4, foodsRequired: 22 }).percent).toBe(40);
    expect(perkParams({ effect: "ExtraLife", amount: 1, foodsRequired: 55 }, 2).lives).toBe(2);
    expect(perkParams({ effect: "ExtraLife", amount: 1, foodsRequired: 55 }, 9).lives).toBe(5);
    expect(perkParams({ effect: "Dash", amount: 0.8, foodsRequired: 18, cooldownSeconds: 15, durationSeconds: 2 })).toMatchObject({ percent: 80, cooldown: 15, duration: 2 });
    expect(perkParams({ effect: "EventResistance", amount: 0.5, foodsRequired: 28 }, 5).percent).toBe(95);
  });
});

describe("reward-only tiers", () => {
  const perk = {
    foodsRequired: 6,
    tiers: [
      { foodsRequired: 12, multiplier: 1.5 },
      { foodsRequired: 24, multiplier: 2, rewardOnly: true },
      { foodsRequired: 48, multiplier: 4, rewardOnly: true },
    ],
  };

  it("does not say foods for the next tier when it can only come from a reward", () => {
    expect(tierInfo(perk, 1)).toEqual({ multiplier: 1, nextFoods: 12, nextRewardOnly: false });
    expect(tierInfo(perk, 2)).toEqual({ multiplier: 1.5, nextFoods: null, nextRewardOnly: true });
    expect(tierInfo(perk, 3)).toEqual({ multiplier: 2, nextFoods: null, nextRewardOnly: true });
  });

  it("has the multiplier of a reward-only tier like any other", () => {
    expect(tierInfo(perk, 4)).toEqual({ multiplier: 4, nextFoods: null, nextRewardOnly: false });
  });

  it("names tiers up to ten with numerals", () => {
    expect([6, 7, 8, 9, 10].map(tierLabel)).toEqual(["VI", "VII", "VIII", "IX", "X"]);
  });

  it("has the sentence about tiers that only a reward gives, in both languages", () => {
    for (const messages of [en, pt]) expect((messages as any).game.perkRewardTier).toBeTruthy();
  });
});

describe("tierLabel", () => {
  it("is the roman numeral of the tier", () => {
    expect([1, 2, 3, 4, 5].map(tierLabel)).toEqual(["I", "II", "III", "IV", "V"]);
    expect(tierLabel(11)).toBe("11");
  });
});

describe("tierInfo", () => {
  const perk = { foodsRequired: 6, tiers: [{ foodsRequired: 24, multiplier: 2 }, { foodsRequired: 12, multiplier: 1.5 }] };

  it("says what a tier multiplies by and what the next one asks for, whatever order the tiers came in", () => {
    expect(tierInfo(perk, 1)).toEqual({ multiplier: 1, nextFoods: 12, nextRewardOnly: false });
    expect(tierInfo(perk, 2)).toEqual({ multiplier: 1.5, nextFoods: 24, nextRewardOnly: false });
    expect(tierInfo(perk, 3)).toEqual({ multiplier: 2, nextFoods: null, nextRewardOnly: false });
  });

  it("is the first tier for a perk that has none, or a tier that does not exist", () => {
    expect(tierInfo({ foodsRequired: 6 }, 1)).toEqual({ multiplier: 1, nextFoods: null, nextRewardOnly: false });
    expect(tierInfo(perk, 9)).toEqual({ multiplier: 2, nextFoods: null, nextRewardOnly: false });
    expect(tierInfo(perk, 0)).toEqual({ multiplier: 1, nextFoods: 12, nextRewardOnly: false });
  });
});

describe("perkParams with a tier", () => {
  it("scales the amount by the tier", () => {
    expect(perkParams({ effect: "Magnet", amount: 60, foodsRequired: 6 }, 1.5)).toMatchObject({ amount: 90, foods: 6 });
    expect(perkParams({ effect: "ExtraShots", amount: 1, foodsRequired: 6 }, 2)).toMatchObject({ count: 3 });
  });

  it("keeps a ratio under what the game allows", () => {
    expect(perkParams({ effect: "Armor", amount: 0.6, foodsRequired: 6 }, 4)).toMatchObject({ amount: 0.95, percent: 95 });
  });

  it("is what it always was without a tier", () => {
    expect(perkParams({ effect: "Magnet", amount: 60, foodsRequired: 6 })).toMatchObject({ amount: 60 });
  });
});
