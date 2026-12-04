import { describe, expect, it } from "vitest";
import { addRow, emptyCondition, yesNoRow } from "@/game/conditionBuilder";
import { useConditionBuilder, useValuePicker } from "./useConditionBuilder";

/** A rule's `when` (or an effect's amount) held as the form holds it. */
function sourceOf(initial: string) {
  const state = { text: initial, writes: 0 };
  return {
    state,
    source: {
      get: () => state.text,
      set: (text: string) => {
        state.text = text;
        state.writes++;
      },
    },
  };
}

describe("useConditionBuilder", () => {
  it("opens a condition the builder can show in the builder, and writes nothing until it changes", () => {
    const { state, source } = sourceOf("otherMass >= 2*mass");
    const condition = useConditionBuilder(source);
    expect(condition.mode.value).toBe("builder");
    expect(condition.cannotShow.value).toBe(false);
    expect(condition.model.value.items).toHaveLength(1);
    expect(state.writes).toBe(0);
    expect(condition.text.value).toBe("otherMass >= 2*mass");
  });

  it("opens an empty condition in the builder as the empty box", () => {
    const condition = useConditionBuilder(sourceOf("").source);
    expect(condition.mode.value).toBe("builder");
    expect(condition.model.value).toEqual(emptyCondition());
  });

  it("opens any other condition as an expression and says why", () => {
    const condition = useConditionBuilder(sourceOf("min(mass, 3) > 1").source);
    expect(condition.mode.value).toBe("text");
    expect(condition.cannotShow.value).toBe(true);
  });

  it("writes the rule's condition on every change of the builder", () => {
    const { state, source } = sourceOf("");
    const condition = useConditionBuilder(source);
    condition.change(addRow(condition.model.value, [], yesNoRow("boosting", true)));
    expect(state.text).toBe("boosting == 1");
    condition.change(addRow(condition.model.value, [], { field: "foodValue", op: ">=", value: { kind: "number", n: 3 } }));
    expect(state.text).toBe("(boosting == 1) * (foodValue >= 3)");
  });

  it("goes to the expression and back, reading the text again", () => {
    const { state, source } = sourceOf("mass > 1");
    const condition = useConditionBuilder(source);
    condition.editAsText();
    expect(condition.mode.value).toBe("text");
    state.text = "max(mass>1,boosting==1)";
    expect(condition.useBuilder()).toBe(true);
    expect(condition.mode.value).toBe("builder");
    expect(condition.model.value.mode).toBe("any");
    expect(state.text).toBe("max(mass > 1, boosting == 1)");
  });

  it("stays an expression, with the explanation, when the text does not fit the builder", () => {
    const { state, source } = sourceOf("mass > 1");
    const condition = useConditionBuilder(source);
    condition.editAsText();
    state.text = "mass + 1 > 3";
    expect(condition.useBuilder()).toBe(false);
    expect(condition.mode.value).toBe("text");
    expect(condition.cannotShow.value).toBe(true);
    expect(state.text).toBe("mass + 1 > 3");
    condition.editAsText();
    expect(condition.cannotShow.value).toBe(false);
  });

  it("places the check's problems on their rows", () => {
    const condition = useConditionBuilder(sourceOf("(mass > 1) * (mas < 2)").source);
    expect(condition.place(["Unknown name 'mas' at position 15.", "Other."])).toEqual({ rows: { "1": ["Unknown name 'mas' at position 15."] }, rest: ["Other."] });
  });
});

describe("useValuePicker", () => {
  it("shows a number, a field or a number times a field in the picker", () => {
    expect(useValuePicker(sourceOf("3").source).value.value).toEqual({ kind: "number", n: 3 });
    const picker = useValuePicker(sourceOf("2 * mass").source);
    expect(picker.asExpression.value).toBe(false);
    expect(picker.value.value).toEqual({ kind: "field", name: "mass", factor: 2 });
  });

  it("shows an empty amount in the picker with no value", () => {
    const picker = useValuePicker(sourceOf("").source);
    expect(picker.asExpression.value).toBe(false);
    expect(picker.value.value).toBeNull();
  });

  it("opens any other amount as an expression, and goes back only when it fits", () => {
    const { state, source } = sourceOf("min(mass, 3)");
    const picker = useValuePicker(source);
    expect(picker.asExpression.value).toBe(true);
    expect(picker.cannotShow.value).toBe(true);
    expect(picker.usePicker()).toBe(false);
    state.text = "0.5 * massTaken";
    expect(picker.usePicker()).toBe(true);
    expect(picker.asExpression.value).toBe(false);
    picker.set({ kind: "field", name: "mass", factor: 1 });
    expect(state.text).toBe("mass");
    picker.editAsText();
    expect(picker.asExpression.value).toBe(true);
    expect(picker.cannotShow.value).toBe(false);
  });
});
