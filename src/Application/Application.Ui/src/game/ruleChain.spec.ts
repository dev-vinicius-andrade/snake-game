import { describe, expect, it } from "vitest";
import type { ConditionField } from "./conditionBuilder";
import { effectIndexOf, effectSummary, paceSummary, partOfPath, partsWithProblems, thenPart } from "./ruleChain";
import { problemsByPath, ruleOptionsFrom, type RuleEffect } from "./ruleMechanics";

const options = ruleOptionsFrom({
  triggers: [{ name: "Eat", inputs: [{ name: "foodValue", min: 0, max: 20 }] }],
  commonInputs: [{ name: "mass", min: 0, max: 5000 }],
  effects: [
    { name: "GiveMass", fields: ["amount"] },
    { name: "TakeMass", fields: ["amount", "canKill"] },
    { name: "PowerUp", fields: ["kind", "seconds"] },
  ],
  targets: ["Self", "Other"],
  powerUpKinds: ["ExtraShots"],
});
const fields: ConditionField[] = [{ name: "mass", kind: "number", source: "moment", label: "My mass" }];
const words = { effect: (name: string) => `<${name}>`, kind: (name: string) => `[${name}]` };
const effect = (patch: Partial<RuleEffect>): RuleEffect => ({ effect: "GiveMass", target: "Self", canKill: false, headsToo: false, ...patch });

describe("partOfPath", () => {
  it.each([
    ["id", "identity"],
    ["nameEn", "identity"],
    ["namePt", "identity"],
    ["description", "identity"],
    ["status", "identity"],
    ["trigger", "when"],
    ["when", "onlyIf"],
    ["chance", "pace"],
    ["cooldownSeconds", "pace"],
    ["mostPerLife", "pace"],
    ["everySeconds", "pace"],
    ["effects[0]", "then-0"],
    ["effects[1].amount", "then-1"],
    ["effects", null],
    ["", null],
    ["somethingElse", null],
  ])("puts %s in %s", (path, part) => {
    expect(partOfPath(path)).toBe(part);
  });

  it("reads the effect index of a Then part only", () => {
    expect(effectIndexOf(thenPart(3))).toBe(3);
    expect(effectIndexOf("pace")).toBeNull();
    expect(effectIndexOf(null)).toBeNull();
  });
});

describe("partsWithProblems", () => {
  it("marks the parts of the problems on shown paths only", () => {
    const map = problemsByPath(["effects[1].amount: Bad.", "chance: Too high.", "effects[7].amount: Gone.", "effects: Too many.", "Odd."]);
    const shown = ["chance", "effects", "effects[1].amount"];

    expect([...partsWithProblems(map, shown)].sort()).toEqual(["pace", "then-1"]);
  });
});

describe("effectSummary", () => {
  it("is the effect's label and its numbers in words", () => {
    expect(effectSummary(effect({ amount: "10" }), options, fields, words)).toBe("<GiveMass> · 10");
    expect(effectSummary(effect({ amount: "2 * mass" }), options, fields, words)).toBe("<GiveMass> · 2 × My mass");
    expect(effectSummary(effect({ effect: "TakeMass", amount: "massSpent / 2", canKill: true }), options, fields, words)).toBe("<TakeMass> · massSpent / 2");
  });

  it("names the power-up, and leaves out an empty number", () => {
    expect(effectSummary(effect({ effect: "PowerUp", kind: "ExtraShots", seconds: "3" }), options, fields, words)).toBe("<PowerUp> · [ExtraShots] · 3");
    expect(effectSummary(effect({ amount: " " }), options, fields, words)).toBe("<GiveMass>");
  });

  it("shortens a long expression", () => {
    const shown = effectSummary(effect({ amount: "clamp(mass / 3, 1, 100) + mass * mass" }), options, fields, words);
    expect(shown.endsWith("…")).toBe(true);
    expect(shown.length).toBeLessThanOrEqual("<GiveMass> · ".length + 24);
  });
});

describe("paceSummary", () => {
  const pace = {
    chance: (n: number) => `${n}%`,
    cooldown: (n: number) => `wait ${n}s`,
    mostPerLife: (n: number) => `${n} per life`,
    every: (n: number) => `every ${n}s`,
  };

  it("says the chance in %, the cooldown and the most per life", () => {
    expect(paceSummary({ trigger: "Eat", chance: 0.5, cooldownSeconds: 10, mostPerLife: 5, everySeconds: 30 }, pace)).toBe("50% · wait 10s · 5 per life");
  });

  it("adds how often for a Tick rule", () => {
    expect(paceSummary({ trigger: "Tick", chance: 1, cooldownSeconds: 0, mostPerLife: 1000, everySeconds: 30 }, pace)).toBe("100% · wait 0s · 1000 per life · every 30s");
  });
});
