import { describe, expect, it, vi } from "vitest";
import type { SettingSchema, SettingValue } from "@/composables/useGameSettings";
import type { AppLocale } from "@/locales/locale";
import { mountAdmin } from "@/test/mountAdmin";
import RuleField from "./RuleField.vue";

/** One setting of the Rules tab: its control by type, what it sends, its reset, its marks and its description in the language shown. */
const daily: SettingSchema = {
  key: "coins.daily",
  category: "Coins",
  label: "Daily coins (server)",
  description: "Server description of the daily coins.",
  type: "integer",
  min: 0,
  max: 100,
  unit: "coins",
  applies: "live",
  default: 20,
};

interface FieldProps {
  setting?: SettingSchema;
  label?: string;
  value?: SettingValue;
  serverValue?: SettingValue;
  defaultValue?: SettingValue;
  changed?: boolean;
  error?: string;
  conflict?: boolean;
}

function mountField(props: FieldProps = {}, locale: AppLocale = "en") {
  return mountAdmin(RuleField, {
    locale,
    props: { setting: daily, label: "Daily coins", value: 20, serverValue: 20, defaultValue: 20, changed: false, conflict: false, ...props },
  });
}

const hint = (wrapper: ReturnType<typeof mountField>) => wrapper.find(".v-messages").text();

describe("RuleField, a number setting", () => {
  it("shows its label, value, unit and description, and a slider when its range is known", () => {
    const wrapper = mountField();

    const field = wrapper.get("[data-test=rule-number]");
    expect(field.get("label").text()).toBe("Daily coins");
    expect((field.get("input").element as HTMLInputElement).value).toBe("20");
    expect(field.text()).toContain("coins");
    expect(hint(wrapper)).toContain("Coins the first life of a UTC day");
    expect(wrapper.find("[data-test=rule-slider]").exists()).toBe(true);
  });

  it("has no slider when an end of its range is not known", () => {
    const wrapper = mountField({ setting: { ...daily, max: undefined } });

    expect(wrapper.find("[data-test=rule-slider]").exists()).toBe(false);
  });

  it("sends a typed number", async () => {
    const wrapper = mountField();

    await wrapper.get("[data-test=rule-number] input").setValue("35");

    expect(wrapper.emitted("update")).toEqual([[35]]);
  });

  it("sends nothing for text that is not a number, and says so", async () => {
    const wrapper = mountField();

    await wrapper.get("[data-test=rule-number] input").setValue("");

    expect(wrapper.emitted("update")).toBeUndefined();
    expect(hint(wrapper)).toBe("Enter a number.");
  });

  it("sends the value the slider moves to", async () => {
    const wrapper = mountField();

    await wrapper.get("[data-test=rule-slider] .v-slider-thumb").trigger("keydown", { key: "ArrowRight" });

    expect(wrapper.emitted("update")?.at(-1)).toEqual([21]);
  });

  it("shows the error the server gave for the edit", () => {
    const wrapper = mountField({ error: "Must be at most 100." });

    expect(hint(wrapper)).toBe("Must be at most 100.");
  });
});

describe("RuleField, a switch setting", () => {
  const enabled: SettingSchema = { ...daily, key: "cosmeticDrops.enabled", label: "Make cosmetics", type: "boolean", default: true, min: undefined, max: undefined };

  it("shows a switch that sends the value it is switched to", async () => {
    const wrapper = mountField({ setting: enabled, value: false, serverValue: false, defaultValue: true });

    const input = wrapper.get("[data-test=rule-switch] input");
    expect((input.element as HTMLInputElement).checked).toBe(false);
    (input.element as HTMLInputElement).checked = true;
    await input.trigger("input");

    expect(wrapper.emitted("update")).toEqual([[true]]);
    expect(wrapper.find("[data-test=rule-number]").exists()).toBe(false);
  });
});

describe("RuleField, a formula setting", () => {
  it("shows the formula field and passes its edits on", async () => {
    const formula: SettingSchema = { ...daily, key: "damage.bodyShare", type: "formula", default: "0.08", inputs: [] };
    const evaluate = vi.fn(async () => ({ errors: [], outputs: [] }));
    const wrapper = mountAdmin(RuleField, {
      props: { setting: formula, label: "Body share", value: "0.08", serverValue: "0.08", defaultValue: "0.08", changed: false, conflict: false, evaluate },
    });

    await wrapper.get("[data-test=formula-text] textarea").setValue("0.1");

    expect(wrapper.emitted("update")).toEqual([["0.1"]]);
  });
});

describe("RuleField marks", () => {
  it("marks a setting that differs from default, and offers its reset", async () => {
    const wrapper = mountField({ value: 30, serverValue: 30, changed: true });

    expect(wrapper.get("[data-test=rule-changed]").attributes("aria-label")).toBe("Differs from default");
    const reset = wrapper.get("[data-test=rule-reset]");
    expect(reset.attributes("disabled")).toBeUndefined();
    await reset.trigger("click");

    expect(wrapper.emitted("reset")).toHaveLength(1);
  });

  it("offers no reset while both the field and the server are at the default", () => {
    const wrapper = mountField();

    expect(wrapper.find("[data-test=rule-changed]").exists()).toBe(false);
    expect(wrapper.get("[data-test=rule-reset]").attributes("disabled")).toBeDefined();
  });

  it("offers the reset when only the server differs from the default", () => {
    const wrapper = mountField({ serverValue: 40 });

    expect(wrapper.get("[data-test=rule-reset]").attributes("disabled")).toBeUndefined();
  });

  it("says when a change takes effect, unless at once", () => {
    expect(mountField().find("[data-test=rule-applies]").exists()).toBe(false);
    expect(mountField({ setting: { ...daily, applies: "nextLife" } }).get("[data-test=rule-applies]").text()).toBe("next life");
  });

  it("warns of someone else's change, with the server's value, and takes it on request", async () => {
    const wrapper = mountField({ value: 30, serverValue: 45, changed: true, conflict: true });

    const conflict = wrapper.get("[data-test=rule-conflict]");
    expect(conflict.text()).toContain("The server now has 45.");
    await conflict.get("button").trigger("click");

    expect(wrapper.emitted("take-server")).toHaveLength(1);
  });

  it("shows no warning without a conflict", () => {
    expect(mountField().find("[data-test=rule-conflict]").exists()).toBe(false);
  });
});

describe("RuleField description by language", () => {
  const ownerOnly: SettingSchema = {
    ...daily,
    key: "secret.ownerKnob",
    label: "Owner knob",
    description: "Owner knob, in English from the server.",
    labelPt: "Botão do dono",
    descriptionPt: "Botão do dono, em português do servidor.",
  };

  it("in Portuguese, takes the server's Portuguese of an owner-only setting", () => {
    expect(hint(mountField({ setting: ownerOnly }, "pt"))).toBe("Botão do dono, em português do servidor.");
  });

  it("in Portuguese, takes the locale's text of a setting the server has no Portuguese for", () => {
    expect(hint(mountField({}, "pt"))).toContain("Moedas a mais que a primeira vida");
  });

  it("in Portuguese, falls back to the server's English when neither has Portuguese", () => {
    const wrapper = mountField({ setting: { ...ownerOnly, descriptionPt: undefined } }, "pt");

    expect(hint(wrapper)).toBe("Owner knob, in English from the server.");
  });

  it("in English, keeps the server's English of an owner-only setting, not its Portuguese", () => {
    expect(hint(mountField({ setting: ownerOnly }))).toBe("Owner knob, in English from the server.");
  });

  it("in English, takes the locale's text over the server's", () => {
    expect(hint(mountField({ setting: { ...daily, descriptionPt: "Não" } }))).toContain("Coins the first life of a UTC day");
  });
});
