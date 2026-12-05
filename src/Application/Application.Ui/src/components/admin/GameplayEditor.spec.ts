import { describe, expect, it } from "vitest";
import { SCRIPT_EXAMPLE } from "@/composables/useAdminGameplay";
import { SCRIPT_TEMPLATES } from "@/game/scriptTemplates";
import type { AppLocale } from "@/locales/locale";
import { chooseOption, fieldByLabel } from "@/test/eventsFixtures";
import { fakeGameplay, fakeGameplayHttp, gameplayFailure, gameplayPayload, GAMEPLAY_URL, lastSaved, polyfillTextRanges, STORED_SECTIONS } from "@/test/gameplayFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import GameplayEditor from "./GameplayEditor.vue";

/**
 * The Gameplay tab: the save bar, and the perks, rewards, prizes, world events and private room timeouts in tabs. The rewards and world events
 * editors have specs of their own, so they are stubbed here unless a test is about them.
 */
const STUBS = { RewardsEditor: true, WorldEventsEditor: true };

polyfillTextRanges();

async function mountGameplay(http = fakeGameplayHttp(), options: { locale?: AppLocale; load?: boolean; stubs?: Record<string, unknown> } = {}) {
  const { gameplay } = await fakeGameplay(http, options.load ?? true);
  const wrapper = mountAdmin(GameplayEditor, { props: { gameplay }, locale: options.locale, stubs: options.stubs ?? STUBS });
  await settle();
  return { wrapper, gameplay, http };
}

type Editor = Awaited<ReturnType<typeof mountGameplay>>["wrapper"];
const button = (wrapper: Editor, text: string) => wrapper.findAll("button").find((entry) => entry.text() === text)!;
const panels = (wrapper: Editor) => wrapper.findAll(".v-expansion-panel");
const panel = (wrapper: Editor, index: number) => panels(wrapper)[index];
const status = (wrapper: Editor) => wrapper.find(".save-bar [role=status]");
const alert = (wrapper: Editor) => wrapper.find("[role=alert]");
const isDisabled = (element: { attributes: (name: string) => string | undefined }) => element.attributes("disabled") !== undefined;

async function openPerk(wrapper: Editor, index: number) {
  await panel(wrapper, index).get(".v-expansion-panel-title").trigger("click");
  await settle();
}

async function showTab(wrapper: Editor, title: string) {
  await wrapper.findAll(".v-tab").find((tab) => tab.text() === title)!.trigger("click");
  await settle();
}

describe("GameplayEditor", () => {
  it("loads the config with the admin key when there is none yet", async () => {
    const { http } = await mountGameplay(fakeGameplayHttp(), { load: false });

    expect(http.get).toHaveBeenCalledWith(GAMEPLAY_URL, "admin-key");
  });

  it("lists the perks closed, each with its id, foods, and whether it is off or scripted", async () => {
    const { wrapper } = await mountGameplay();

    expect(panels(wrapper)).toHaveLength(2);
    expect(panel(wrapper, 0).text()).toContain("Sharpshooter");
    expect(panel(wrapper, 0).text()).toContain("sharpshooter · 10");
    expect(panel(wrapper, 0).text()).toContain("script");
    expect(panel(wrapper, 0).text()).not.toContain("off");
    expect(panel(wrapper, 1).text()).toContain("off");
    expect(panel(wrapper, 1).classes()).toContain("is-off");
    expect(wrapper.findAll(".v-expansion-panel--active")).toHaveLength(0);
    expect(wrapper.text()).toContain("This is how every room starts out, and what only the administrator can make.");
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountGameplay(fakeGameplayHttp(), { locale: "pt" });

    expect(wrapper.findAll(".v-tab").map((tab) => tab.text())).toContain("Poderes");
    expect(panel(wrapper, 1).text()).toContain("desligado");
    expect(button(wrapper, "Salvar")).toBeDefined();
  });

  it.each([
    [500, undefined, "The manager could not be reached"],
    [403, undefined, "That key was not accepted"],
  ])("says why the config could not be loaded (%i)", async (code, message, text) => {
    const http = fakeGameplayHttp();
    http.get.mockRejectedValueOnce(gameplayFailure(code, message));
    const { wrapper } = await mountGameplay(http, { load: false });

    expect(alert(wrapper).text()).toBe(text);
    expect(wrapper.find(".v-tabs").exists()).toBe(false);
  });

  it("shows each part in its own tab", async () => {
    const { wrapper } = await mountGameplay();
    const visible = (selector: string) => (wrapper.get(selector).element as HTMLElement).style.display !== "none";

    expect(visible("rewards-editor-stub")).toBe(false);
    await showTab(wrapper, "Rewards");
    expect(visible("rewards-editor-stub")).toBe(true);
    expect(panels(wrapper)[0].isVisible()).toBe(false);

    await showTab(wrapper, "World events");
    expect(visible("world-events-editor-stub")).toBe(true);
    expect(visible("rewards-editor-stub")).toBe(false);
  });
});

describe("GameplayEditor saving", () => {
  it("offers save and undo only once something changed, and says there are unsaved changes", async () => {
    const { wrapper } = await mountGameplay();
    expect(isDisabled(button(wrapper, "Save"))).toBe(true);
    expect(isDisabled(button(wrapper, "Undo edits"))).toBe(true);
    expect(status(wrapper).exists()).toBe(false);

    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    expect(status(wrapper).text()).toBe("You have unsaved changes");
    expect(isDisabled(button(wrapper, "Save"))).toBe(false);
  });

  it("saves the draft and says the game servers pick it up", async () => {
    const { wrapper, http } = await mountGameplay();
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Save").trigger("click");
    await settle();

    expect(http.put.mock.calls[0].slice(0, 2)).toEqual([GAMEPLAY_URL, "admin-key"]);
    expect(lastSaved(http).perks.killFoodsCredit).toBe(5);
    expect(status(wrapper).text()).toBe("Saved. Game servers pick it up within a few seconds.");
    expect(isDisabled(button(wrapper, "Save"))).toBe(true);
  });

  it("never sends the sections kept elsewhere, the owner-only bot settings among them", async () => {
    const { wrapper, http } = await mountGameplay();
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Save").trigger("click");
    await settle();

    for (const section of STORED_SECTIONS) expect(lastSaved(http)).not.toHaveProperty(section);
  });

  it("says why the server refused the config, and keeps the edits", async () => {
    const http = fakeGameplayHttp();
    http.put.mockRejectedValueOnce(gameplayFailure(400, "Perk ids must be unique."));
    const { wrapper } = await mountGameplay(http);
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Save").trigger("click");
    await settle();

    expect(alert(wrapper).text()).toBe("Perk ids must be unique.");
    expect(isDisabled(button(wrapper, "Save"))).toBe(false);
  });

  it("says the key was refused on save", async () => {
    const http = fakeGameplayHttp();
    http.put.mockRejectedValueOnce(gameplayFailure(401));
    const { wrapper } = await mountGameplay(http);
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Save").trigger("click");
    await settle();

    expect(alert(wrapper).text()).toBe("That key was not accepted");
  });

  it("reloads when another admin saved first and says so", async () => {
    const http = fakeGameplayHttp();
    http.put.mockRejectedValueOnce(gameplayFailure(409));
    const { wrapper } = await mountGameplay(http);
    const newer = gameplayPayload();
    newer.current.revision = "r2";
    newer.current.config.perks.killFoodsCredit = 7;
    http.get.mockResolvedValueOnce(newer);
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Save").trigger("click");
    await settle();

    expect(http.get).toHaveBeenCalledTimes(2);
    expect(alert(wrapper).text()).toContain("Someone else saved first");
  });

  it("undoes the edits", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await fieldByLabel("Foods a kill counts for").get("input").setValue("5");

    await button(wrapper, "Undo edits").trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.killFoodsCredit).toBe(3);
    expect(status(wrapper).exists()).toBe(false);
  });

  it("loads the defaults into the draft, unsaved", async () => {
    const { wrapper } = await mountGameplay();

    await button(wrapper, "Load defaults").trigger("click");
    await settle();

    expect(panels(wrapper)).toHaveLength(1);
    expect(status(wrapper).text()).toBe("You have unsaved changes");
  });
});

describe("GameplayEditor perks", () => {
  it("adds a perk under a free id, open", async () => {
    const { wrapper } = await mountGameplay();

    await button(wrapper, "Add a perk").trigger("click");
    await settle();

    expect(panels(wrapper)).toHaveLength(3);
    expect(panel(wrapper, 2).text()).toContain("New perk");
    expect(panel(wrapper, 2).text()).toContain("perk-3 · 10");
    expect(panel(wrapper, 2).classes()).toContain("v-expansion-panel--active");
  });

  it("removes a perk", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);

    await panel(wrapper, 0).findAll("button").find((entry) => entry.text() === "Remove")!.trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.perks.map((perk) => perk.id)).toEqual(["dasher"]);
  });

  it("edits a perk's name and effects", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);
    const perk = () => gameplay.draft.value!.perks.perks[0];

    await fieldByLabel("Name", ".v-expansion-panel--active").get("input").setValue("Sniper");
    await button(wrapper, "Add an effect").trigger("click");
    await settle();
    await chooseOption(panel(wrapper, 0).findAll(".perk-effect .v-select")[1], "Boost speed");

    expect(perk().name).toBe("Sniper");
    expect(perk().effects.map((entry) => entry.effect)).toEqual(["ExtraShots", "BoostSpeed"]);
    expect(panel(wrapper, 0).text()).toContain("Added to the boost speed factor.");
  });

  it("keeps a perk's last effect unless a script does the work", async () => {
    const { wrapper } = await mountGameplay();
    await openPerk(wrapper, 0);
    await openPerk(wrapper, 1);
    const removeEffect = (index: number) => panel(wrapper, index).findAll("button").find((entry) => entry.text() === "Remove effect")!;

    expect(isDisabled(removeEffect(0))).toBe(false);
    expect(isDisabled(removeEffect(1))).toBe(true);
  });

  it("asks a perk limited to one event for that event", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);
    expect(panel(wrapper, 0).text()).not.toContain("Event it is for");

    await chooseOption(panel(wrapper, 0).get(".perk-effect .v-select"), "Event resistance");
    await chooseOption(fieldByLabel("Event it is for", ".v-expansion-panel--active"), "All events");

    expect(gameplay.draft.value?.perks.perks[0].effects[0]).toMatchObject({ effect: "EventResistance", target: "" });
  });

  it("asks a perk with a lasting ability for its cooldown and how long it lasts", async () => {
    const { wrapper } = await mountGameplay();
    await openPerk(wrapper, 1);

    const ability = panel(wrapper, 1).get("[data-ability]");
    expect(ability.text()).toContain("Cooldown (seconds)");
    expect(ability.text()).toContain("Lasts (seconds)");
    expect(panel(wrapper, 0).find("[data-ability]").exists()).toBe(false);
  });

  it("adds tiers, and says when a reward-only tier is not last", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 1);
    expect(panel(wrapper, 1).findAll("[data-tier]").map((tier) => tier.get("strong").text())).toEqual(["II"]);

    await panel(wrapper, 1).get("[data-tier] .v-switch input").setValue(true);
    expect(panel(wrapper, 1).find("[data-tier-problem]").exists()).toBe(false);

    await panel(wrapper, 1).findAll("button").find((entry) => entry.text() === "Add a tier")!.trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.perks[1].tiers).toEqual([
      { foodsRequired: 40, multiplier: 1.5, rewardOnly: true },
      { foodsRequired: 60, multiplier: 2, rewardOnly: false },
    ]);
    expect(panel(wrapper, 1).get("[data-tier-problem]").text()).toBe(
      "A reward-only tier must come after every tier that foods can reach (they are ordered by foods)."
    );
  });

  it("shows an old room list on a perk, and forgets it when asked", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 1);

    expect(panel(wrapper, 1).get("[data-legacy-rooms]").text()).toContain("only in XKCD.");
    await button(wrapper, "Forget the old room lists").trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.perks[1].rooms).toEqual([]);
    expect(panel(wrapper, 1).find("[data-legacy-rooms]").exists()).toBe(false);
  });

  it("gives a perk an icon from the picker field", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);

    await panel(wrapper, 0).get("[data-test=icon-picker] input").setValue("mdi-target");

    expect(gameplay.draft.value?.perks.perks[0].icon).toBe("mdi-target");
  });
});

describe("GameplayEditor perk scripts", () => {
  it("checks a script with the server and says it is accepted", async () => {
    const { wrapper, http } = await mountGameplay();
    await openPerk(wrapper, 0);

    expect(panel(wrapper, 0).get(".perk-script-warning").text()).toBe("A perk with a script is off in every room until a room switches it on (Rooms tab).");
    await button(wrapper, "Check script").trigger("click");
    await settle();

    expect(http.checkScript).toHaveBeenCalledWith(`${GAMEPLAY_URL}/check-script`, "admin-key", "function modify() { return {}; }");
    expect(panel(wrapper, 0).get(".perk-script [role=status]").text()).toBe("The script is accepted.");
  });

  it("says what the server found wrong in a script", async () => {
    const http = fakeGameplayHttp();
    http.checkScript.mockResolvedValueOnce({ ok: false, error: "Line 1: unexpected token" });
    const { wrapper } = await mountGameplay(http);
    await openPerk(wrapper, 0);

    await button(wrapper, "Check script").trigger("click");
    await settle();

    const result = panel(wrapper, 0).get(".perk-script [role=status]");
    expect(result.text()).toBe("Line 1: unexpected token");
    expect(result.classes()).toContain("text-error");
  });

  it("says the server could not check the script", async () => {
    const http = fakeGameplayHttp();
    http.checkScript.mockRejectedValueOnce(gameplayFailure(500));
    const { wrapper } = await mountGameplay(http);
    await openPerk(wrapper, 0);

    await button(wrapper, "Check script").trigger("click");
    await settle();

    expect(panel(wrapper, 0).get(".perk-script [role=status]").text()).toBe("The manager could not be reached");
  });

  it("gives a perk a script from the example, in the code editor", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 1);

    await panel(wrapper, 1).findAll("button").find((entry) => entry.text() === "Add a script")!.trigger("click");
    await settle();
    await settle();

    expect(gameplay.draft.value?.perks.perks[1].script).toBe(SCRIPT_EXAMPLE);
    expect(panel(wrapper, 1).find(".cm-content").exists()).toBe(true);
  });

  it("replaces the script with a template", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);

    await button(wrapper, "Start from a template").trigger("click");
    await settle();
    await bodyFindAll(".v-overlay--active .v-list-item").find((item) => item.text().startsWith("Comeback"))!.trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.perks[0].script).toBe(SCRIPT_TEMPLATES.find((template) => template.id === "comeback")!.code);
  });

  it("takes a script away, but not from a perk whose script is all it does", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await openPerk(wrapper, 0);

    await button(wrapper, "Remove script").trigger("click");
    await settle();

    expect(gameplay.draft.value?.perks.perks[0].script).toBeUndefined();
    expect(button(wrapper, "Add a script")).toBeDefined();
  });
});

describe("GameplayEditor prizes and rooms", () => {
  it("lists the kinds of prize, keeps the last one, and adds one", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await showTab(wrapper, "Prizes");
    const removes = () => wrapper.findAll("button").filter((entry) => entry.text() === "Remove prize");

    expect(wrapper.findAll(".perk-card")).toHaveLength(2);
    expect(wrapper.findAll(".perk-card")[1].classes()).toContain("is-off");

    await removes()[1].trigger("click");
    await settle();
    expect(removes()).toHaveLength(1);
    expect(isDisabled(removes()[0])).toBe(true);

    await button(wrapper, "Add a prize").trigger("click");
    await settle();
    expect(gameplay.draft.value?.prize.prizes.map((kind) => kind.id)).toEqual(["golden-apple", "prize-2"]);
  });

  it("gives a prize a perk of the list and shows the rewards it picked", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await showTab(wrapper, "Prizes");
    const first = wrapper.findAll(".perk-card")[0];

    expect(first.findAll(".v-chip").map((chip) => chip.text())).toEqual(["Two lives"]);
    await chooseOption(first.findAll(".v-select")[0], "Dasher");

    expect(gameplay.draft.value?.prize.prizes[0].grantsPerk).toBe("dasher");
  });

  it("sets how long private rooms live", async () => {
    const { wrapper, gameplay } = await mountGameplay();
    await showTab(wrapper, "Private room timeouts");

    await fieldByLabel("Longest a private room lives (minutes, 0: no limit)").get("input").setValue("90");

    expect(gameplay.draft.value?.rooms.maxPrivateRoomMinutes).toBe(90);
  });
});

describe("GameplayEditor and the settings only the owner sees", () => {
  it("shows none of them in any tab, though the config carries them", async () => {
    const { wrapper } = await mountGameplay(fakeGameplayHttp(), { stubs: {} });

    expect(wrapper.text()).not.toMatch(/\bbots?\b/i);
    expect(wrapper.text()).not.toContain("botBrain");
    expect(wrapper.text()).not.toContain("aggression");
    expect(bodyFind("[data-rule^=bots]")).toBeNull();
  });
});
