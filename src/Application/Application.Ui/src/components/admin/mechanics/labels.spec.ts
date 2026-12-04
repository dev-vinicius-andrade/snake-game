import { afterEach, describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import i18n from "@/plugins/i18n";
import { effectLabel, fieldLabel, inputLabel, powerUpLabel, targetLabel, triggerLabel } from "./labels";

afterEach(() => {
  i18n.global.locale.value = "en";
});

describe("the labels of the Mechanics tab", () => {
  it.each([
    ["trigger", triggerLabel, "Tick", "Every few seconds", "A cada alguns segundos"],
    ["effect", effectLabel, "GiveMass", "Give mass", "Dar massa"],
    ["input", inputLabel, "mass", "Mass of the snake", null],
    ["target", targetLabel, "Self", "The snake", "A cobra"],
    ["field", fieldLabel, "amount", "Amount", null],
    ["power-up", powerUpLabel, "ExtraShots", "Extra shots", null],
  ] as const)("names a %s the manager gives by the locale's text", (_, label, name, english, portuguese) => {
    expect(label(name)).toBe(english);

    i18n.global.locale.value = "pt";
    const shown = label(name);
    if (portuguese) expect(shown).toBe(portuguese);
    expect(shown).not.toBe(name);
    expect(shown).not.toBe("");
  });

  it.each([
    ["trigger", triggerLabel],
    ["effect", effectLabel],
    ["input", inputLabel],
    ["target", targetLabel],
    ["field", fieldLabel],
    ["power-up", powerUpLabel],
  ] as const)("shows the raw name of a %s the locale has no text for", (_, label) => {
    expect(label("BrandNewThing")).toBe("BrandNewThing");

    i18n.global.locale.value = "pt";
    expect(label("BrandNewThing")).toBe("BrandNewThing");
  });
});

describe("condition builder names", () => {
  it.each([
    ["English", en],
    ["Portuguese", pt],
  ])("name in %s every input the formula chips name, and nothing else", (_name, messages) => {
    expect(Object.keys(messages.admin.mechanics.builder.inputs).sort()).toEqual(Object.keys(messages.admin.mechanics.inputs).sort());
  });
});
