import { computed, getCurrentScope, onScopeDispose, shallowRef, watch } from "vue";
import { curveSweep, exampleInputs, type CurvePoint } from "@/game/formulaCurve";
import type { EvaluateAnswer, EvaluateRequest, FormulaInput } from "./useGameSettings";

/** Milliseconds after the last keystroke (in the formula or the calculator) before the formula is run again. */
export const PREVIEW_DELAY_MS = 300;

export interface UseFormulaPreviewOptions {
  key: () => string;
  /** The text in the field: the edit when there is one, else the saved formula. */
  expression: () => string;
  inputs: () => readonly FormulaInput[] | undefined;
  /** Runs the formula on the server (`useGameSettings().evaluate`). */
  evaluate: (request: EvaluateRequest) => Promise<EvaluateAnswer | null>;
  delayMs?: number;
}

const errorOf = (answer: EvaluateAnswer, key: string): string | null =>
  answer.errors.find((entry) => entry.key === key)?.message ?? answer.errors[0]?.message ?? null;

/**
 * The calculator and the curve of a formula field: the formula run on the server with the calculator's inputs, and over the range of
 * one input (41 points) with the others at their examples. Both run again a moment after the text changes; the calculator also when
 * one of its inputs does. An answer that comes after a newer run started is dropped.
 */
export function useFormulaPreview(options: UseFormulaPreviewOptions) {
  const delay = options.delayMs ?? PREVIEW_DELAY_MS;

  /** The calculator's inputs, starting at their examples. */
  const calculatorInputs = shallowRef<Record<string, number>>(exampleInputs(options.inputs()));
  const output = shallowRef<number | null>(null);
  const curve = shallowRef<CurvePoint[]>([]);
  /** What is wrong with the formula, as the server said when running it. */
  const error = shallowRef<string | null>(null);
  const sweep = computed(() => curveSweep(options.inputs()));

  let calculatorTimer: ReturnType<typeof setTimeout> | null = null;
  let curveTimer: ReturnType<typeof setTimeout> | null = null;
  let calculatorRound = 0;
  let curveRound = 0;

  async function runCalculator(): Promise<void> {
    calculatorTimer = null;
    const round = ++calculatorRound;
    const key = options.key();
    const answer = await options.evaluate({ key, expression: options.expression(), inputs: { ...calculatorInputs.value } });
    if (round !== calculatorRound || !answer) return;
    error.value = errorOf(answer, key);
    output.value = error.value === null ? answer.outputs[0]?.output ?? null : null;
  }

  async function runCurve(): Promise<void> {
    curveTimer = null;
    const round = ++curveRound;
    const range = sweep.value;
    if (!range) {
      curve.value = [];
      return;
    }
    const key = options.key();
    const answer = await options.evaluate({
      key,
      expression: options.expression(),
      inputs: { ...range.fixed, [range.input]: range.from },
      sweep: { input: range.input, from: range.from, to: range.to, points: range.points },
    });
    if (round !== curveRound || !answer) return;
    const failed = errorOf(answer, key);
    if (failed !== null) error.value = failed;
    curve.value = failed === null ? answer.outputs.map((point) => ({ x: point.inputs[range.input] ?? Number.NaN, y: point.output })) : [];
  }

  function cancel() {
    if (calculatorTimer) clearTimeout(calculatorTimer);
    if (curveTimer) clearTimeout(curveTimer);
    calculatorTimer = curveTimer = null;
    // Runs on their way now answer for text that is gone.
    calculatorRound++;
    curveRound++;
  }

  function scheduleCalculator() {
    if (calculatorTimer) clearTimeout(calculatorTimer);
    calculatorTimer = setTimeout(() => void runCalculator(), delay);
  }

  function scheduleBoth() {
    scheduleCalculator();
    if (curveTimer) clearTimeout(curveTimer);
    curveTimer = setTimeout(() => void runCurve(), delay);
  }

  /** Sets one of the calculator's inputs; a value that is not a number is not run. */
  function setInput(name: string, value: number | null) {
    if (value === null || !Number.isFinite(value)) return;
    calculatorInputs.value = { ...calculatorInputs.value, [name]: value };
    scheduleCalculator();
  }

  // Another formula (other inputs): the calculator starts again from the examples.
  watch(
    () => options.inputs(),
    (inputs) => {
      calculatorInputs.value = exampleInputs(inputs);
    }
  );
  watch([() => options.key(), () => options.expression(), () => options.inputs()], scheduleBoth, { immediate: true });

  if (getCurrentScope()) onScopeDispose(cancel);

  return { calculatorInputs, output, curve, error, sweep, setInput, cancel };
}
