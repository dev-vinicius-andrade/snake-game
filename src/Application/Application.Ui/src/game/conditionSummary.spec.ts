import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { CONDITION_OPS, OP_SYMBOLS, type ConditionField } from "./conditionBuilder";
import { SUMMARY_MAX_LENGTH, conditionSummary, rowWords, shorten, valueWords, type ConditionSummaryWords } from "./conditionSummary";

/** The words of a locale file, as the form builds them with getText. */
function wordsOf(messages: typeof en): ConditionSummaryWords {
  const { chain, builder } = messages.admin.mechanics;
  return {
    always: chain.always,
    allOf: (count) => chain.allOf.replace("{n}", String(count)),
    anyOf: (count) => chain.anyOf.replace("{n}", String(count)),
    is: builder.is,
    yes: builder.yes,
    no: builder.no,
  };
}

const fieldsOf = (messages: typeof en): ConditionField[] => [
  { name: "mass", kind: "number", source: "moment", label: messages.admin.mechanics.builder.inputs.mass },
  { name: "otherMass", kind: "number", source: "moment", label: messages.admin.mechanics.builder.inputs.otherMass },
  { name: "boosting", kind: "yesNo", source: "moment", label: messages.admin.mechanics.builder.inputs.boosting },
];

const english = { words: wordsOf(en), fields: fieldsOf(en) };
const summary = (text: string) => conditionSummary(text, english.fields, english.words);

describe("conditionSummary", () => {
  it("says Always for an empty condition", () => {
    expect(summary("")).toBe("Always");
    expect(summary("   ")).toBe("Always");
  });

  it.each(CONDITION_OPS.map((op) => [op]))("writes the operator %s as the builder shows it", (op) => {
    expect(summary(`mass ${op} 10`)).toBe(`My mass ${OP_SYMBOLS[op]} 10`);
  });

  it("names a field value, and a number times a field", () => {
    expect(summary("otherMass >= 2 * mass")).toBe("Other snake's mass ≥ 2 × My mass");
    expect(summary("otherMass > mass")).toBe("Other snake's mass > My mass");
    expect(summary("mass < -1.5")).toBe("My mass < -1.5");
  });

  it("reads a yes/no field as is yes / is no", () => {
    expect(summary("boosting == 1")).toBe("Boosting is yes");
    expect(summary("boosting == 0")).toBe("Boosting is no");
    expect(summary("boosting >= 1")).toBe("Boosting ≥ 1");
  });

  it("counts the items of a box of several", () => {
    expect(summary("(mass > 1) * (otherMass > 1)")).toBe("all of 2: My mass > 1 +1");
    expect(summary("max(mass > 1, otherMass > 1, boosting == 1)")).toBe("any of 3: My mass > 1 +2");
    expect(summary("(mass > 1) * max(otherMass > 1, boosting == 1)")).toBe("all of 2: My mass > 1 +1");
  });

  it("names a field the trigger does not offer by its name", () => {
    expect(summary("foodValue > 1")).toBe("foodValue > 1");
  });

  it("shows an expression the builder cannot show, shortened", () => {
    expect(summary("mass / 2 > 3")).toBe("mass / 2 > 3");
    const long = "clamp(mass, 1, 100) + otherMass * otherMass - mass / 3 > 1000";
    const shown = summary(long);
    expect(shown).toHaveLength(SUMMARY_MAX_LENGTH);
    expect(shown.endsWith("…")).toBe(true);
    expect(long.startsWith(shown.slice(0, -1))).toBe(true);
  });

  it("speaks Portuguese with the Portuguese words", () => {
    const words = wordsOf(pt);
    const fields = fieldsOf(pt);
    expect(conditionSummary("", fields, words)).toBe("Sempre");
    expect(conditionSummary("otherMass >= 2 * mass", fields, words)).toBe("Massa da outra cobra ≥ 2 × Minha massa");
    expect(conditionSummary("boosting == 0", fields, words)).toBe("Acelerando é não");
    expect(conditionSummary("(mass > 1) * (otherMass > 1)", fields, words)).toBe("todas de 2: Minha massa > 1 +1");
    expect(conditionSummary("max(mass > 1, otherMass > 1)", fields, words)).toBe("qualquer de 2: Minha massa > 1 +1");
  });
});

describe("the words of a value and a row", () => {
  it("writes numbers as the expression does", () => {
    expect(valueWords({ kind: "number", n: 3 }, english.fields)).toBe("3");
    expect(valueWords({ kind: "field", name: "mass", factor: 1 }, english.fields)).toBe("My mass");
    expect(valueWords({ kind: "field", name: "mass", factor: 0.5 }, english.fields)).toBe("0.5 × My mass");
  });

  it("reads a yes/no row compared with another number by its operator", () => {
    expect(rowWords({ field: "boosting", op: "==", value: { kind: "number", n: 2 } }, english.fields, english.words)).toBe("Boosting = 2");
  });

  it("shortens only a long text, and squeezes its spaces", () => {
    expect(shorten("  a   b  ")).toBe("a b");
    expect(shorten("abcdef", 4)).toBe("abc…");
  });
});
