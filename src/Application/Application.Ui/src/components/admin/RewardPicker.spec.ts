import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { chooseOption } from "@/test/eventsFixtures";
import { mountAdmin, settle } from "@/test/mountAdmin";
import RewardPicker from "./RewardPicker.vue";

/** Which rewards of the catalog a prize or an event gives: every one picked is given. */
const catalog = [
  { id: "lives", name: "Two lives" },
  { id: "surge", name: "Surge" },
];

async function mountPicker(modelValue: string[], rewards = catalog, locale: AppLocale = "en") {
  const wrapper = mountAdmin(RewardPicker, { props: { modelValue, rewards }, locale });
  await settle();
  return wrapper;
}

const chips = (wrapper: Awaited<ReturnType<typeof mountPicker>>) => wrapper.findAll(".v-chip").map((chip) => chip.text());

describe("RewardPicker", () => {
  it("shows the rewards picked by name, with what picking means", async () => {
    const wrapper = await mountPicker(["lives"]);

    expect(wrapper.get("label").text()).toBe("Rewards it gives");
    expect(chips(wrapper)).toEqual(["Two lives"]);
    expect(wrapper.text()).toContain("Every one picked is given. None: no reward besides mass and foods.");
  });

  it("still shows a pick whose reward is gone, by its id, so it can be taken away", async () => {
    const wrapper = await mountPicker(["lives", "old-reward"]);

    expect(chips(wrapper)).toEqual(["Two lives", "old-reward"]);
  });

  it("says to make rewards first when the catalog is empty", async () => {
    const wrapper = await mountPicker([], []);

    expect(wrapper.text()).toContain("Make rewards in the Rewards tab first.");
  });

  it("speaks Portuguese", async () => {
    const wrapper = await mountPicker([], [], "pt");

    expect(wrapper.get("label").text()).toBe("Recompensas que dá");
    expect(wrapper.text()).toContain("Crie recompensas na aba Recompensas primeiro.");
  });

  it("adds a reward picked from the catalog", async () => {
    const wrapper = await mountPicker(["lives"]);

    await chooseOption(wrapper.get("[data-reward-picker]"), "Surge");

    expect(wrapper.emitted("update:modelValue")).toEqual([[["lives", "surge"]]]);
  });

  it("takes a reward away from its chip", async () => {
    const wrapper = await mountPicker(["lives", "surge"]);

    await wrapper.findAll(".v-chip")[0].get(".v-chip__close").trigger("click");

    expect(wrapper.emitted("update:modelValue")).toEqual([[["surge"]]]);
  });
});
