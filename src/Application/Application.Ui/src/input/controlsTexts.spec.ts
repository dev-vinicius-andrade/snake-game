import { describe, expect, it } from "vitest";
import { messages as en } from "@/locales/messages/en";
import { messages as pt } from "@/locales/messages/pt";
import { STEERING_WAYS } from "./steeringWays";

const shape = (value: unknown): unknown =>
  typeof value === "object" && value !== null ? Object.fromEntries(Object.entries(value).map(([key, inner]) => [key, shape(inner)])) : typeof value;

const lookup = (messages: unknown, key: string) => key.split(".").reduce<unknown>((node, step) => (node as Record<string, unknown> | undefined)?.[step], messages);

describe("the texts of the controls page", () => {
  it("are in English and in Portuguese, with the same keys", () => {
    expect(shape(pt.controls)).toEqual(shape(en.controls));
    expect(en.home.nav.controlsHint).toBeTruthy();
    expect(pt.home.nav.controlsHint).toBeTruthy();
  });

  it.each([
    ["en", en],
    ["pt", pt],
  ])("%s has a title and a hint for every way to steer", (_name, messages) => {
    for (const way of STEERING_WAYS) {
      expect(lookup(messages, `${way.messageKey}.title`), way.id).toEqual(expect.any(String));
      expect(lookup(messages, `${way.messageKey}.hint`), way.id).toEqual(expect.any(String));
    }
  });

  it.each([
    ["en", en],
    ["pt", pt],
  ])("%s has a notice for every reason a game cannot start the preferred way", (_name, messages) => {
    for (const reason of ["noCameraApi", "notCalibrated", "refused"]) expect(lookup(messages, `controls.fallback.${reason}`), reason).toEqual(expect.any(String));
  });
});
