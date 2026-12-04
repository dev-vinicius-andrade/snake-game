import { beforeEach, describe, expect, it, vi } from "vitest";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import type { SettingsSchema, SettingsState, SettingValue } from "@/composables/useGameSettings";
import type { AppLocale } from "@/locales/locale";
import { fakeAxios, httpFailure } from "@/test/fakeAxios";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { exportFile, rulesSchema, rulesState } from "@/test/rulesFixtures";
import RulesEditor from "./RulesEditor.vue";

/**
 * The Rules tab as a whole, its composables running as in the site. The manager is faked at axios (src/test/fakeAxios.ts): the tab calls
 * its composables with no options. The hub that says when the settings change elsewhere is replaced.
 */
vi.mock("axios", () => import("@/test/fakeAxios").then((module) => module.axiosModule));

const revision = vi.hoisted(() => ({ start: vi.fn(async () => {}), stop: vi.fn() }));
vi.mock("@/composables/useGameplayRevision", () => ({
  GAMEPLAY_REVISION_CHANGED: "GameplayRevisionChanged",
  useGameplayRevision: () => ({ watching: { value: false }, ...revision }),
}));

const GAMEPLAY = "/admin/gameplay";
const ADMIN_HEADERS = { "X-Admin-Key": "admin-key" };

/** The manager's game settings routes, on the schema and state given; saves and resets change that state as the manager does. */
function serve(schema: SettingsSchema = rulesSchema, initial: SettingsState = rulesState()) {
  let state = initial;
  const next = (values: Record<string, SettingValue>) => (state = { ...state, revision: Number(state.revision) + 1, values: { ...state.values, ...values } });
  fakeAxios.on("GET", `${GAMEPLAY}/schema`, () => schema);
  fakeAxios.on("GET", `${GAMEPLAY}/settings`, () => state);
  fakeAxios.on("PATCH", `${GAMEPLAY}/settings`, ({ body }) =>
    next(Object.fromEntries((body as { changes: Array<{ key: string; value: SettingValue }> }).changes.map((change) => [change.key, change.value])))
  );
  fakeAxios.on("POST", `${GAMEPLAY}/settings/check`, () => ({ errors: [] }));
  fakeAxios.on("POST", `${GAMEPLAY}/settings/reset`, ({ body }) => {
    const { keys, category } = body as { keys?: string[]; category?: string };
    const reset = schema.settings.filter((setting) => keys?.includes(setting.key) || setting.category === category);
    return next(Object.fromEntries(reset.map((setting) => [setting.key, state.defaults[setting.key]])));
  });
  fakeAxios.on("GET", `${GAMEPLAY}/presets`, () => ({ stored: true, presets: [{ name: "Calm", createdBy: "Ana#0001", createdAt: "2026-11-20T10:00:00Z", settings: 1 }] }));
  fakeAxios.on("GET", `${GAMEPLAY}/presets/Calm`, () => ({ values: { "coins.daily": 30 } }));
  fakeAxios.on("POST", `${GAMEPLAY}/presets/Calm/apply`, () => next({ "coins.daily": 30 }));
  fakeAxios.on("GET", `${GAMEPLAY}/export`, () => JSON.parse(exportFile({ "coins.daily": 20 })));
}

beforeEach(() => {
  fakeAxios.reset();
  sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, "admin-key");
  serve();
});

async function mountRules(locale: AppLocale = "en") {
  const wrapper = mountAdmin(RulesEditor, { locale });
  await settle();
  return wrapper;
}

type Rules = Awaited<ReturnType<typeof mountRules>>;
const shownKeys = (wrapper: Rules) => wrapper.findAll("[data-rule]").map((field) => field.attributes("data-rule"));
const labelOf = (wrapper: Rules, key: string) => wrapper.get(`[data-rule="${key}"] label`).text();
const categoryItem = (wrapper: Rules, name: string) => wrapper.findAll("[data-test=rules-categories] .v-list-item").find((item) => item.text().startsWith(name))!;
const fieldValue = (wrapper: Rules, key: string) => (wrapper.get(`[data-rule="${key}"] input`).element as HTMLInputElement).value;

describe("RulesEditor loading", () => {
  it("loads the settings with the admin credential, then watches for changes made elsewhere", async () => {
    await mountRules();

    expect(fakeAxios.callsTo("GET", `${GAMEPLAY}/schema`)[0].headers).toEqual(ADMIN_HEADERS);
    expect(fakeAxios.callsTo("GET", `${GAMEPLAY}/settings`)).toHaveLength(1);
    expect(revision.start).toHaveBeenCalled();
  });

  it("says it is loading until the settings come", async () => {
    let answer!: (schema: SettingsSchema) => void;
    fakeAxios.on("GET", `${GAMEPLAY}/schema`, () => new Promise((resolve) => (answer = resolve)));
    const wrapper = await mountRules();

    expect(wrapper.text()).toContain("Loading settings…");
    expect(wrapper.find("[data-rule]").exists()).toBe(false);

    answer(rulesSchema);
    await settle();

    expect(wrapper.text()).not.toContain("Loading settings…");
    expect(wrapper.find("[data-rule]").exists()).toBe(true);
  });

  it.each([
    [500, "The manager could not be reached"],
    [401, "That key was not accepted"],
  ])("says why the settings could not be loaded (%i)", async (status, text) => {
    fakeAxios.on("GET", `${GAMEPLAY}/schema`, () => {
      throw httpFailure(status);
    });
    const wrapper = await mountRules();

    expect(wrapper.get("[data-test=rules-error]").text()).toBe(text);
    expect(wrapper.find("[data-rule]").exists()).toBe(false);
  });

  it("asks the manager for nothing without an admin credential", async () => {
    sessionStorage.removeItem(ADMIN_KEY_STORAGE_KEY);
    const wrapper = await mountRules();

    expect(fakeAxios.calls).toHaveLength(0);
    expect(wrapper.find("[data-rule]").exists()).toBe(false);
  });

  it("says nothing matches when the manager describes no settings", async () => {
    serve({ categories: [], settings: [] });
    const wrapper = await mountRules();

    expect(wrapper.get("[data-test=rules-no-match]").text()).toBe("No setting matches.");
    expect(wrapper.findAll("[data-test=rules-categories] .v-list-item")).toHaveLength(0);
  });
});

describe("RulesEditor categories and search", () => {
  it("lists the categories by their names and shows the first one's settings", async () => {
    const wrapper = await mountRules();

    expect(wrapper.findAll("[data-test=rules-categories] .v-list-item").map((item) => item.text())).toEqual(["Coins", "Movement"]);
    expect(shownKeys(wrapper)).toEqual(["coins.daily", "coins.ownerBonus", "coins.serverOnly"]);
    expect(wrapper.get("[data-category=Coins] h3").text()).toBe("Coins");
  });

  it("shows another category's settings when it is picked, the advanced ones only when asked for", async () => {
    const wrapper = await mountRules();

    await categoryItem(wrapper, "Movement").trigger("click");
    expect(shownKeys(wrapper)).toEqual(["movement.turnRate"]);

    const advanced = wrapper.get("[data-test=rules-advanced] input");
    (advanced.element as HTMLInputElement).checked = true;
    await advanced.trigger("input");

    expect(shownKeys(wrapper)).toEqual(["movement.turnRate", "movement.hidden"]);
  });

  it("searches every category, and says when nothing matches", async () => {
    const wrapper = await mountRules();

    await wrapper.get("[data-test=rules-search] input").setValue("turn");
    expect(shownKeys(wrapper)).toEqual(["movement.turnRate"]);

    await wrapper.get("[data-test=rules-search] input").setValue("nothing like this");
    expect(wrapper.get("[data-test=rules-no-match]").text()).toBe("No setting matches.");
  });

  it("counts a category's settings that differ from default", async () => {
    serve(rulesSchema, rulesState({ "coins.daily": 50 }));
    const wrapper = await mountRules();

    expect(categoryItem(wrapper, "Coins").text()).toBe("Coins1");
    expect(categoryItem(wrapper, "Movement").text()).toBe("Movement");
  });
});

describe("RulesEditor labels by language", () => {
  it("in English: the locale's label, else the server's English; an owner-only setting's Portuguese never", async () => {
    const wrapper = await mountRules("en");

    expect(labelOf(wrapper, "coins.daily")).toBe("Daily coins");
    expect(labelOf(wrapper, "coins.ownerBonus")).toBe("Owner bonus");
    expect(labelOf(wrapper, "coins.serverOnly")).toBe("Server only label");
  });

  it("in Portuguese: an owner-only setting's Portuguese from the server, else the locale's label, else the server's English", async () => {
    const wrapper = await mountRules("pt");

    expect(labelOf(wrapper, "coins.ownerBonus")).toBe("Bônus do dono");
    expect(labelOf(wrapper, "coins.daily")).toBe("Moedas diárias");
    expect(labelOf(wrapper, "coins.serverOnly")).toBe("Server only label");
  });
});

describe("RulesEditor edits", () => {
  const editDaily = (wrapper: Rules, value: string) => wrapper.get('[data-rule="coins.daily"] [data-test=rule-number] input').setValue(value);

  it("keeps an edit, counts it, and saves it on the revision it was made on", async () => {
    const wrapper = await mountRules();

    await editDaily(wrapper, "30");
    expect(wrapper.get("[data-test=rules-pending-count]").text()).toBe("1 change");
    expect(fakeAxios.callsTo("PATCH", `${GAMEPLAY}/settings`)).toHaveLength(0);

    await wrapper.get("[data-test=rules-save]").trigger("click");
    await settle();

    const [save] = fakeAxios.callsTo("PATCH", `${GAMEPLAY}/settings`);
    expect(save.body).toEqual({ expectedRevision: 7, changes: [{ key: "coins.daily", value: 30 }] });
    expect(save.headers).toEqual(ADMIN_HEADERS);
    expect(wrapper.text()).toContain("Saved.");
    expect(wrapper.find("[data-test=rules-pending]").exists()).toBe(false);
    expect(categoryItem(wrapper, "Coins").text()).toBe("Coins1");
  });

  it("drops the edits on discard", async () => {
    const wrapper = await mountRules();
    await editDaily(wrapper, "30");

    await wrapper.get("[data-test=rules-discard]").trigger("click");

    expect(wrapper.find("[data-test=rules-pending]").exists()).toBe(false);
    expect(fieldValue(wrapper, "coins.daily")).toBe("20");
    expect(fakeAxios.callsTo("PATCH", `${GAMEPLAY}/settings`)).toHaveLength(0);
  });

  it("says when someone else saved first, and keeps the edit", async () => {
    fakeAxios.on("PATCH", `${GAMEPLAY}/settings`, () => {
      throw httpFailure(409, { error: "revisionChanged" });
    });
    const wrapper = await mountRules();
    await editDaily(wrapper, "30");

    await wrapper.get("[data-test=rules-save]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=rules-error]").text()).toContain("Someone else saved first.");
    expect(wrapper.get("[data-test=rules-pending-count]").text()).toBe("1 change");
  });

  it("puts one setting back to its default", async () => {
    serve(rulesSchema, rulesState({ "coins.daily": 50 }));
    const wrapper = await mountRules();

    await wrapper.get('[data-rule="coins.daily"] [data-test=rule-reset]').trigger("click");
    await settle();

    expect(fakeAxios.callsTo("POST", `${GAMEPLAY}/settings/reset`).map((request) => request.body)).toEqual([{ expectedRevision: 7, keys: ["coins.daily"] }]);
    expect(fieldValue(wrapper, "coins.daily")).toBe("20");
  });

  it("puts a whole category back to its default after asking", async () => {
    const wrapper = await mountRules();

    await wrapper.get("[data-category=Coins] [data-test=rules-reset-category]").trigger("click");
    await settle();
    expect(bodyFind(".v-dialog")?.text()).toContain("Reset Coins?");
    expect(fakeAxios.callsTo("POST", `${GAMEPLAY}/settings/reset`)).toHaveLength(0);

    await bodyFind("[data-test=rules-reset-category-confirm]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("POST", `${GAMEPLAY}/settings/reset`).map((request) => request.body)).toEqual([{ expectedRevision: 7, category: "Coins" }]);
  });
});

describe("RulesEditor presets, export and import", () => {
  it("exports the settings as a file", async () => {
    const saved: Array<{ name: string; blob: Blob }> = [];
    URL.createObjectURL = vi.fn((blob: Blob) => {
      saved.push({ name: "", blob });
      return "blob:export";
    });
    URL.revokeObjectURL = vi.fn();
    const click = vi.spyOn(HTMLAnchorElement.prototype, "click").mockImplementation(function (this: HTMLAnchorElement) {
      saved[saved.length - 1].name = this.download;
    });
    const wrapper = await mountRules();

    await wrapper.get("[data-test=rules-export]").trigger("click");
    await settle();

    expect(click).toHaveBeenCalled();
    expect(saved[0].name).toMatch(/^game-settings-\d{4}-\d{2}-\d{2}\.json$/);
    expect(JSON.parse(await saved[0].blob.text()).values).toEqual({ "coins.daily": 20 });
    click.mockRestore();
  });

  it("says why an export failed", async () => {
    fakeAxios.on("GET", `${GAMEPLAY}/export`, () => {
      throw httpFailure(500);
    });
    const wrapper = await mountRules();

    await wrapper.get("[data-test=rules-export]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=rules-transfer-error]").text()).toBe("The manager could not be reached");
  });

  it("opens the import dialog", async () => {
    const wrapper = await mountRules();
    expect(bodyFind("[data-test=rules-import-dialog]")).toBeNull();

    await wrapper.get("[data-test=rules-import]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-import-dialog]")).not.toBeNull();
  });

  it("loads the presets when their menu opens, applies the one picked after showing the plan, and says it is done", async () => {
    const wrapper = await mountRules();

    await wrapper.get("[data-test=rules-presets]").trigger("click");
    await settle();
    expect(fakeAxios.callsTo("GET", `${GAMEPLAY}/presets`)).toHaveLength(1);

    await bodyFindAll("[data-test=rules-preset-apply]")[0].trigger("click");
    await settle();
    expect(bodyFind("[data-test=rules-preset-dialog]")?.text()).toContain("Apply preset Calm?");
    expect(bodyFind("[data-test=rules-plan-changes]")?.text()).toContain("Daily coins");

    await bodyFind("[data-test=rules-preset-confirm]")!.trigger("click");
    await settle();

    expect(fakeAxios.callsTo("POST", `${GAMEPLAY}/presets/Calm/apply`).map((request) => request.body)).toEqual([{ expectedRevision: 7 }]);
    expect(wrapper.get("[data-test=rules-transfer-notice]").text()).toBe("Preset applied.");
    expect(fieldValue(wrapper, "coins.daily")).toBe("30");
  });
});
