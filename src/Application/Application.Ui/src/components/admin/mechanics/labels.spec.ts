import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";

describe("condition builder names", () => {
  it.each([
    ["English", en],
    ["Portuguese", pt],
  ])("name in %s every input the formula chips name, and nothing else", (_name, messages) => {
    expect(Object.keys(messages.admin.mechanics.builder.inputs).sort()).toEqual(Object.keys(messages.admin.mechanics.inputs).sort());
  });
});
