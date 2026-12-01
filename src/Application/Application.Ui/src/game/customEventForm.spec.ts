import { describe, expect, it } from "vitest";
import {
  DEFAULT_LIMITS,
  amountRange,
  estimateCost,
  freeId,
  goldRushExample,
  idProblem,
  isDangerous,
  newEffect,
  newRecipe,
  optionsFrom,
  recipeFrom,
  recipeName,
  toRequestBody,
} from "./customEventForm";

describe("newRecipe and newEffect", () => {
  it("start from the server's defaults, off, with one food rain", () => {
    const recipe = newRecipe("spring");
    expect(recipe).toMatchObject({ id: "spring", status: "Off", version: 1, place: "Circle", radius: 400, durationSeconds: 40, warningSeconds: 5, minIntervalSeconds: 300, maxIntervalSeconds: 600 });
    expect(recipe.effects.map((effect) => effect.block)).toEqual(["FoodRain"]);
  });

  it("gives an area effect the first power-up offered, with an amount in its range", () => {
    const kinds = [{ effect: "Armor", maxAmount: 1, isShare: true, isSwitch: false }];
    expect(newEffect("AreaEffect", kinds)).toMatchObject({ block: "AreaEffect", effect: "Armor", amount: 0.5 });
    expect(newEffect("AreaEffect", [{ effect: "AutoFire", maxAmount: 0, isShare: false, isSwitch: true }]).amount).toBe(0);
    expect(newEffect("Strikes")).toMatchObject({ count: 8, strikeRadius: 90, warningMilliseconds: 1500, aimedShare: 0.25, look: "Lightning", headsToo: false });
  });
});

describe("goldRushExample", () => {
  it("is the gold rush of the doc: circle r 400, 40 s, warning 5 s, rich food 12/s worth 4, 8 lightning strikes body only, Trial", () => {
    const rush = goldRushExample();
    expect(rush).toMatchObject({ id: "gold-rush", status: "Trial", place: "Circle", radius: 400, durationSeconds: 40, warningSeconds: 5, nameEn: "Gold rush" });
    expect(rush.effects).toHaveLength(2);
    expect(rush.effects[0]).toMatchObject({ block: "FoodRain", perSecond: 12, valueFactor: 4 });
    expect(rush.effects[1]).toMatchObject({ block: "Strikes", count: 8, strikeRadius: 90, look: "Lightning", headsToo: false });
    expect(isDangerous(rush)).toBe(false);
  });
});

describe("idProblem and freeId", () => {
  it("wants 2 to 40 small letters, digits or dashes, never a built-in name", () => {
    expect(idProblem("gold-rush")).toBeNull();
    expect(idProblem("a")).toBe("idFormat");
    expect(idProblem("Gold")).toBe("idFormat");
    expect(idProblem("vault")).toBe("idBuiltIn");
  });

  it("finds an id not taken", () => {
    expect(freeId([], "gold-rush")).toBe("gold-rush");
    expect(freeId(["gold-rush", "gold-rush-2"], "gold-rush")).toBe("gold-rush-3");
  });
});

describe("estimateCost", () => {
  it("works out what the server's CostOf does", () => {
    // 8 strikes over 40 s: 0.2 a second, ceil(0.2 * 1.5) = 1 alive; danger ceil(0.2) * (2 * 90 / 15) = 12.
    expect(estimateCost(goldRushExample())).toEqual({ objects: 1, snapshotBytes: 105, danger: 12 });
  });

  it("counts a head hit as 60 more danger a second, and caps the strikes alive", () => {
    const recipe = goldRushExample();
    recipe.effects[1].headsToo = true;
    expect(estimateCost(recipe).danger).toBe(72);
    recipe.effects = [{ ...newEffect("Strikes"), count: 40, warningMilliseconds: 10_000, toSecond: 1 }, { ...newEffect("Strikes"), count: 40, warningMilliseconds: 10_000, toSecond: 1 }];
    expect(estimateCost(recipe, DEFAULT_LIMITS).objects).toBe(40);
  });

  it("is nothing but the entry for a recipe with no strikes", () => {
    expect(estimateCost(newRecipe())).toEqual({ objects: 0, snapshotBytes: 60, danger: 0 });
  });
});

describe("isDangerous", () => {
  it("is a strike block that hits heads too", () => {
    const recipe = newRecipe();
    expect(isDangerous(recipe)).toBe(false);
    recipe.effects.push({ ...newEffect("Strikes"), headsToo: true });
    expect(isDangerous(recipe)).toBe(true);
  });
});

describe("toRequestBody", () => {
  it("trims, leaves out empty optional texts, a tint with no colour, a whole-event end and another block's effect", () => {
    const recipe = { ...newRecipe(" spring "), nameEn: " Spring ", namePt: "  ", textEn: " {n} now ", tintColour: "", tintAlpha: 0.3 };
    recipe.effects = [{ ...newEffect("FoodRain"), effect: "Armor" }, { ...newEffect("AreaEffect"), effect: "Armor", amount: 0.5, toSecond: 10 }];
    const body = toRequestBody(recipe);
    expect(body.id).toBe("spring");
    expect(body.nameEn).toBe("Spring");
    expect(body.textEn).toBe("{n} now");
    expect("namePt" in body).toBe(false);
    expect("textPt" in body).toBe(false);
    expect("tintColour" in body).toBe(false);
    expect("tintAlpha" in body).toBe(false);
    expect("effect" in body.effects[0]).toBe(false);
    expect("toSecond" in body.effects[0]).toBe(false);
    expect(body.effects[1]).toMatchObject({ effect: "Armor", amount: 0.5, toSecond: 10 });
  });

  it("keeps a tint with a colour, its strength 0 when none was given", () => {
    expect(toRequestBody({ ...newRecipe(), tintColour: "#102030", tintAlpha: null })).toMatchObject({ tintColour: "#102030", tintAlpha: 0 });
  });
});

describe("recipeFrom and optionsFrom", () => {
  it("makes a recipe whole for the form, and refuses what is not one", () => {
    const recipe = recipeFrom({ id: "x1", status: "Live", nameEn: "X", effects: [{ block: "AreaEffect", effect: "Magnet", amount: 3 }, null] });
    expect(recipe).toMatchObject({ id: "x1", status: "Live", nameEn: "X", namePt: "", radius: 400, compass: true });
    expect(recipe!.effects).toHaveLength(1);
    expect(recipe!.effects[0]).toMatchObject({ block: "AreaEffect", effect: "Magnet", amount: 3, toSecond: null });
    expect(recipeFrom(null)).toBeNull();
    expect(recipeFrom({ nameEn: "no id" })).toBeNull();
  });

  it("reads the options, keeping the defaults for what is missing", () => {
    const options = optionsFrom({ sounds: ["shower", "rush"], effects: [{ effect: "Armor", maxAmount: 1, isShare: true }, { nope: 1 }], limits: { maxEffects: 4 } });
    expect(options.sounds).toEqual(["shower", "rush"]);
    expect(options.effects).toEqual([{ effect: "Armor", maxAmount: 1, isShare: true, isSwitch: false }]);
    expect(options.limits.maxEffects).toBe(4);
    expect(options.limits.maxAreaRadius).toBe(2000);
    expect(optionsFrom(null).places).toEqual(["Map", "Circle", "AroundSnake"]);
  });
});

describe("amountRange and recipeName", () => {
  it("gives a share 0 to 1, a switch nothing, others up to their max", () => {
    expect(amountRange({ effect: "Armor", maxAmount: 1, isShare: true, isSwitch: false })).toMatchObject({ min: 0.01, max: 0.99 });
    expect(amountRange({ effect: "AutoFire", maxAmount: 0, isShare: false, isSwitch: true })).toBeNull();
    expect(amountRange({ effect: "Magnet", maxAmount: 1000, isShare: false, isSwitch: false })).toMatchObject({ min: 1, max: 1000 });
    expect(amountRange(undefined)).toBeNull();
  });

  it("names a recipe in the language, falling back to English and then the id", () => {
    expect(recipeName({ id: "g", nameEn: "Gold", namePt: "Ouro" }, "pt")).toBe("Ouro");
    expect(recipeName({ id: "g", nameEn: "Gold", namePt: "" }, "pt")).toBe("Gold");
    expect(recipeName({ id: "g", nameEn: "", namePt: null }, "en")).toBe("g");
  });
});
