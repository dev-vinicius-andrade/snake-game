import type { FormulaInput } from "@/composables/useGameSettings";

/** How many runs of a formula draw its curve (docs/research/CONFIG_ENGINE.md, 3b). */
export const CURVE_POINTS = 41;

export interface CurveSweep {
  /** The input the curve runs over, from its min to its max. */
  input: string;
  from: number;
  to: number;
  points: number;
  /** Every other input, held at its example. */
  fixed: Record<string, number>;
}

/**
 * What a formula's curve runs over: `shooterSize` for the damage formulas (those with `shooterSize` and `targetSize`), else `mass`,
 * else the first input. Null for a formula without inputs or whose input has no range.
 */
export function curveSweep(inputs: readonly FormulaInput[] | undefined): CurveSweep | null {
  if (!inputs || inputs.length === 0) return null;
  const has = (name: string) => inputs.some((input) => input.name === name);
  const name = has("shooterSize") && has("targetSize") ? "shooterSize" : has("mass") ? "mass" : inputs[0].name;
  const swept = inputs.find((input) => input.name === name)!;
  if (!(Number.isFinite(swept.min) && Number.isFinite(swept.max)) || swept.max <= swept.min) return null;
  const fixed = Object.fromEntries(inputs.filter((input) => input.name !== name).map((input) => [input.name, input.example]));
  return { input: name, from: swept.min, to: swept.max, points: CURVE_POINTS, fixed };
}

/** Every input at its example: where the calculator starts. */
export const exampleInputs = (inputs: readonly FormulaInput[] | undefined): Record<string, number> =>
  Object.fromEntries((inputs ?? []).map((input) => [input.name, input.example]));

export interface CurvePoint {
  x: number;
  y: number;
}

export interface CurveBox {
  width: number;
  height: number;
  /** Room left on every side so the line is not cut by the edge. */
  pad: number;
}

export interface CurveGeometry {
  /** SVG path data; empty when there is nothing to draw. */
  path: string;
  xMin: number;
  xMax: number;
  yMin: number;
  yMax: number;
}

const round2 = (value: number) => Math.round(value * 100) / 100;

/**
 * Scales points into a box (y grows upwards) and joins them into one path. A point that is not finite breaks the line. A flat curve is
 * drawn across the middle.
 */
export function curveGeometry(points: readonly CurvePoint[], box: CurveBox): CurveGeometry | null {
  const finite = points.filter((point) => Number.isFinite(point.x) && Number.isFinite(point.y));
  if (finite.length === 0) return null;
  const xs = finite.map((point) => point.x);
  const ys = finite.map((point) => point.y);
  const xMin = Math.min(...xs);
  const xMax = Math.max(...xs);
  const yMin = Math.min(...ys);
  const yMax = Math.max(...ys);
  const innerWidth = box.width - box.pad * 2;
  const innerHeight = box.height - box.pad * 2;
  const sx = (x: number) => box.pad + (xMax === xMin ? innerWidth / 2 : ((x - xMin) / (xMax - xMin)) * innerWidth);
  const sy = (y: number) => box.pad + (yMax === yMin ? innerHeight / 2 : innerHeight - ((y - yMin) / (yMax - yMin)) * innerHeight);

  const parts: string[] = [];
  let drawing = false;
  for (const point of points) {
    if (!Number.isFinite(point.x) || !Number.isFinite(point.y)) {
      drawing = false;
      continue;
    }
    parts.push(`${drawing ? "L" : "M"}${round2(sx(point.x))},${round2(sy(point.y))}`);
    drawing = true;
  }
  return { path: parts.join(" "), xMin, xMax, yMin, yMax };
}

/** A short label for an axis end: at most three significant digits, large and tiny numbers with an exponent. */
export function formatAxis(value: number): string {
  if (!Number.isFinite(value)) return String(value);
  if (value === 0) return "0";
  const size = Math.abs(value);
  if (size >= 1e5 || size < 1e-3) return value.toExponential(1).replace(".0e", "e").replace("e+", "e");
  return String(Number(value.toPrecision(3)));
}
