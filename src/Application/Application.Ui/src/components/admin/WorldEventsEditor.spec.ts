import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { chooseOption, fieldByLabel } from "@/test/eventsFixtures";
import { fakeGameplay, fakeGameplayHttp, gameplayConfig, gameplayFailure, gameplayPayload, GAMEPLAY_URL } from "@/test/gameplayFixtures";
import { mountAdmin, settle } from "@/test/mountAdmin";
import WorldEventsEditor from "./WorldEventsEditor.vue";

/** The built-in world events of the Gameplay tab: one card each, switched on or off, with its numbers, the perk and rewards it gives, and old room lists. */
async function mountEvents(http = fakeGameplayHttp(), options: { locale?: AppLocale; load?: boolean } = {}) {
  const { gameplay } = await fakeGameplay(http, options.load ?? true);
  const wrapper = mountAdmin(WorldEventsEditor, { props: { gameplay }, locale: options.locale });
  await settle();
  return { wrapper, gameplay, http };
}

type Events = Awaited<ReturnType<typeof mountEvents>>["wrapper"];
const card = (wrapper: Events, event: string) => wrapper.get(`[data-event="${event}"]`);
const numberIn = (event: string, label: string) => fieldByLabel(label, `[data-event="${event}"]`).get("input");

describe("WorldEventsEditor", () => {
  it("loads the config when there is none yet, with the admin key", async () => {
    const { http } = await mountEvents(fakeGameplayHttp(), { load: false });

    expect(http.get).toHaveBeenCalledWith(GAMEPLAY_URL, "admin-key");
  });

  it("does not load again when the config is there", async () => {
    const { http } = await mountEvents();

    expect(http.get).toHaveBeenCalledTimes(1);
  });

  it("shows every built-in event in its card, in order, with its title and help", async () => {
    const { wrapper } = await mountEvents();

    expect(wrapper.findAll("[data-event]").map((entry) => entry.attributes("data-event"))).toEqual([
      "lightning",
      "meteors",
      "turret",
      "vault",
      "zone",
      "fruitShower",
      "bounty",
      "mines",
      "sugarRush",
      "maze",
    ]);
    expect(card(wrapper, "lightning").text()).toContain("Lightning");
    expect(card(wrapper, "lightning").text()).toContain("A storm: a burst of strikes over a few seconds");
    expect(card(wrapper, "vault").text()).toContain("Vault");
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountEvents(fakeGameplayHttp(), { locale: "pt" });

    expect(wrapper.text()).toContain("Eventos do mundo");
    expect(card(wrapper, "lightning").text()).toContain("Relâmpagos");
    expect(card(wrapper, "vault").text()).toContain("Cofre");
  });

  it("fills an event the saved config leaves out with its defaults", async () => {
    await mountEvents();

    expect((numberIn("lightning", "Min seconds between storms").element as HTMLInputElement).value).toBe("45");
    expect((numberIn("maze", "Prize colour (#rrggbb)").element as HTMLInputElement).value).toBe("#00ff00");
  });

  it("changes an event's numbers in the draft", async () => {
    const { gameplay } = await mountEvents();

    await numberIn("zone", "Mass lost each time").setValue("9");
    await numberIn("lightning", "Aimed share (0 to 1)").setValue("0.5");

    expect(gameplay.draft.value?.worldEvents.zone.damageMass).toBe(9);
    expect(gameplay.draft.value?.worldEvents.lightning.aimedShare).toBe(0.5);
    expect(gameplay.dirty.value).toBe(true);
  });

  it("switches an event off, and shows it off", async () => {
    const { wrapper, gameplay } = await mountEvents();
    expect(card(wrapper, "meteors").classes()).not.toContain("is-off");

    await fieldByLabel("Meteor rain on", '[data-event="meteors"]').get("input").setValue(false);

    expect(gameplay.draft.value?.worldEvents.meteors.enabled).toBe(false);
    expect(card(wrapper, "meteors").classes()).toContain("is-off");
  });

  it("switches every world event off at once", async () => {
    const { gameplay } = await mountEvents();

    await fieldByLabel("World events on").get("input").setValue(false);

    expect(gameplay.draft.value?.worldEvents.enabled).toBe(false);
  });

  it("gives the turret a perk of the list, or none", async () => {
    const { wrapper, gameplay } = await mountEvents();
    expect(fieldByLabel("Gives this perk", '[data-event="turret"]').text()).toContain("Sharpshooter");

    await chooseOption(fieldByLabel("Gives this perk", '[data-event="turret"]'), "No perk");

    expect(gameplay.draft.value?.worldEvents.turret.grantsPerk).toBe("");
    expect(card(wrapper, "turret").text()).toContain("No perk");
  });

  it("shows the rewards an event gives, and adds one", async () => {
    const { wrapper, gameplay } = await mountEvents();
    expect(card(wrapper, "turret").findAll(".v-chip").map((chip) => chip.text())).toEqual(["Two lives"]);

    await chooseOption(card(wrapper, "bounty").get("[data-reward-picker]"), "Surge");

    expect(gameplay.draft.value?.worldEvents.bounty.rewardIds).toEqual(["surge"]);
  });

  it("shows an old room list still in force, and forgets it when asked", async () => {
    const config = gameplayConfig();
    (config.worldEvents as unknown as Record<string, unknown>).lightning = { rooms: ["XKCD"], excludedRooms: ["Lobby"] };
    const { wrapper, gameplay } = await mountEvents(fakeGameplayHttp(gameplayPayload(config)));

    const legacy = card(wrapper, "lightning").get("[data-legacy-rooms]");
    expect(legacy.text()).toContain("only in XKCD.");
    expect(legacy.text()).toContain("not in Lobby.");
    expect(card(wrapper, "meteors").find("[data-legacy-rooms]").exists()).toBe(false);

    await legacy.findAll("button").find((button) => button.text() === "Forget the old room lists")!.trigger("click");

    expect(gameplay.draft.value?.worldEvents.lightning.rooms).toEqual([]);
    expect(card(wrapper, "lightning").find("[data-legacy-rooms]").exists()).toBe(false);
  });

  it.each([
    [500, "The manager could not be reached"],
    [401, "That key was not accepted"],
  ])("says why the config could not be loaded (%i)", async (status, text) => {
    const http = fakeGameplayHttp();
    http.get.mockRejectedValueOnce(gameplayFailure(status));
    const { wrapper } = await mountEvents(http, { load: false });

    expect(wrapper.get("[role=alert]").text()).toBe(text);
    expect(wrapper.find("[data-event]").exists()).toBe(false);
  });

  it("shows nothing of the settings only the owner sees, though the config carries them", async () => {
    const { wrapper } = await mountEvents();

    expect(wrapper.text()).not.toMatch(/\bbots?\b/i);
    expect(wrapper.text()).not.toContain("aggression");
  });
});
