import { computed, shallowRef } from "vue";
import {
  compileCondition,
  compileValue,
  emptyCondition,
  parseCondition,
  parseValue,
  placeProblems,
  type ConditionGroup,
  type ConditionValue,
} from "@/game/conditionBuilder";

/** Where the text of the condition lives (the rule's `when`): the builder reads it once and writes it on every change. */
export interface ConditionSource {
  get(): string;
  set(text: string): void;
}

/**
 * The condition of the rule being edited, as the builder's boxes or as an expression. It opens in the builder when the saved text is one the
 * builder can show, else as an expression with a short explanation. Every change in the builder writes the rule's `when`; going back from the
 * expression reads the text again and stays an expression (with the explanation) when the builder cannot show it.
 */
export function useConditionBuilder(source: ConditionSource) {
  const opened = parseCondition(source.get());
  const model = shallowRef<ConditionGroup>(opened ?? emptyCondition());
  const mode = shallowRef<"builder" | "text">(opened ? "builder" : "text");
  /** The text could not be shown in the builder: the form says why it stays an expression. */
  const cannotShow = shallowRef(opened === null);

  /** The text the rule will save. */
  const text = computed(() => source.get());

  function change(next: ConditionGroup) {
    model.value = next;
    source.set(compileCondition(next).text);
  }

  function editAsText() {
    mode.value = "text";
    cannotShow.value = false;
  }

  /** Back to the builder when the text fits it (the text is then written as the builder writes it); false when it stays an expression. */
  function useBuilder(): boolean {
    const parsed = parseCondition(source.get());
    if (!parsed) {
      cannotShow.value = true;
      return false;
    }
    model.value = parsed;
    mode.value = "builder";
    cannotShow.value = false;
    const compiled = compileCondition(parsed).text;
    if (compiled !== source.get()) source.set(compiled);
    return true;
  }

  /** The problems of the check about the condition: those of a row by its path key, the rest for under the box. */
  const place = (messages: readonly string[]) => placeProblems(messages, model.value, source.get());

  return { model, mode, cannotShow, text, change, editAsText, useBuilder, place };
}

/**
 * A number of an effect (its amount) as the value picker (a number, or a number times a field) or as an expression. It opens in the picker when
 * the text fits it (an empty text does: the picker then shows an empty number), else as an expression with a short explanation.
 */
export function useValuePicker(source: ConditionSource) {
  const fits = (text: string) => text.trim() === "" || parseValue(text) !== null;
  const asExpression = shallowRef(!fits(source.get()));
  const cannotShow = shallowRef(asExpression.value);

  /** The value the picker shows; null for an empty text. */
  const value = computed(() => parseValue(source.get()));

  function set(next: ConditionValue) {
    source.set(compileValue(next));
  }

  function editAsText() {
    asExpression.value = true;
    cannotShow.value = false;
  }

  /** Back to the picker when the text fits it; false when it stays an expression. */
  function usePicker(): boolean {
    if (!fits(source.get())) {
      cannotShow.value = true;
      return false;
    }
    asExpression.value = false;
    cannotShow.value = false;
    return true;
  }

  return { value, asExpression, cannotShow, set, editAsText, usePicker };
}
