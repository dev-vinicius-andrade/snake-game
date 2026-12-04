import { describe, expect, it } from "vitest";
import { DEFAULT_LIMITS, newEffect, optionsFrom, type CustomEventBlock, type CustomEventEffect } from "@/game/customEventForm";
import type { AppLocale } from "@/locales/locale";
import { chooseOption, eventOptions, fieldByLabel } from "@/test/eventsFixtures";
import { mountAdmin, settle } from "@/test/mountAdmin";
import CustomEffectEditor from "./CustomEffectEditor.vue";

/** One block of a custom event: when it is on, and the numbers of its kind; every change is sent up as a new effect. */
const kinds = optionsFrom(eventOptions).effects;

async function mountEffect(effect: CustomEventEffect, locale: AppLocale = "en") {
  const wrapper = mountAdmin(CustomEffectEditor, {
    props: { effect, index: 0, durationSeconds: 40, limits: DEFAULT_LIMITS, kinds, looks: ["Lightning", "Meteor"] },
    locale,
  });
  await settle();
  return wrapper;
}

const block = (name: CustomEventBlock) => newEffect(name, kinds);
const updates = (wrapper: Awaited<ReturnType<typeof mountEffect>>) => (wrapper.emitted("update") ?? []).map(([effect]) => effect as CustomEventEffect);
const labels = (wrapper: Awaited<ReturnType<typeof mountEffect>>) => wrapper.findAll(".v-input label").map((label) => label.text());

describe("CustomEffectEditor", () => {
  it("shows a strike block with its number, name, help and fields", async () => {
    const wrapper = await mountEffect(block("Strikes"));

    expect(wrapper.text()).toContain("1. Marked strikes");
    expect(wrapper.text()).toContain("Strikes marked inside the area, each falling after its warning.");
    expect(labels(wrapper)).toEqual(
      expect.arrayContaining(["From second", "To second", "Strikes", "Strike radius", "Marked before it falls (ms)", "Share aimed at snakes (0 to 1)", "Looks like", "Hits heads too"])
    );
    expect(labels(wrapper)).not.toContain("Food a second");
    expect(wrapper.text()).not.toContain("Dangerous");
  });

  it("speaks Portuguese", async () => {
    const wrapper = await mountEffect(block("FoodRain"), "pt");

    expect(wrapper.text()).toContain("1. Chuva de comida");
    expect(wrapper.text()).toContain("Cai comida dentro da área; valer mais que 1 é comida rica.");
  });

  it("sends up the effect with a number changed, and ignores an empty one", async () => {
    const wrapper = await mountEffect(block("Strikes"));

    await fieldByLabel("Strikes", "[data-test=event-effect-0]").get("input").setValue("12");
    await fieldByLabel("Strike radius", "[data-test=event-effect-0]").get("input").setValue("");

    expect(updates(wrapper)).toEqual([{ ...block("Strikes"), count: 12 }]);
  });

  it("runs to the end of the event when the last second is left empty", async () => {
    const wrapper = await mountEffect({ ...block("FoodRain"), toSecond: 20 });

    await fieldByLabel("To second", "[data-test=event-effect-0]").get("input").setValue("");

    expect(updates(wrapper)).toEqual([{ ...block("FoodRain"), toSecond: null }]);
  });

  it("marks a strike block that hits heads as dangerous", async () => {
    const wrapper = await mountEffect(block("Strikes"));

    await wrapper.get("[data-test=event-effect-heads-0] input").setValue(true);
    expect(updates(wrapper)).toEqual([{ ...block("Strikes"), headsToo: true }]);

    await wrapper.setProps({ effect: { ...block("Strikes"), headsToo: true } });
    expect(wrapper.text()).toContain("Dangerous");
  });

  it("changes how the strikes look", async () => {
    const wrapper = await mountEffect(block("Strikes"));

    await chooseOption(fieldByLabel("Looks like", "[data-test=event-effect-0]"), "Meteor");

    expect(updates(wrapper)).toEqual([{ ...block("Strikes"), look: "Meteor" }]);
  });

  it("shows a food rain block with only its fields", async () => {
    const wrapper = await mountEffect(block("FoodRain"));

    expect(labels(wrapper)).toEqual(expect.arrayContaining(["Food a second", "Each food is worth"]));
    expect(labels(wrapper)).not.toContain("Strikes");

    await fieldByLabel("Each food is worth", "[data-test=event-effect-0]").get("input").setValue("4");
    expect(updates(wrapper)).toEqual([{ ...block("FoodRain"), valueFactor: 4 }]);
  });

  it("gives an area effect the amount range of its power-up", async () => {
    const wrapper = await mountEffect(block("AreaEffect"));

    expect(wrapper.get("[data-test=event-effect-kind-0]").text()).toContain("Magnet");
    expect(wrapper.text()).toContain("From 0.01 to 0.99");

    await wrapper.setProps({ effect: { ...block("AreaEffect"), effect: "BoostSpeed", amount: 1 } });
    expect(wrapper.text()).toContain("From 0.1 to 3");
  });

  it("picks another power-up with a sensible amount, and says a switch has none", async () => {
    const wrapper = await mountEffect(block("AreaEffect"));

    await chooseOption(wrapper.get("[data-test=event-effect-kind-0]"), "Invulnerable");
    expect(updates(wrapper)).toEqual([{ ...block("AreaEffect"), effect: "Invulnerable", amount: 0 }]);

    await wrapper.setProps({ effect: updates(wrapper)[0] });
    expect(wrapper.text()).toContain("This effect is on or off: it has no amount.");
    expect(labels(wrapper)).not.toContain("Amount");
  });

  it("asks to be removed", async () => {
    const wrapper = await mountEffect(block("FoodRain"));

    await wrapper.get("[data-test=event-effect-remove-0]").trigger("click");

    expect(wrapper.emitted("remove")).toHaveLength(1);
  });
});
