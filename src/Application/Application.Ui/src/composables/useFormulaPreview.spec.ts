import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { effectScope, nextTick, shallowRef, type EffectScope } from "vue";
import { PREVIEW_DELAY_MS, useFormulaPreview } from "./useFormulaPreview";
import type { EvaluateAnswer, EvaluateRequest, FormulaInput } from "./useGameSettings";

const KEY = "massDamage.bodyDamageFormula";
const damageInputs: FormulaInput[] = [
  { name: "mass", label: "Target mass", min: 0, max: 100000, example: 200 },
  { name: "shooterSize", label: "Shooter size", min: 1, max: 400, example: 20 },
  { name: "targetSize", label: "Target size", min: 1, max: 400, example: 30 },
];

/** Answers like the server: the calculator with its one output, a sweep with one output per point (output = the swept input * 2). */
const serverAnswer = async (request: EvaluateRequest): Promise<EvaluateAnswer> => {
  if (!request.sweep) return { errors: [], outputs: [{ inputs: request.inputs, output: 42 }] };
  const { input, from, to, points } = request.sweep;
  return {
    errors: [],
    outputs: Array.from({ length: points }, (_, index) => {
      const x = from + ((to - from) * index) / (points - 1);
      return { inputs: { ...request.inputs, [input]: x }, output: x * 2 };
    }),
  };
};

let evaluate: ReturnType<typeof vi.fn>;
const expression = shallowRef("max(bodyMinimum, bodyShare * mass)");
const inputs = shallowRef<FormulaInput[] | undefined>(damageInputs);

let scope: EffectScope;

const build = () =>
  useFormulaPreview({ key: () => KEY, expression: () => expression.value, inputs: () => inputs.value, evaluate: evaluate as unknown as (request: EvaluateRequest) => Promise<EvaluateAnswer | null> });
const create = () => scope.run(build)!;

beforeEach(() => {
  vi.useFakeTimers();
  evaluate = vi.fn(serverAnswer);
  expression.value = "max(bodyMinimum, bodyShare * mass)";
  inputs.value = damageInputs;
  scope = effectScope();
});

afterEach(() => {
  scope.stop();
  vi.useRealTimers();
});

describe("useFormulaPreview", () => {
  it("starts the calculator at the examples and runs it and the curve once after the delay", async () => {
    const preview = create();
    expect(preview.calculatorInputs.value).toEqual({ mass: 200, shooterSize: 20, targetSize: 30 });
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS - 1);
    expect(evaluate).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);

    expect(evaluate).toHaveBeenCalledTimes(2);
    expect(evaluate).toHaveBeenCalledWith({ key: KEY, expression: expression.value, inputs: { mass: 200, shooterSize: 20, targetSize: 30 } });
    expect(preview.output.value).toBe(42);
    expect(preview.error.value).toBeNull();
  });

  it("sweeps shooterSize for a damage formula, targetSize and mass at their examples, 41 points", async () => {
    const preview = create();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);

    expect(evaluate).toHaveBeenCalledWith({
      key: KEY,
      expression: expression.value,
      inputs: { mass: 200, targetSize: 30, shooterSize: 1 },
      sweep: { input: "shooterSize", from: 1, to: 400, points: 41 },
    });
    expect(preview.curve.value).toHaveLength(41);
    expect(preview.curve.value[0]).toEqual({ x: 1, y: 2 });
    expect(preview.curve.value[40]).toEqual({ x: 400, y: 800 });
  });

  it("sweeps mass from its min to its max for the other formulas", async () => {
    inputs.value = [{ name: "mass", label: "Mass", min: 0, max: 1000, example: 100 }];
    create();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);

    expect(evaluate).toHaveBeenCalledWith(expect.objectContaining({ sweep: { input: "mass", from: 0, to: 1000, points: 41 } }));
  });

  it("typing again waits for the last keystroke; a calculator input runs only the calculator", async () => {
    const preview = create();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    evaluate.mockClear();

    expression.value = "mass";
    await nextTick();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS - 50);
    expression.value = "mass * 2";
    await nextTick();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    expect(evaluate).toHaveBeenCalledTimes(2);
    expect(evaluate.mock.calls.every(([request]) => request.expression === "mass * 2")).toBe(true);

    evaluate.mockClear();
    preview.setInput("mass", 500);
    preview.setInput("shooterSize", Number.NaN);
    preview.setInput("targetSize", null);
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    expect(evaluate).toHaveBeenCalledTimes(1);
    expect(evaluate).toHaveBeenCalledWith({ key: KEY, expression: "mass * 2", inputs: { mass: 500, shooterSize: 20, targetSize: 30 } });
  });

  it("drops an answer that comes after a newer run started", async () => {
    let answerFirst: (answer: EvaluateAnswer) => void = () => undefined;
    evaluate.mockImplementation((request: EvaluateRequest) =>
      request.sweep ? serverAnswer(request) : request.inputs.mass === 1 ? new Promise<EvaluateAnswer>((resolve) => (answerFirst = resolve)) : serverAnswer(request)
    );
    const preview = create();
    preview.setInput("mass", 1);
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    preview.setInput("mass", 2);
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    expect(preview.output.value).toBe(42);

    answerFirst({ errors: [], outputs: [{ inputs: { mass: 1 }, output: -1 }] });
    await vi.advanceTimersByTimeAsync(0);
    expect(preview.output.value).toBe(42);
  });

  it("shows the formula's error and no output nor curve", async () => {
    evaluate.mockResolvedValue({ errors: [{ key: KEY, message: "Unknown name 'mas' at position 0" }], outputs: [] });
    const preview = create();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);

    expect(preview.error.value).toBe("Unknown name 'mas' at position 0");
    expect(preview.output.value).toBeNull();
    expect(preview.curve.value).toEqual([]);
  });

  it("keeps what it showed when the call fails, and stops when its component goes away", async () => {
    const preview = create();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    evaluate.mockResolvedValue(null);
    preview.setInput("mass", 3);
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);
    expect(preview.output.value).toBe(42);

    evaluate.mockClear();
    preview.setInput("mass", 4);
    scope.stop();
    await vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS * 2);
    expect(evaluate).not.toHaveBeenCalled();
  });

  it("starts the calculator again from the examples for another formula", async () => {
    const preview = create();
    preview.setInput("mass", 9);
    inputs.value = [{ name: "points", label: "Points", min: 0, max: 50, example: 5 }];
    await nextTick();
    expect(preview.calculatorInputs.value).toEqual({ points: 5 });
  });
});
