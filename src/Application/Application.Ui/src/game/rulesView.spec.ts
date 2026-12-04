import { describe, expect, it } from "vitest";
import type { SettingSchema } from "@/composables/useGameSettings";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { appliesKey, categoryKey, categoryLabel, changedCounts, controlOf, isShown, listedCategories, parseNumber, pendingText, ruleDescription, ruleLabel, SETTING_UNITS, unitKey, unitLabel, visibleGroups } from "./rulesView";

const setting = (key: string, extra: Partial<SettingSchema> = {}): SettingSchema => ({
  key,
  category: "Shots",
  label: key,
  type: "number",
  applies: "live",
  default: 1,
  ...extra,
});

const groups = new Map<string, SettingSchema[]>([
  [
    "Shots",
    [
      setting("snakeRules.shotCostMass", { label: "Mass a shot costs at least", type: "integer", min: 0, max: 1000 }),
      setting("snakeRules.shotCooldownMilliseconds", { label: "Time between two volleys", description: "Cooldown of a shot" }),
    ],
  ],
  [
    "Damage",
    [
      setting("massDamage.bodyShare", { category: "Damage", label: "Body share" }),
      setting("massDamage.sizeRatioExponent", { category: "Damage", label: "Size ratio exponent", advanced: true }),
    ],
  ],
  ["Bots", [setting("bots.sight", { category: "Bots", label: "Sight", advanced: true })]],
]);

const noFilter = { query: "", advanced: false, changedOnly: false };
const labelOf = (entry: SettingSchema) => entry.label;
const keysOf = (shown: Array<{ settings: SettingSchema[] }>) => shown.flatMap((group) => group.settings.map((entry) => entry.key));

describe("controlOf", () => {
  it("is a switch for a boolean", () => {
    expect(controlOf({ type: "boolean" })).toEqual({ kind: "switch" });
  });

  it("is a number field with a slider only when both ends of the range are known", () => {
    expect(controlOf({ type: "number", min: 0, max: 1, step: 0.01 })).toEqual({ kind: "number", slider: true, step: 0.01 });
    expect(controlOf({ type: "number", min: 0 })).toEqual({ kind: "number", slider: false, step: undefined });
    expect(controlOf({ type: "number", max: 5 })).toMatchObject({ kind: "number", slider: false });
  });

  it("steps an integer by one unless the schema says otherwise", () => {
    expect(controlOf({ type: "integer", min: 0, max: 10 })).toEqual({ kind: "number", slider: true, step: 1 });
    expect(controlOf({ type: "integer", step: 5 })).toEqual({ kind: "number", slider: false, step: 5 });
  });

  it("is a formula field for a formula, whatever its output range", () => {
    expect(controlOf({ type: "formula", min: 0, max: 1e6 })).toEqual({ kind: "formula" });
  });
});

describe("parseNumber", () => {
  it("reads typed numbers, a comma as the decimal point too, and refuses anything else", () => {
    expect(parseNumber("2.5")).toBe(2.5);
    expect(parseNumber(" 0,25 ")).toBe(0.25);
    expect(parseNumber(7)).toBe(7);
    expect(parseNumber("")).toBeNull();
    expect(parseNumber("abc")).toBeNull();
    expect(parseNumber(Number.NaN)).toBeNull();
  });
});

describe("labels", () => {
  it("prefer the locale's label, then the server's", () => {
    const translate = (path: string) => (path === "admin.rules.labels.snakeRules.shotRange" ? "Alcance" : null);
    expect(ruleLabel({ key: "snakeRules.shotRange", label: "Shot range" }, translate)).toBe("Alcance");
    expect(ruleLabel({ key: "snakeRules.other", label: "Other" }, translate)).toBe("Other");
  });

  it("name categories by a camel case key, falling back to the server's name", () => {
    expect(categoryKey("Rooms and map")).toBe("roomsAndMap");
    expect(categoryKey("Shots")).toBe("shots");
    expect(categoryLabel("Shots", (path) => (path === "admin.rules.categoryNames.shots" ? "Tiros" : null))).toBe("Tiros");
    expect(categoryLabel("World events", () => null)).toBe("World events");
  });

  it("name every category of the schema in English and Portuguese", () => {
    // The categories the manager lists (SettingCategories in Domain.Game). The owner-only one, Bots, is named by the server alone: the locale
    // files reach every browser, and bots pass for people.
    const fixture = ["Movement", "Size", "Boost", "Shots", "Damage", "Healing", "Food", "Rooms and map", "Spawn", "World events", "Perks", "Survival", "Progression", "Coins", "Kept lives"];
    for (const messages of [en, pt]) {
      const names = messages.admin.rules.categoryNames as Record<string, string>;
      const missing = fixture.filter((category) => !names[categoryKey(category)]);
      expect(missing).toEqual([]);
      expect(names).not.toHaveProperty("bots");
    }
    expect(Object.keys(pt.admin.rules.categoryNames)).toEqual(Object.keys(en.admin.rules.categoryNames));
  });

  // That every setting of the schema has a label and a description in both locales: src/locales/settingKeys.spec.ts.

  it("prefer the locale's description, then the server's, then none", () => {
    const translate = (path: string) => (path === "admin.rules.descriptions.snakeRules.shotRange" ? "Até onde um tiro voa." : null);
    expect(ruleDescription({ key: "snakeRules.shotRange", description: "How far a shot flies." }, translate)).toBe("Até onde um tiro voa.");
    expect(ruleDescription({ key: "snakeRules.other", description: "Other." }, translate)).toBe("Other.");
    expect(ruleDescription({ key: "snakeRules.other" }, translate)).toBe("");
  });

  it("in Portuguese, prefer the server's Portuguese of an owner-only setting, falling back to the server's English", () => {
    const none = () => null;
    const owners = { key: "bots.shotChance", label: "Shot chance", description: "How likely.", labelPt: "Chance de tiro", descriptionPt: "Quão provável." };
    expect(ruleLabel(owners, none, "pt")).toBe("Chance de tiro");
    expect(ruleDescription(owners, none, "pt")).toBe("Quão provável.");
    expect(ruleLabel(owners, none, "en")).toBe("Shot chance");
    expect(ruleDescription(owners, none, "en")).toBe("How likely.");
    expect(ruleLabel({ key: "bots.shotChance", label: "Shot chance" }, none, "pt")).toBe("Shot chance");
    expect(ruleDescription({ key: "bots.shotChance", description: "How likely." }, none, "pt")).toBe("How likely.");
  });

  it("say every unit of the schema in words of the locale, falling back to the server's code", () => {
    // The units a [Setting] may name (SettingUnits in Domain.Game).
    expect([...SETTING_UNITS].sort()).toEqual(["%", "coins", "count", "deg", "deg/s", "h", "mass", "min", "ms", "rad", "s", "share", "units", "x", "xp"]);
    for (const messages of [en, pt]) {
      const units = messages.admin.rules.units as Record<string, string>;
      expect(SETTING_UNITS.filter((unit) => !units[unitKey(unit) ?? ""])).toEqual([]);
    }
    expect(Object.keys(pt.admin.rules.units)).toEqual(Object.keys(en.admin.rules.units));
    expect(unitLabel("deg/s", (path) => (path === "admin.rules.units.degPerSecond" ? "°/s" : null))).toBe("°/s");
    expect(unitLabel("furlongs", () => "x")).toBe("furlongs");
    expect(unitLabel(undefined, () => "x")).toBe("");
  });

  it("have a Portuguese label for every formula input and formula text", () => {
    expect(Object.keys(pt.admin.rules.inputs)).toEqual(Object.keys(en.admin.rules.inputs));
    expect(Object.keys(pt.admin.rules.formula)).toEqual(Object.keys(en.admin.rules.formula));
  });

  it("put a chip only on settings that do not take effect at once", () => {
    expect(appliesKey("live")).toBeNull();
    expect(appliesKey("nextLife")).toBe("admin.rules.applies.nextLife");
    expect(appliesKey("restart")).toBe("admin.rules.applies.restart");
  });
});

describe("filtering", () => {
  it("hides advanced settings unless asked for", () => {
    const advanced = setting("x", { advanced: true });
    expect(isShown(advanced, noFilter, new Set(), "x")).toBe(false);
    expect(isShown(advanced, { ...noFilter, advanced: true }, new Set(), "x")).toBe(true);
  });

  it("shows only changed ones when asked", () => {
    expect(isShown(setting("a"), { ...noFilter, changedOnly: true }, new Set(["b"]), "a")).toBe(false);
    expect(isShown(setting("b"), { ...noFilter, changedOnly: true }, new Set(["b"]), "b")).toBe(true);
  });

  it("searches the label, the server label, the key and the description, ignoring case", () => {
    const entry = setting("snakeRules.shotRange", { label: "Shot range", description: "How far a shot flies" });
    expect(isShown(entry, { ...noFilter, query: "ALCANCE" }, new Set(), "Alcance do tiro")).toBe(true);
    expect(isShown(entry, { ...noFilter, query: "shot range" }, new Set(), "Alcance do tiro")).toBe(true);
    expect(isShown(entry, { ...noFilter, query: "snakerules.shot" }, new Set(), "x")).toBe(true);
    expect(isShown(entry, { ...noFilter, query: "flies" }, new Set(), "x")).toBe(true);
    expect(isShown(entry, { ...noFilter, query: "meteor" }, new Set(), "x")).toBe(false);
  });

  it("searches and filters a formula like any setting", () => {
    const formula = setting("snakeRules.shotCostFormula", { type: "formula", label: "Shot cost formula", default: "max(1, mass)" });
    expect(isShown(formula, { ...noFilter, query: "cost formula" }, new Set(), "x")).toBe(true);
    expect(isShown(formula, { ...noFilter, changedOnly: true }, new Set(["snakeRules.shotCostFormula"]), "x")).toBe(true);
    expect(isShown(formula, { ...noFilter, changedOnly: true }, new Set(), "x")).toBe(false);
  });

  it("shows the selected category, or every match of every category while searching", () => {
    expect(keysOf(visibleGroups(groups, "Shots", noFilter, new Set(), labelOf))).toEqual(["snakeRules.shotCostMass", "snakeRules.shotCooldownMilliseconds"]);
    expect(keysOf(visibleGroups(groups, "Shots", { ...noFilter, query: "share" }, new Set(), labelOf))).toEqual(["massDamage.bodyShare"]);
    expect(keysOf(visibleGroups(groups, "Shots", { ...noFilter, query: "s", advanced: true }, new Set(), labelOf))).toContain("massDamage.sizeRatioExponent");
    expect(visibleGroups(groups, "Shots", { ...noFilter, query: "s" }, new Set(), labelOf).map((group) => group.category)).toEqual(["Shots", "Damage"]);
  });

  it("lists categories with a setting the advanced switch lets through, and counts changed ones in each", () => {
    expect(listedCategories(groups, false)).toEqual(["Shots", "Damage"]);
    expect(listedCategories(groups, true)).toEqual(["Shots", "Damage", "Bots"]);
    const changed = new Set(["snakeRules.shotCostMass", "massDamage.sizeRatioExponent"]);
    expect(Object.fromEntries(changedCounts(groups, changed, false))).toEqual({ Shots: 1, Damage: 0, Bots: 0 });
    expect(Object.fromEntries(changedCounts(groups, changed, true))).toEqual({ Shots: 1, Damage: 1, Bots: 0 });
  });
});

describe("pendingText", () => {
  it("counts the edits waiting to be saved, one in the singular", () => {
    expect(pendingText(1)).toEqual({ key: "admin.rules.pendingOne" });
    expect(pendingText(4)).toEqual({ key: "admin.rules.pending", params: { count: 4 } });
  });
});
