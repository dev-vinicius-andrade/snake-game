import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import {
  CONDITION_OPS,
  MAX_GROUP_DEPTH,
  addGroup,
  addRow,
  applyEdit,
  canAddGroup,
  compileCondition,
  compileValue,
  conditionFields,
  emptyCondition,
  groupDepth,
  itemAt,
  newRow,
  normalizeCondition,
  parseCondition,
  parseValue,
  placeProblems,
  removeAt,
  replaceRow,
  rowOfProblem,
  rowsOf,
  setMode,
  settingKeyOf,
  unknownFieldRows,
  withField,
  withValueKind,
  yesNoOf,
  yesNoRow,
  type ConditionGroup,
  type ConditionItem,
  type ConditionOp,
  type ConditionRow,
  type ConditionValue,
} from "./conditionBuilder";
import { ruleOptionsFrom } from "./ruleMechanics";

const row = (field: string, op: ConditionOp, value: number | ConditionValue): ConditionRow => ({
  field,
  op,
  value: typeof value === "number" ? { kind: "number", n: value } : value,
});
const times = (factor: number, name: string): ConditionValue => ({ kind: "field", name, factor });
const all = (...items: ConditionItem[]): ConditionGroup => ({ mode: "all", items });
const any = (...items: ConditionItem[]): ConditionGroup => ({ mode: "any", items });
const text = (model: ConditionGroup) => compileCondition(model).text;

describe("compileCondition", () => {
  it("writes an empty box as no condition, which the server reads as always", () => {
    expect(text(emptyCondition())).toBe("");
    expect(text(any())).toBe("");
  });

  it.each(CONDITION_OPS.map((op) => [op]))("writes the operator %s between the field and the value", (op) => {
    expect(text(all(row("mass", op, 10)))).toBe(`mass ${op} 10`);
  });

  it("writes one item with no wrapper, whatever the box's mode", () => {
    expect(text(all(row("mass", ">", 1)))).toBe("mass > 1");
    expect(text(any(row("mass", ">", 1)))).toBe("mass > 1");
  });

  it("writes all of these as a product of parenthesized comparisons", () => {
    expect(text(all(row("boosting", "==", 1), row("foodValue", ">=", 3)))).toBe("(boosting == 1) * (foodValue >= 3)");
  });

  it("writes any of these as max(...)", () => {
    expect(text(any(row("head", "==", 1), row("massTaken", ">", 20)))).toBe("max(head == 1, massTaken > 20)");
  });

  it("writes a number times a field, a field alone, and negative numbers", () => {
    expect(text(all(row("otherMass", ">=", times(2, "mass"))))).toBe("otherMass >= 2 * mass");
    expect(text(all(row("otherMass", ">=", times(1, "mass"))))).toBe("otherMass >= mass");
    expect(text(all(row("mass", ">", -5)))).toBe("mass > -5");
    expect(text(all(row("mass", ">", times(-0.5, "otherMass"))))).toBe("mass > -0.5 * otherMass");
    expect(text(all(row("mass", ">", 1.25)))).toBe("mass > 1.25");
  });

  it("writes yes/no rows as == 1 and == 0", () => {
    expect(text(all(yesNoRow("boosting", true), yesNoRow("head", false)))).toBe("(boosting == 1) * (head == 0)");
  });

  it("nests boxes: all inside all in parentheses, any as max, all inside max bare", () => {
    expect(text(all(all(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)))).toBe("((a > 1) * (b > 2)) * (c < 3)");
    expect(text(all(any(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)))).toBe("max(a > 1, b > 2) * (c < 3)");
    expect(text(any(all(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)))).toBe("max((a > 1) * (b > 2), c < 3)");
    expect(text(any(any(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)))).toBe("max(max(a > 1, b > 2), c < 3)");
  });

  it("leaves empty boxes out, so a box just added changes nothing", () => {
    expect(text(any(row("a", ">", 1), all(), row("b", ">", 2)))).toBe("max(a > 1, b > 2)");
    expect(text(all(row("a", ">", 1), any(all())))).toBe("a > 1");
  });

  it("says where each row is in the text", () => {
    const compiled = compileCondition(all(row("a", ">", 1), any(row("bb", "<", 2), row("c", "==", 3))));
    expect(compiled.text).toBe("(a > 1) * max(bb < 2, c == 3)");
    expect(compiled.spans.map((span) => [span.path.join("."), compiled.text.slice(span.start, span.end)])).toEqual([
      ["0", "a > 1"],
      ["1.0", "bb < 2"],
      ["1.1", "c == 3"],
    ]);
  });
});

describe("parseCondition", () => {
  it("reads an empty text as the empty box", () => {
    expect(parseCondition("")).toEqual(emptyCondition());
    expect(parseCondition("   ")).toEqual(emptyCondition());
  });

  it("reads the example of the design, the giant slayer", () => {
    const model = parseCondition("otherMass >= 2 * mass");
    expect(model).toEqual(all(row("otherMass", ">=", times(2, "mass"))));
    expect(text(model!)).toBe("otherMass >= 2 * mass");
  });

  it.each(CONDITION_OPS.map((op) => [op]))("reads the operator %s", (op) => {
    expect(parseCondition(`mass ${op} 3`)).toEqual(all(row("mass", op, 3)));
  });

  it("reads products as all and max as any, with any spacing and extra parentheses", () => {
    expect(parseCondition("(boosting==1)*(foodValue>=3)")).toEqual(all(row("boosting", "==", 1), row("foodValue", ">=", 3)));
    expect(parseCondition("((a > 1)) * ((b > 2)) * (c < 3)")).toEqual(all(row("a", ">", 1), row("b", ">", 2), row("c", "<", 3)));
    expect(parseCondition(" max( a > 1 ,b>2 ) ")).toEqual(any(row("a", ">", 1), row("b", ">", 2)));
    expect(parseCondition("(max(a > 1, b > 2))")).toEqual(any(row("a", ">", 1), row("b", ">", 2)));
    expect(parseCondition("((mass > 1))")).toEqual(all(row("mass", ">", 1)));
  });

  it("reads values: numbers with decimals, exponents and signs, fields, a number times a field either way", () => {
    expect(parseCondition("mass > .5")).toEqual(all(row("mass", ">", 0.5)));
    expect(parseCondition("mass > 1e3")).toEqual(all(row("mass", ">", 1000)));
    expect(parseCondition("mass > -2")).toEqual(all(row("mass", ">", -2)));
    expect(parseCondition("mass > otherMass")).toEqual(all(row("mass", ">", times(1, "otherMass"))));
    expect(parseCondition("mass > otherMass * 3")).toEqual(all(row("mass", ">", times(3, "otherMass"))));
    expect(parseCondition("mass > -3 * otherMass")).toEqual(all(row("mass", ">", times(-3, "otherMass"))));
  });

  it("reads a setting by its key", () => {
    expect(parseCondition("mass >= 2 * snakeRules.shotCostMass")).toEqual(all(row("mass", ">=", times(2, "snakeRules.shotCostMass"))));
  });

  it("keeps nested boxes", () => {
    expect(parseCondition("((a > 1) * (b > 2)) * (c < 3)")).toEqual(all(all(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)));
    expect(parseCondition("max((a > 1) * (b > 2), c < 3)")).toEqual(any(all(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)));
    expect(parseCondition("max(a > 1, b > 2) * (c < 3)")).toEqual(all(any(row("a", ">", 1), row("b", ">", 2)), row("c", "<", 3)));
  });

  it.each([
    ["an unknown function", "min(a > 1, b > 2)"],
    ["another function", "abs(mass) > 3"],
    ["a function as a field", "floor > 3"],
    ["max of one", "max(a > 1)"],
    ["a sum", "mass + 1 > 3"],
    ["a division", "mass > otherMass / 2"],
    ["a power", "mass > 2 ^ 3"],
    ["a bare number", "1"],
    ["a bare field", "boosting"],
    ["a number on the left", "3 < mass"],
    ["a chain of comparisons", "1 < mass < 3"],
    ["a product of bare comparisons", "a > 1 * b > 2"],
    ["a bare comparison in a product", "(a > 1) * b > 2"],
    ["a comparison times a box", "a > 2 * (b > 1)"],
    ["a field times a field", "a > b * c"],
    ["a product of numbers", "a > 2 * 3"],
    ["a single =", "mass = 3"],
    ["an unbalanced parenthesis", "(mass > 3"],
    ["a trailing parenthesis", "mass > 3)"],
    ["a stray comma", "mass > 3, 2"],
    ["a character outside the language", "mass > 3 && a > 1"],
    ["a comparison of comparisons", "(a > 1) == (b > 2)"],
  ])("gives null for %s", (_name, source) => {
    expect(parseCondition(source)).toBeNull();
  });

  it("gives null past the deepest nesting", () => {
    const deep = "((a > 1) * max(b > 1, (c > 1) * max(d > 1, e > 1))) * (f > 1)";
    expect(parseCondition(deep)).toBeNull();
    const three = "max(a > 1, (b > 1) * max(c > 1, d > 1))";
    expect(groupDepth(parseCondition(three)!)).toBe(MAX_GROUP_DEPTH);
  });
});

/** A small seeded random source, so the round trips are the same on every run. */
function random(seed: number) {
  let state = seed >>> 0;
  return () => {
    state = (state * 1664525 + 1013904223) >>> 0;
    return state / 2 ** 32;
  };
}

const FIELDS = ["mass", "length", "otherMass", "boosting", "head", "snakeRules.shotCostMass", "shotCostMass"];
const NUMBERS = [0, 1, 2, 3, 0.5, 10, 250, -1, -2.5, 1e-7, 1000000];

function randomModel(next: () => number, depth = 1): ConditionGroup {
  const pick = <T>(list: readonly T[]): T => list[Math.floor(next() * list.length)];
  const count = Math.floor(next() * 4);
  const items: ConditionItem[] = [];
  for (let index = 0; index < count; index++) {
    if (depth < MAX_GROUP_DEPTH && next() < 0.3) items.push(randomModel(next, depth + 1));
    else {
      const value: ConditionValue = next() < 0.6 ? { kind: "number", n: pick(NUMBERS) } : { kind: "field", name: pick(FIELDS), factor: pick([1, 2, 0.5, -3]) };
      items.push({ field: pick(FIELDS), op: pick(CONDITION_OPS), value });
    }
  }
  return { mode: next() < 0.5 ? "all" : "any", items };
}

describe("round trips", () => {
  const next = random(20261203);
  const models = Array.from({ length: 500 }, () => randomModel(next));

  it("parse(compile(m)) is the model as the builder reads it back, for many models", () => {
    for (const model of models) expect(parseCondition(text(model))).toEqual(normalizeCondition(model));
  });

  it("compile(parse(t)) is t for every compiled text", () => {
    for (const model of models) {
      const compiled = text(model);
      expect(text(parseCondition(compiled)!)).toBe(compiled);
    }
  });

  it("normalizing changes nothing the condition says", () => {
    for (const model of models) expect(text(normalizeCondition(model))).toBe(text(model));
  });

  it("covers nesting, any, all, fields and numbers", () => {
    const texts = models.map(text);
    expect(texts.some((entry) => entry.includes("max(max("))).toBe(true);
    expect(texts.some((entry) => entry.includes("((")) && texts.some((entry) => entry.includes(" * "))).toBe(true);
    expect(texts.filter((entry) => entry === "").length).toBeGreaterThan(0);
  });
});

describe("parseValue and compileValue", () => {
  it.each([
    ["3", { kind: "number", n: 3 }],
    ["-1.5", { kind: "number", n: -1.5 }],
    ["mass", { kind: "field", name: "mass", factor: 1 }],
    ["2 * mass", { kind: "field", name: "mass", factor: 2 }],
    ["massTaken*0.5", { kind: "field", name: "massTaken", factor: 0.5 }],
  ] as const)("reads %s", (source, value) => {
    expect(parseValue(source)).toEqual(value);
  });

  it.each(["", "mass + 1", "min(mass, 3)", "mass > 1", "(2)", "2) * (x == 1", "2, 3"])("gives null for %j", (source) => {
    expect(parseValue(source)).toBeNull();
  });

  it("writes what it reads", () => {
    for (const source of ["3", "-1.5", "mass", "2 * mass", "0.5 * otherMass"]) expect(compileValue(parseValue(source)!)).toBe(source);
  });
});

describe("editing", () => {
  const start = all(row("a", ">", 1), any(row("b", "<", 2)));

  it("adds rows and boxes where asked, never past the deepest box", () => {
    const added = addRow(start, [1], row("c", "==", 3));
    expect(itemAt(added, [1, 1])).toEqual(row("c", "==", 3));
    const boxed = addGroup(added, [1], row("d", ">", 4));
    expect(itemAt(boxed, [1, 2])).toEqual(all(row("d", ">", 4)));
    expect(canAddGroup([])).toBe(true);
    expect(canAddGroup([1])).toBe(true);
    expect(canAddGroup([1, 2])).toBe(false);
    expect(addGroup(boxed, [1, 2], row("e", ">", 5))).toBe(boxed);
    expect(groupDepth(boxed)).toBe(MAX_GROUP_DEPTH);
  });

  it("removes, switches the mode, replaces a row, and leaves the model it was given alone", () => {
    const before = JSON.stringify(start);
    expect(removeAt(start, [0])).toEqual(all(any(row("b", "<", 2))));
    expect(removeAt(start, [1])).toEqual(all(row("a", ">", 1)));
    expect(removeAt(start, [])).toBe(start);
    expect(setMode(start, [], "any").mode).toBe("any");
    expect((itemAt(setMode(start, [1], "all"), [1]) as ConditionGroup).mode).toBe("all");
    expect(itemAt(replaceRow(start, [1, 0], row("z", "!=", 9)), [1, 0])).toEqual(row("z", "!=", 9));
    expect(replaceRow(start, [1], row("z", "!=", 9))).toEqual(start);
    expect(JSON.stringify(start)).toBe(before);
  });

  it("applies the edits the boxes ask for, a new row or box starting at the first field", () => {
    const fields = [{ name: "boosting", kind: "yesNo" as const, source: "moment" as const, label: "Boosting" }];
    let model = applyEdit(emptyCondition(), { kind: "addRow", path: [] }, fields);
    expect(text(model)).toBe("boosting == 1");
    model = applyEdit(model, { kind: "addGroup", path: [] }, fields);
    model = applyEdit(model, { kind: "mode", path: [1], mode: "any" }, fields);
    model = applyEdit(model, { kind: "addRow", path: [1] }, fields);
    model = applyEdit(model, { kind: "row", path: [1, 1], row: row("mass", ">", times(2, "otherMass")) }, fields);
    expect(text(model)).toBe("(boosting == 1) * max(boosting == 1, mass > 2 * otherMass)");
    model = applyEdit(model, { kind: "mode", path: [], mode: "any" }, fields);
    expect(text(model)).toBe("max(boosting == 1, max(boosting == 1, mass > 2 * otherMass))");
    model = applyEdit(model, { kind: "remove", path: [0] }, fields);
    expect(text(model)).toBe("max(boosting == 1, mass > 2 * otherMass)");
  });

  it("lists every row with its path", () => {
    expect(rowsOf(start).map((entry) => entry.path)).toEqual([[0], [1, 0]]);
  });
});

describe("fields", () => {
  const options = ruleOptionsFrom({
    triggers: [
      { name: "Hit", inputs: [{ name: "head", min: 0, max: 1 }, { name: "massTaken", min: 0, max: 100000 }] },
      { name: "Eat", inputs: [{ name: "foodValue", min: 0, max: 1000 }] },
    ],
    commonInputs: [{ name: "mass", min: 0, max: 100000 }, { name: "boosting", min: 0, max: 1 }],
    settingInputs: ["shotCostMass"],
  });
  const labels = { input: (name: string) => `input ${name}`, setting: (name: string) => `setting ${name}` };

  it("are the trigger's inputs, the common ones, then the settings, with yes/no for the 0..1 inputs", () => {
    expect(conditionFields("Hit", options, labels)).toEqual([
      { name: "head", kind: "yesNo", source: "moment", label: "input head" },
      { name: "massTaken", kind: "number", source: "moment", label: "input massTaken" },
      { name: "mass", kind: "number", source: "moment", label: "input mass" },
      { name: "boosting", kind: "yesNo", source: "moment", label: "input boosting" },
      { name: "shotCostMass", kind: "number", source: "setting", label: "setting shotCostMass" },
    ]);
  });

  it("start a row at is yes for a yes/no field, else at ≥ 1, and change it by field", () => {
    const hit = conditionFields("Hit", options, labels);
    const [head, massTaken, mass] = hit;
    expect(newRow(hit)).toEqual(yesNoRow("head", true));
    expect(newRow([massTaken])).toEqual(row("massTaken", ">=", 1));
    expect(withField(row("mass", "<", 7), massTaken, mass)).toEqual(row("massTaken", "<", 7));
    expect(withField(row("mass", "<", 7), head, mass)).toEqual(yesNoRow("head", true));
    expect(withField(yesNoRow("head", false), mass, head)).toEqual(row("mass", ">=", 1));
  });

  it("switch a value between a number and a number times a field, keeping the number", () => {
    const hit = conditionFields("Hit", options, labels);
    expect(withValueKind({ kind: "number", n: 2 }, "field", hit)).toEqual(times(2, "massTaken"));
    expect(withValueKind({ kind: "number", n: 0 }, "field", hit)).toEqual(times(1, "massTaken"));
    expect(withValueKind(null, "field", hit)).toEqual(times(1, "massTaken"));
    expect(withValueKind(times(3, "mass"), "field", hit)).toEqual(times(3, "mass"));
    expect(withValueKind(times(3, "mass"), "number", hit)).toEqual({ kind: "number", n: 3 });
    expect(withValueKind({ kind: "number", n: 4 }, "number", hit)).toEqual({ kind: "number", n: 4 });
    expect(withValueKind(null, "number", hit)).toEqual({ kind: "number", n: 0 });
  });

  it("read a yes/no row as yes, no, or neither", () => {
    expect(yesNoOf(yesNoRow("head", true))).toBe(true);
    expect(yesNoOf(yesNoRow("head", false))).toBe(false);
    expect(yesNoOf(row("head", "!=", 1))).toBeNull();
    expect(yesNoOf(row("head", "==", 2))).toBeNull();
  });

  it("mark the rows a trigger does not offer, by their field or the field of their value, and drop none", () => {
    const eat = new Set(conditionFields("Eat", options, labels).map((field) => field.name));
    const model = all(row("foodValue", ">", 1), row("head", "==", 1), any(row("mass", ">", times(2, "massTaken"))));
    expect([...unknownFieldRows(model, (name) => eat.has(name))]).toEqual(["1", "2.0"]);
    expect(rowsOf(model)).toHaveLength(3);
  });

  it("find a setting's key by its short name in the Rules tab's labels", () => {
    const groups = en.admin.rules.labels as Record<string, unknown>;
    expect(settingKeyOf("foodsPerCoin", groups)).toBe("coins.foodsPerCoin");
    expect(settingKeyOf("coins.maxPerLife", groups)).toBe("coins.maxPerLife");
    expect(settingKeyOf("noSuchSetting", groups)).toBeNull();
  });
});

describe("problems of the check", () => {
  const model = all(row("mass", ">", 1), any(row("mas", "<", 2), row("head", "==", times(2, "otherMas"))));
  const checked = text(model);

  it("go to the row at the position they name", () => {
    expect(checked).toBe("(mass > 1) * max(mas < 2, head == 2 * otherMas)");
    expect(rowOfProblem(`Unknown name 'mas' at position ${checked.indexOf("mas <")}.`, model, checked)).toBe("1.0");
    expect(rowOfProblem("Something at position 1.", model, checked)).toBe("0");
  });

  it("go to the row reading the unknown name when the position does not fit the text", () => {
    expect(rowOfProblem("Unknown name 'otherMas' at position 3.", model, "something else")).toBe("1.1");
    expect(rowOfProblem("Unknown name 'otherMas'.", model, checked)).toBe("1.1");
  });

  it("stay under the box when they name no row", () => {
    expect(rowOfProblem("The condition gives no finite number.", model, checked)).toBeNull();
    expect(rowOfProblem("Unknown name 'zzz'.", model, checked)).toBeNull();
    expect(placeProblems(["Unknown name 'mas'.", "Too long."], model, checked)).toEqual({ rows: { "1.0": ["Unknown name 'mas'."] }, rest: ["Too long."] });
  });
});
