import { describe, expect, it } from "vitest";
import type { FormulaInput } from "@/composables/useGameSettings";
import { CURVE_POINTS, curveGeometry, curveSweep, exampleInputs, formatAxis } from "./formulaCurve";

const input = (name: string, min: number, max: number, example: number): FormulaInput => ({ name, label: name, min, max, example });

describe("curveSweep", () => {
  it("runs over mass from its min to its max, 41 points, others at their example", () => {
    expect(curveSweep([input("initialLength", 1, 50, 10), input("mass", 0, 1000, 100)])).toEqual({
      input: "mass",
      from: 0,
      to: 1000,
      points: CURVE_POINTS,
      fixed: { initialLength: 10 },
    });
    expect(CURVE_POINTS).toBe(41);
  });

  it("runs over shooterSize with targetSize at its example for the damage formulas", () => {
    const sweep = curveSweep([input("mass", 0, 1e5, 200), input("shooterSize", 1, 400, 20), input("targetSize", 1, 400, 20)]);
    expect(sweep).toMatchObject({ input: "shooterSize", from: 1, to: 400, fixed: { mass: 200, targetSize: 20 } });
  });

  it("falls back to the first input, and gives nothing without inputs or a range", () => {
    expect(curveSweep([input("points", 0, 100, 10), input("bodyHit", 0, 50, 5)])?.input).toBe("points");
    expect(curveSweep([])).toBeNull();
    expect(curveSweep(undefined)).toBeNull();
    expect(curveSweep([input("mass", 5, 5, 5)])).toBeNull();
  });
});

describe("exampleInputs", () => {
  it("puts every input at its example", () => {
    expect(exampleInputs([input("mass", 0, 10, 3), input("points", 0, 5, 1)])).toEqual({ mass: 3, points: 1 });
    expect(exampleInputs(undefined)).toEqual({});
  });
});

describe("curveGeometry", () => {
  const box = { width: 100, height: 50, pad: 5 };

  it("scales the points into the box, y upwards, and keeps the ends for the axis labels", () => {
    const geometry = curveGeometry(
      [
        { x: 0, y: 0 },
        { x: 5, y: 10 },
        { x: 10, y: 20 },
      ],
      box
    );
    expect(geometry).toEqual({ path: "M5,45 L50,25 L95,5", xMin: 0, xMax: 10, yMin: 0, yMax: 20 });
  });

  it("draws a flat curve across the middle", () => {
    expect(
      curveGeometry(
        [
          { x: 0, y: 3 },
          { x: 10, y: 3 },
        ],
        box
      )?.path
    ).toBe("M5,25 L95,25");
  });

  it("breaks the line where a point is not finite, and gives nothing without any finite point", () => {
    const geometry = curveGeometry(
      [
        { x: 0, y: 0 },
        { x: 1, y: Number.NaN },
        { x: 2, y: 4 },
        { x: 3, y: 2 },
      ],
      box
    );
    expect(geometry?.path).toBe("M5,45 M65,5 L95,25");
    expect(curveGeometry([{ x: 0, y: Number.POSITIVE_INFINITY }], box)).toBeNull();
    expect(curveGeometry([], box)).toBeNull();
  });
});

describe("formatAxis", () => {
  it("keeps three significant digits, exponents for large and tiny numbers", () => {
    expect(formatAxis(0)).toBe("0");
    expect(formatAxis(12)).toBe("12");
    expect(formatAxis(0.08)).toBe("0.08");
    expect(formatAxis(1234.5)).toBe("1230");
    expect(formatAxis(-2.346)).toBe("-2.35");
    expect(formatAxis(1e6)).toBe("1e6");
    expect(formatAxis(250000)).toBe("2.5e5");
    expect(formatAxis(0.0001)).toBe("1e-4");
  });
});
