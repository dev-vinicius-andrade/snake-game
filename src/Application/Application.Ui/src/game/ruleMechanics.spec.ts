import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { toggleOf, withToggle, parseChoices, defaultChoices } from "./roomGameplay";
import {
  DEFAULT_RULE_LIMITS,
  canSaveRule,
  effectFieldsOf,
  effectsSummary,
  fieldKindOf,
  fieldProblem,
  formulaInputsOf,
  listRows,
  newRule,
  newRuleEffect,
  problemsByPath,
  ruleFrom,
  ruleIdProblem,
  ruleLabel,
  ruleOptionsFrom,
  shownPaths,
  toRuleBody,
  trialRules,
  unplacedProblems,
  withEffectName,
  type RuleMechanic,
} from "./ruleMechanics";

const OPTIONS = ruleOptionsFrom({
  triggers: [
    { name: "Eat", inputs: [{ name: "foodValue", min: 0, max: 1000 }] },
    { name: "Kill", inputs: [{ name: "otherMass", min: 0, max: 100000 }, { name: "otherLength", min: 0, max: 192 }] },
    { name: "Tick", inputs: [{ name: "inZone", min: 0, max: 1 }] },
  ],
  commonInputs: [{ name: "mass", min: 0, max: 100000 }, { name: "boosting", min: 0, max: 1 }],
  effects: [
    { name: "GiveMass", fields: ["amount"] },
    { name: "TakeMass", fields: ["amount", "canKill"] },
    { name: "PowerUp", fields: ["kind", "seconds", "amount"] },
    { name: "Strike", fields: ["radius", "warningMilliseconds", "headsToo"] },
    { name: "GiveCoins", fields: ["amount"] },
  ],
  targets: ["Self", "Other"],
  statuses: ["Off", "Trial", "Live"],
  powerUpKinds: ["BoostSpeed", "Armor"],
  settingInputs: ["shotCostMass", "bodyShare"],
  limits: { maxEffects: 3, maxIdLength: 12 },
});

const giantSlayer = (): RuleMechanic => ({
  id: "giant-slayer",
  status: "Trial",
  version: 1,
  nameEn: "Giant slayer",
  namePt: "Mata-gigante",
  description: "Speed for a big kill",
  trigger: "Kill",
  when: "otherMass >= 2 * mass",
  chance: 1,
  cooldownSeconds: 10,
  mostPerLife: 1000,
  everySeconds: null,
  effects: [
    { effect: "PowerUp", target: "Self", kind: "BoostSpeed", seconds: "3", amount: "2", canKill: false, headsToo: false },
    { effect: "GiveCoins", target: "Self", amount: "5", canKill: false, headsToo: false },
  ],
});

describe("ruleOptionsFrom", () => {
  it("reads the options and fills the limits it leaves out from the domain's", () => {
    expect(OPTIONS.triggers.map((trigger) => trigger.name)).toEqual(["Eat", "Kill", "Tick"]);
    expect(OPTIONS.limits.maxEffects).toBe(3);
    expect(OPTIONS.limits.maxIdLength).toBe(12);
    expect(OPTIONS.limits.minIdLength).toBe(DEFAULT_RULE_LIMITS.minIdLength);
    expect(OPTIONS.limits.maxPerLife).toBe(1000);
  });

  it("gives empty lists for an answer it cannot read", () => {
    const options = ruleOptionsFrom("nonsense");
    expect(options.triggers).toEqual([]);
    expect(options.targets).toEqual(["Self", "Other"]);
    expect(options.limits).toEqual(DEFAULT_RULE_LIMITS);
  });
});

describe("ruleFrom", () => {
  it("reads a rule, numbers in expression fields as text", () => {
    const rule = ruleFrom({ ...giantSlayer(), effects: [{ effect: "PowerUp", target: "Self", kind: "BoostSpeed", seconds: 3, amount: "2" }] });
    expect(rule?.effects[0]).toEqual({ effect: "PowerUp", target: "Self", kind: "BoostSpeed", seconds: "3", amount: "2", canKill: false, headsToo: false });
    expect(rule?.when).toBe("otherMass >= 2 * mass");
  });

  it("refuses what is not a rule", () => {
    expect(ruleFrom({ id: "x" })).toBeNull();
    expect(ruleFrom(null)).toBeNull();
  });
});

describe("toRuleBody", () => {
  it("sends only the fields each effect lists, and leaves empty texts out", () => {
    const rule = giantSlayer();
    rule.effects[1] = { ...rule.effects[1], seconds: "9", kind: "Armor" };
    rule.when = "  ";
    rule.namePt = "";
    const body = toRuleBody(rule, OPTIONS);
    expect(body.effects[1]).toEqual({ effect: "GiveCoins", target: "Self", amount: "5", canKill: false, headsToo: false });
    expect(body.when).toBeUndefined();
    expect(body.namePt).toBeUndefined();
    expect(body.everySeconds).toBeUndefined();
  });

  it("sends everySeconds only for Tick", () => {
    const rule = { ...giantSlayer(), trigger: "Tick", everySeconds: 30 };
    expect(toRuleBody(rule, OPTIONS).everySeconds).toBe(30);
    expect(toRuleBody({ ...rule, trigger: "Eat" }, OPTIONS).everySeconds).toBeUndefined();
  });
});

describe("new rules and effects", () => {
  it("starts Off with the first trigger and one effect", () => {
    const rule = newRule("rule", OPTIONS);
    expect(rule).toMatchObject({ id: "rule", status: "Off", version: 1, trigger: "Eat", chance: 1, cooldownSeconds: 0, mostPerLife: 1000 });
    expect(rule.effects).toHaveLength(1);
    expect(rule.effects[0].effect).toBe("GiveMass");
  });

  it("gives a PowerUp the first kind", () => {
    expect(newRuleEffect("PowerUp", OPTIONS).kind).toBe("BoostSpeed");
  });

  it("keeps the target and the fields both effects share when the effect changes", () => {
    const changed = withEffectName({ effect: "GiveMass", target: "Other", amount: "7", canKill: false, headsToo: false }, "TakeMass", OPTIONS);
    expect(changed).toMatchObject({ effect: "TakeMass", target: "Other", amount: "7", canKill: false });
  });
});

describe("effect rows", () => {
  it("show only the fields the effect lists", () => {
    expect(effectFieldsOf("PowerUp", OPTIONS)).toEqual(["kind", "seconds", "amount"]);
    expect(effectFieldsOf("Strike", OPTIONS)).toEqual(["radius", "warningMilliseconds", "headsToo"]);
    expect(effectFieldsOf("Unknown", OPTIONS)).toEqual([]);
  });

  it("draw booleans as switches, kind as a select and the rest as formulas", () => {
    expect(fieldKindOf("canKill")).toBe("switch");
    expect(fieldKindOf("headsToo")).toBe("switch");
    expect(fieldKindOf("kind")).toBe("kind");
    expect(fieldKindOf("seconds")).toBe("expression");
  });
});

describe("formulaInputsOf", () => {
  it("is the trigger's inputs, then the common ones", () => {
    expect(formulaInputsOf("Kill", OPTIONS).map((input) => input.name)).toEqual(["otherMass", "otherLength", "mass", "boosting"]);
    expect(formulaInputsOf("Kill", OPTIONS)[0]).toMatchObject({ min: 0, max: 100000, label: "otherMass" });
  });
});

describe("problems by path", () => {
  const problems = ["when: unknown name 'foo' at 3", "effects[1].amount: must be at most 50", "effects[0]: Other needs a trigger with another snake", "a rule is wrong somewhere"];

  it("land on their fields", () => {
    const map = problemsByPath(problems);
    expect(fieldProblem(map, "when")).toBe("unknown name 'foo' at 3");
    expect(fieldProblem(map, "effects[1].amount")).toBe("must be at most 50");
    expect(fieldProblem(map, "effects[0]")).toBe("Other needs a trigger with another snake");
    expect(fieldProblem(map, "chance")).toBeUndefined();
  });

  it("leaves none behind: what has no field is shown with the form", () => {
    const rule = giantSlayer();
    const map = problemsByPath([...problems, "effects[0].value: not listed for PowerUp"]);
    expect(unplacedProblems(map, shownPaths(rule, OPTIONS))).toEqual(["a rule is wrong somewhere", "effects[0].value: not listed for PowerUp"]);
  });

  it("knows which paths the form shows", () => {
    const paths = shownPaths(giantSlayer(), OPTIONS);
    expect(paths).toContain("effects[0].kind");
    expect(paths).toContain("effects[1].amount");
    expect(paths).not.toContain("effects[1].seconds");
    expect(paths).not.toContain("everySeconds");
    expect(shownPaths({ ...giantSlayer(), trigger: "Tick" }, OPTIONS)).toContain("everySeconds");
  });
});

describe("canSaveRule", () => {
  it("is off while there are problems, an id problem, or a call on its way", () => {
    expect(canSaveRule({ problems: [], idError: "", busy: false })).toBe(true);
    expect(canSaveRule({ problems: ["when: bad"], idError: "", busy: false })).toBe(false);
    expect(canSaveRule({ problems: [], idError: "taken", busy: false })).toBe(false);
    expect(canSaveRule({ problems: [], idError: "", busy: true })).toBe(false);
  });
});

describe("ruleIdProblem", () => {
  it("wants small letters, digits and dashes within the limits", () => {
    expect(ruleIdProblem("giant-slayer", OPTIONS.limits)).toBeNull();
    expect(ruleIdProblem("a", OPTIONS.limits)).toBe("idFormat");
    expect(ruleIdProblem("Giant", OPTIONS.limits)).toBe("idFormat");
    expect(ruleIdProblem("much-too-long-id", OPTIONS.limits)).toBe("idFormat");
  });
});

describe("the list", () => {
  it("has a row per rule with its name, trigger, status and effects", () => {
    const rows = listRows([giantSlayer(), { ...giantSlayer(), id: "plain", nameEn: "", namePt: "", status: "Live" }], "pt", (name) => name);
    expect(rows).toEqual([
      { id: "giant-slayer", label: "Mata-gigante", trigger: "Kill", status: "Trial", effects: "PowerUp, GiveCoins" },
      { id: "plain", label: "plain", trigger: "Kill", status: "Live", effects: "PowerUp, GiveCoins" },
    ]);
  });

  it("names a rule by its own name in the language, else English, else the id", () => {
    expect(ruleLabel(giantSlayer(), "en")).toBe("Giant slayer");
    expect(ruleLabel({ ...giantSlayer(), namePt: "" }, "pt")).toBe("Giant slayer");
    expect(ruleLabel({ ...giantSlayer(), nameEn: undefined, namePt: undefined }, "en")).toBe("giant-slayer");
  });

  it("translates the effects of the summary", () => {
    expect(effectsSummary(giantSlayer(), (name) => `<${name}>`)).toBe("<PowerUp>, <GiveCoins>");
  });
});

describe("trial switches of a room", () => {
  it("list only the Trial rules", () => {
    const rules = [giantSlayer(), { ...giantSlayer(), id: "live", status: "Live" as const }, { ...giantSlayer(), id: "draft", status: "Off" as const }];
    expect(trialRules(rules).map((rule) => rule.id)).toEqual(["giant-slayer"]);
  });

  it("write the room switch rule:<id>, which is read back", () => {
    const on = withToggle(defaultChoices(), "rule", "giant-slayer", "on");
    expect(on["rule:giant-slayer"]).toBe("on");
    expect(toggleOf(parseChoices({ "rule:giant-slayer": "on" }), "rule", "giant-slayer")).toBe("on");
    expect(withToggle(on, "rule", "giant-slayer", "inherit")["rule:giant-slayer"]).toBeUndefined();
  });
});

describe("texts", () => {
  const mechanics = (messages: unknown) => (messages as { admin: { mechanics: Record<string, Record<string, string>> } }).admin.mechanics;

  it("name every trigger, effect and common input in English and Portuguese", () => {
    const triggers = ["Eat", "Hit", "Hurt", "Kill", "Spawn", "Tick", "Boost", "EnterEvent", "PickPerk", "LevelUp"];
    const effects = ["GiveMass", "TakeMass", "PowerUp", "DropFood", "Strike", "GiveCoins", "GiveXp"];
    for (const messages of [en, pt]) {
      for (const trigger of triggers) expect(mechanics(messages).triggers[trigger], trigger).toBeTruthy();
      for (const effect of effects) expect(mechanics(messages).effects[effect], effect).toBeTruthy();
      for (const input of ["mass", "length", "aliveSeconds", "boosting"]) expect(mechanics(messages).inputs[input], input).toBeTruthy();
    }
  });

  it("say a stale save was changed by someone else", () => {
    expect(mechanics(en).outcomes.stale).toMatch(/someone else/i);
    expect(mechanics(pt).outcomes.stale).toMatch(/outra pessoa|outro/i);
  });

  it("never mention bots", () => {
    expect(JSON.stringify(mechanics(en))).not.toMatch(/\bbots?\b/i);
    expect(JSON.stringify(mechanics(pt))).not.toMatch(/\bbots?\b/i);
  });
});
