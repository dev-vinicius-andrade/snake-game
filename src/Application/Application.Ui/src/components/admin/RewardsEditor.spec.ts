import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { fakeGameplay, fakeGameplayHttp, gameplayConfig, gameplayPayload, lastSaved } from "@/test/gameplayFixtures";
import { mountAdmin, settle } from "@/test/mountAdmin";
import RewardsEditor from "./RewardsEditor.vue";

/** The reward catalog of the Gameplay tab: rewards made, named and deleted here, each saying what gives it. */
async function mountRewards(http = fakeGameplayHttp(), locale: AppLocale = "en") {
  const { gameplay } = await fakeGameplay(http);
  const wrapper = mountAdmin(RewardsEditor, { props: { gameplay }, locale });
  await settle();
  return { wrapper, gameplay, http };
}

type Rewards = Awaited<ReturnType<typeof mountRewards>>["wrapper"];
const cards = (wrapper: Rewards) => wrapper.findAll("[data-reward-card]");
const nameOf = (wrapper: Rewards, index: number) => (cards(wrapper)[index].get("input").element as HTMLInputElement).value;

describe("RewardsEditor", () => {
  it("lists the rewards, each with what gives it", async () => {
    const { wrapper } = await mountRewards();

    expect(cards(wrapper)).toHaveLength(2);
    expect(nameOf(wrapper, 0)).toBe("Two lives");
    expect(cards(wrapper)[0].text()).toContain("Given by: Golden apple, the turret");
    expect(cards(wrapper)[1].text()).toContain("Nothing gives this reward yet.");
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountRewards(fakeGameplayHttp(), "pt");

    expect(cards(wrapper)[1].text()).toContain("Nada dá esta recompensa ainda.");
    expect(wrapper.get("[data-reward-add]").text()).toBe("Adicionar recompensa");
  });

  it("says when there is no reward yet", async () => {
    const { wrapper } = await mountRewards(fakeGameplayHttp(gameplayPayload({ ...gameplayConfig(), rewards: [] })));

    expect(wrapper.get("[data-rewards-empty]").text()).toBe("No reward yet.");
    expect(cards(wrapper)).toHaveLength(0);
  });

  it("adds a reward under a free id, and it is saved with the rest", async () => {
    const { wrapper, gameplay, http } = await mountRewards();

    await wrapper.get("[data-reward-add]").trigger("click");
    expect(cards(wrapper)).toHaveLength(3);
    expect(nameOf(wrapper, 2)).toBe("New reward");
    expect(gameplay.dirty.value).toBe(true);

    await gameplay.save();
    expect(lastSaved(http).rewards.map((entry) => entry.id)).toEqual(["lives", "surge", "reward-3"]);
  });

  it("renames a reward", async () => {
    const { wrapper, gameplay } = await mountRewards();

    await cards(wrapper)[1].get("input").setValue("Big surge");

    expect(gameplay.draft.value?.rewards[1].name).toBe("Big surge");
  });

  it("deletes a reward, and takes it away from every prize and event that picked it", async () => {
    const { wrapper, gameplay } = await mountRewards();

    await cards(wrapper)[0].get("[data-reward-remove]").trigger("click");

    expect(cards(wrapper)).toHaveLength(1);
    expect(nameOf(wrapper, 0)).toBe("Surge");
    expect(gameplay.draft.value?.prize.prizes[0].rewardIds).toEqual([]);
    expect(gameplay.draft.value?.worldEvents.turret.rewardIds).toEqual([]);
  });

  it("shows nothing before the config is loaded", async () => {
    const { gameplay } = await fakeGameplay(fakeGameplayHttp(), false);
    const wrapper = mountAdmin(RewardsEditor, { props: { gameplay } });
    await settle();

    expect(wrapper.find("[data-reward-add]").exists()).toBe(false);
  });
});
