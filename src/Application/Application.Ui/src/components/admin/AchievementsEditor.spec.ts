import { describe, expect, it } from "vitest";
import type { AppLocale } from "@/locales/locale";
import { achievementsFailure, achievementsPayload, ACHIEVEMENTS_URL, fakeAchievementsHttp, fakeAdminAchievements } from "@/test/achievementsFixtures";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import AchievementsEditor from "./AchievementsEditor.vue";

/** The Achievements tab: the list from the manager, switching one on or off, adding and changing one in a form, and removing one. */
async function mountEditor(http = fakeAchievementsHttp(), locale: AppLocale = "en") {
  const { achievements } = fakeAdminAchievements(http);
  const wrapper = mountAdmin(AchievementsEditor, { props: { achievements }, locale });
  await settle();
  return { wrapper, http, achievements };
}

type Editor = Awaited<ReturnType<typeof mountEditor>>["wrapper"];
const rowIds = (wrapper: Editor) => wrapper.findAll("tbody tr").map((row) => row.attributes("data-test")?.replace("achievement-", ""));
const sortBy = (wrapper: Editor, column: string) => wrapper.get(`button[aria-label="Sort by ${column}"]`).trigger("click");
const form = () => bodyFind("[data-test=achievement-form]");
const formButton = (text: string) => bodyFindAll("[data-test=achievement-form] button").find((button) => button.text() === text)!;
const value = (selector: string) => (bodyFind(selector)!.element as HTMLInputElement).value;

async function pick(selector: string, text: string) {
  await bodyFind(`${selector} .v-field`)!.trigger("click");
  await settle();
  await bodyFindAll(".v-overlay--active .v-list-item")
    .find((item) => item.text() === text)!
    .trigger("click");
  await settle();
}

async function saveForm() {
  await bodyFind("[data-test=achievement-save]")!.trigger("click");
  await settle();
}

describe("AchievementsEditor", () => {
  it("loads the achievements with the admin credential and lists them", async () => {
    const { wrapper, http } = await mountEditor();

    expect(http.get).toHaveBeenCalledWith(ACHIEVEMENTS_URL, "admin-key");
    expect(rowIds(wrapper)).toEqual(["first-blood", "speed-demon", "top-score"]);
    expect(wrapper.get("[data-test=achievement-first-blood]").text()).toContain("First Blood");
    expect(wrapper.get("[data-test=achievement-rule-first-blood]").text()).toBe("Kills ≥ 1");
    expect(wrapper.get("[data-test=achievement-rule-speed-demon]").text()).toBe("Kills ≥ 3 + Longest life ≥ 60 (all in one life)");
    expect(wrapper.get("[data-test=achievement-tier-first-blood]").text()).toBe("Common");
    expect(wrapper.get("[data-test=achievement-tier-top-score]").text()).toBe("Unique · title");
    expect(wrapper.get("[data-test=achievement-speed-demon]").classes()).toContain("off");
  });

  it("says when the achievements cannot be changed, and offers no change", async () => {
    const { wrapper } = await mountEditor(fakeAchievementsHttp(achievementsPayload({ writable: false })));

    expect(wrapper.get("[data-test=achievements-readonly]").text()).toContain("cannot be changed here");
    expect(wrapper.get("[data-test=achievement-add]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=achievement-edit-first-blood]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=achievement-delete-first-blood]").attributes("disabled")).toBeDefined();
    expect(wrapper.get("[data-test=achievement-first-blood] input[type=checkbox]").attributes("disabled")).toBeDefined();
  });

  it("says when the list could not be read", async () => {
    const http = fakeAchievementsHttp();
    http.get.mockRejectedValueOnce(achievementsFailure(500));
    const { wrapper } = await mountEditor(http);

    expect(wrapper.get("[data-test=achievements-error]").text()).toBe("Could not reach the server, please try again.");
  });

  it("sorts by name, rule, tier (easiest first) and whether it is on", async () => {
    const { wrapper } = await mountEditor();

    await sortBy(wrapper, "Achievement");
    expect(rowIds(wrapper)).toEqual(["first-blood", "speed-demon", "top-score"]);
    await sortBy(wrapper, "Achievement");
    expect(rowIds(wrapper)).toEqual(["top-score", "speed-demon", "first-blood"]);

    await sortBy(wrapper, "Unlocked when");
    expect(rowIds(wrapper)).toEqual(["top-score", "first-blood", "speed-demon"]);

    await sortBy(wrapper, "Tier");
    expect(rowIds(wrapper)).toEqual(["first-blood", "speed-demon", "top-score"]);
    await sortBy(wrapper, "Tier");
    expect(rowIds(wrapper)).toEqual(["top-score", "speed-demon", "first-blood"]);

    await sortBy(wrapper, "On");
    expect(rowIds(wrapper)).toEqual(["first-blood", "top-score", "speed-demon"]);
  });

  it("switches one on or off at once, keeping the site's words of a built-in one", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=achievement-first-blood] input[type=checkbox]").trigger("click");
    await settle();

    expect(http.put).toHaveBeenCalledWith(`${ACHIEVEMENTS_URL}/first-blood`, "admin-key", {
      icon: "game-icons:bloody-sword",
      stat: "kills",
      threshold: 1,
      enabled: false,
      tier: "common",
      texts: { en: { name: "First Blood", description: "Kill 1 snake." }, pt: { name: "Primeiro Sangue", description: "Derrote 1 cobra." } },
    });
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("adds an achievement from the form", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=achievement-add]").trigger("click");
    await settle();
    expect(form()!.text()).toContain("New achievement");
    await bodyFind("[data-test=achievement-id] input")!.setValue("  night-owl ");
    await bodyFind("[data-test=achievement-threshold] input")!.setValue("5");
    const texts = bodyFindAll("[data-test=achievement-texts-en] input");
    await texts[0].setValue("Night owl");
    await texts[1].setValue("Play five games.");
    await saveForm();

    expect(http.put).toHaveBeenCalledWith(`${ACHIEVEMENTS_URL}/night-owl`, "admin-key", {
      icon: "game-icons:trophy",
      stat: "games",
      threshold: 5,
      enabled: true,
      tier: "common",
      texts: { en: { name: "Night owl", description: "Play five games." } },
    });
    expect(form()).toBeNull();
  });

  it("asks for up to the most conditions the manager takes, each removable while more than one is left", async () => {
    const { wrapper, http } = await mountEditor();
    await wrapper.get("[data-test=achievement-add]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=achievement-condition-remove-0]")!.attributes("disabled")).toBeDefined();
    await bodyFind("[data-test=achievement-condition-add]")!.trigger("click");
    await bodyFind("[data-test=achievement-condition-add]")!.trigger("click");
    await settle();

    expect(bodyFindAll("[data-test^=achievement-condition-remove-]")).toHaveLength(3);
    expect(bodyFind("[data-test=achievement-condition-add]")!.attributes("disabled")).toBeDefined();
    // Each new condition takes a stat not asked yet.
    expect(bodyFindAll("[data-test=achievement-stat]").map((select) => select.text())).toEqual([
      expect.stringContaining("Games played"),
      expect.stringContaining("Deaths"),
      expect.stringContaining("Kills"),
    ]);

    await bodyFind("[data-test=achievement-condition-remove-1]")!.trigger("click");
    await bodyFind("[data-test=achievement-id] input")!.setValue("two-things");
    await saveForm();

    expect((http.put.mock.calls[0][2] as { conditions: unknown }).conditions).toEqual([
      { stat: "games", threshold: 1 },
      { stat: "kills", threshold: 1 },
    ]);
  });

  it("in one life, changes a stat a life does not report to one it does, and offers only those", async () => {
    const { wrapper, http } = await mountEditor();
    await wrapper.get("[data-test=achievement-add]").trigger("click");
    await settle();

    await pick("[data-test=achievement-scope]", "All in one life");

    expect(bodyFind("[data-test=achievement-stat]")!.text()).toContain("Kills");
    await bodyFind("[data-test=achievement-stat] .v-field")!.trigger("click");
    await settle();
    expect(bodyFindAll(".v-overlay--active .v-list-item").map((item) => item.text())).toEqual(["Kills", "Foods eaten", "Longest life"]);

    await bodyFind("[data-test=achievement-id] input")!.setValue("one-life");
    await saveForm();
    expect(http.put.mock.calls[0][2]).toMatchObject({ stat: "kills", scope: "oneLife" });
  });

  it("offers a title only for a unique achievement of one record stat over all lives", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=achievement-edit-top-score]").trigger("click");
    await settle();
    expect(bodyFind("[data-test=achievement-title]")).not.toBeNull();

    await pick("[data-test=achievement-tier]", "Epic");
    expect(bodyFind("[data-test=achievement-title]")).toBeNull();
  });

  it("sends no title once the achievement can no longer be one", async () => {
    const { wrapper, http } = await mountEditor();
    await wrapper.get("[data-test=achievement-edit-top-score]").trigger("click");
    await settle();

    await bodyFind("[data-test=achievement-condition-add]")!.trigger("click");
    await saveForm();

    expect(http.put.mock.calls[0][2]).not.toHaveProperty("title");
  });

  it("opens a built-in one with its id fixed and the site's words in the form", async () => {
    const { wrapper } = await mountEditor();

    await wrapper.get("[data-test=achievement-edit-first-blood]").trigger("click");
    await settle();

    expect(form()!.text()).toContain("Change achievement");
    expect(bodyFind("[data-test=achievement-id] input")!.attributes("disabled")).toBeDefined();
    expect(value("[data-test=achievement-texts-en] input")).toBe("First Blood");
    expect(value("[data-test=achievement-texts-pt] input")).toBe("Primeiro Sangue");
  });

  it.each([
    ["duplicateStat", "Two conditions ask for the same stat: keep the higher one."],
    ["invalidId", "The id must be lower case letters, digits and dashes, 2 to 40 characters."],
    ["needsMigration", "The database does not have the table for several conditions yet"],
  ])("keeps the form open and says why the manager refused (%s)", async (code, message) => {
    const http = fakeAchievementsHttp();
    http.put.mockRejectedValueOnce(achievementsFailure(400, code));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=achievement-edit-speed-demon]").trigger("click");
    await settle();
    await saveForm();

    expect(bodyFind("[data-test=achievement-form-error]")!.text()).toContain(message);
    expect(wrapper.find("[data-test=achievements-error]").exists()).toBe(false);
  });

  it("closes the form on cancel without asking the server", async () => {
    const { wrapper, http } = await mountEditor();
    await wrapper.get("[data-test=achievement-edit-speed-demon]").trigger("click");
    await settle();

    await formButton("Cancel").trigger("click");
    await settle();

    expect(form()).toBeNull();
    expect(http.put).not.toHaveBeenCalled();
  });

  it("removes one after asking", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=achievement-delete-speed-demon]").trigger("click");
    await settle();
    expect(bodyFind(".v-overlay--active")!.text()).toContain("Remove this achievement?");
    await bodyFind("[data-test=achievement-confirm-delete]")!.trigger("click");
    await settle();

    expect(http.delete).toHaveBeenCalledWith(`${ACHIEVEMENTS_URL}/speed-demon`, "admin-key");
    expect(http.get).toHaveBeenCalledTimes(2);
  });

  it("says why one could not be removed", async () => {
    const http = fakeAchievementsHttp();
    http.delete.mockRejectedValueOnce(achievementsFailure(409, "inUse"));
    const { wrapper } = await mountEditor(http);

    await wrapper.get("[data-test=achievement-delete-first-blood]").trigger("click");
    await settle();
    await bodyFind("[data-test=achievement-confirm-delete]")!.trigger("click");
    await settle();

    expect(wrapper.get("[data-test=achievements-error]").text()).toBe("Players have unlocked it, so it cannot be removed. Switch it off instead.");
  });

  it("does not remove on cancel", async () => {
    const { wrapper, http } = await mountEditor();

    await wrapper.get("[data-test=achievement-delete-first-blood]").trigger("click");
    await settle();
    await bodyFindAll(".v-overlay--active button")
      .find((button) => button.text() === "Cancel")!
      .trigger("click");
    await settle();

    expect(http.delete).not.toHaveBeenCalled();
  });

  it("speaks Portuguese", async () => {
    const { wrapper } = await mountEditor(fakeAchievementsHttp(), "pt");

    expect(wrapper.get("[data-test=achievement-add]").text()).toBe("Nova conquista");
    expect(wrapper.get("[data-test=achievement-first-blood]").text()).toContain("Primeiro Sangue");
    expect(wrapper.get("[data-test=achievement-speed-demon]").text()).toContain("Demônio veloz");
    expect(wrapper.get("[data-test=achievement-rule-first-blood]").text()).toBe("Abates ≥ 1");
    expect(wrapper.get("[data-test=achievement-tier-first-blood]").text()).toBe("Comum");
  });
});
