import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { EvaluateAnswer, EvaluateRequest, SettingSchema } from "@/composables/useGameSettings";
import { PREVIEW_DELAY_MS } from "@/composables/useFormulaPreview";
import { mountAdmin } from "@/test/mountAdmin";
import RuleFormulaField from "./RuleFormulaField.vue";

/** A formula setting: its expression, the names it may use as chips, what is wrong with it, and the calculator run on the server. */
const heal: SettingSchema = {
  key: "healing.pulse",
  category: "Healing",
  label: "Heal pulse",
  type: "formula",
  applies: "live",
  default: "mass * 2",
  inputs: [{ name: "mass", label: "Mass (server)", min: 0, max: 1000, example: 100 }],
  names: ["baseHeal"],
};

/** The server runs the formula as mass * 2, or answers with the errors given. */
function fakeEvaluate(errors: EvaluateAnswer["errors"] = []) {
  return vi.fn(async (request: EvaluateRequest): Promise<EvaluateAnswer | null> => {
    if (errors.length > 0) return { errors, outputs: [] };
    if (request.sweep) return { errors: [], outputs: [0, 500, 1000].map((mass) => ({ inputs: { mass }, output: mass * 2 })) };
    return { errors: [], outputs: [{ inputs: request.inputs, output: request.inputs.mass * 2 }] };
  });
}

function mountFormula(props: Partial<{ setting: SettingSchema; value: string; error: string; evaluate: ReturnType<typeof fakeEvaluate> }> = {}) {
  const evaluate = props.evaluate ?? fakeEvaluate();
  const wrapper = mountAdmin(RuleFormulaField, { props: { setting: heal, label: "Heal pulse", value: "mass * 2", evaluate, ...props } });
  return { wrapper, evaluate };
}

const waitForPreview = () => vi.advanceTimersByTimeAsync(PREVIEW_DELAY_MS);

beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("RuleFormulaField", () => {
  it("shows the expression with its label, and a chip for each input and name it may use", () => {
    const { wrapper } = mountFormula();

    expect((wrapper.get("[data-test=formula-text] textarea").element as HTMLTextAreaElement).value).toBe("mass * 2");
    expect(wrapper.get("[data-test=formula-text] label").text()).toBe("Heal pulse");
    const input = wrapper.get("[data-test=formula-input-chip]");
    expect(input.text()).toBe("mass");
    expect(input.attributes("title")).toBe("Mass (0–1000)");
    const name = wrapper.get("[data-test=formula-name-chip]");
    expect(name.text()).toBe("baseHeal");
    expect(name.attributes("title")).toBe("baseHeal");
  });

  it("sends what is typed", async () => {
    const { wrapper } = mountFormula();

    await wrapper.get("[data-test=formula-text] textarea").setValue("mass * 3");

    expect(wrapper.emitted("update")).toEqual([["mass * 3"]]);
  });

  it("puts a chip's name in place of the text selected", async () => {
    const { wrapper } = mountFormula({ value: "x + 1" });
    (wrapper.get("textarea").element as HTMLTextAreaElement).setSelectionRange(4, 5);

    await wrapper.get("[data-test=formula-input-chip]").trigger("click");

    expect(wrapper.emitted("update")).toEqual([["x + mass"]]);
  });

  it("runs the formula on the server for the calculator and its curve, and shows the result", async () => {
    const { wrapper, evaluate } = mountFormula();
    expect(wrapper.get("[data-test=formula-output]").text()).toContain("–");

    await waitForPreview();

    expect(evaluate).toHaveBeenCalledWith({ key: "healing.pulse", expression: "mass * 2", inputs: { mass: 100 } });
    expect(evaluate).toHaveBeenCalledWith(expect.objectContaining({ key: "healing.pulse", sweep: expect.objectContaining({ input: "mass", from: 0, to: 1000 }) }));
    expect(wrapper.get("[data-test=formula-output]").text()).toBe("Result200");
  });

  it("runs it again for a value typed in the calculator", async () => {
    const { wrapper, evaluate } = mountFormula();
    await waitForPreview();

    await wrapper.get("[data-test=formula-calculator] [data-input=mass] input").setValue("50");
    await waitForPreview();

    expect(evaluate).toHaveBeenLastCalledWith({ key: "healing.pulse", expression: "mass * 2", inputs: { mass: 50 } });
    expect(wrapper.get("[data-test=formula-output]").text()).toBe("Result100");
  });

  it("shows what the server said is wrong when it runs it, and no result", async () => {
    const { wrapper } = mountFormula({ evaluate: fakeEvaluate([{ key: "healing.pulse", message: "Unknown name 'mas'." }]) });

    await waitForPreview();

    expect(wrapper.get("[data-test=formula-text] .v-messages").text()).toBe("Unknown name 'mas'.");
    expect(wrapper.get("[data-test=formula-output]").text()).toBe("Result–");
  });

  it("shows the check's error first, and marks the character it names", () => {
    const { wrapper } = mountFormula({ value: "mass * * 2", error: "Unexpected token at position 7" });

    expect(wrapper.get("[data-test=formula-text] .v-messages").text()).toBe("Unexpected token at position 7");
    expect(wrapper.get("[data-test=formula-error-at] mark").text()).toBe("*");
  });

  it("marks nothing for an error that names no position", () => {
    const { wrapper } = mountFormula({ error: "Too long." });

    expect(wrapper.find("[data-test=formula-error-at]").exists()).toBe(false);
  });

  it("has no calculator for a formula without inputs", () => {
    const { wrapper } = mountFormula({ setting: { ...heal, inputs: [] } });

    expect(wrapper.find("[data-test=formula-calculator]").exists()).toBe(false);
    expect(wrapper.find("[data-test=formula-input-chip]").exists()).toBe(false);
  });
});
