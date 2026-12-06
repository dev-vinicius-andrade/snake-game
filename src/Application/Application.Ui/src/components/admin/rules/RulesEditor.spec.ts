import { beforeEach, describe, expect, it, vi } from "vitest";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import type { EvaluateRequest, GameSettingsHttp, SettingsSchema, SettingsState, SettingValue } from "@/composables/useGameSettings";
import type { GameSettingsTransferHttp } from "@/composables/useGameSettingsTransfer";
import type { AppLocale } from "@/locales/locale";
import { bodyFind, bodyFindAll, mountAdmin, settle } from "@/test/mountAdmin";
import { exportFile, rulesSchema, rulesState } from "@/test/rulesFixtures";
import RulesEditor from "./RulesEditor.vue";

/**
 * The Rules tab as a whole, its composables running as in the site. Both the settings and transfer HTTP clients are injected via props
 * (dependency injection), so no module-level axios mock is needed. The hub that says when the settings change elsewhere is replaced.
 */

const revision = vi.hoisted(() => ({ start: vi.fn(async () => {}), stop: vi.fn() }));
vi.mock("@/composables/useGameplayRevision", () => ({
  GAMEPLAY_REVISION_CHANGED: "GameplayRevisionChanged",
  useGameplayRevision: () => ({ watching: { value: false }, ...revision }),
}));

const ADMIN_CREDENTIAL = "admin-key";

interface FakeCall {
  method: string;
  url: string;
  headers: Record<string, string>;
  body?: unknown;
}

const calls: FakeCall[] = [];

function trackCall(method: string, url: string, credential: string, body?: unknown) {
  calls.push({ method, url, headers: { "X-Admin-Key": credential }, body });
}

/** Builds a fake GameSettingsHttp that serves the given schema and mutable state, tracking all calls. */
function fakeSettingsHttp(schema: SettingsSchema = rulesSchema, initial: SettingsState = rulesState()): GameSettingsHttp & { getState: () => SettingsState } {
  let state = initial;
  const next = (values: Record<string, SettingValue>) => (state = { ...state, revision: Number(state.revision) + 1, values: { ...state.values, ...values } });
  return {
    getState: () => state,
    schema: vi.fn(async (url: string, credential: string) => {
      trackCall("GET", url, credential);
      return schema;
    }),
    settings: vi.fn(async (url: string, credential: string) => {
      trackCall("GET", url, credential);
      return state;
    }),
    change: vi.fn(async (url: string, credential: string, body: { expectedRevision: number | null; changes: Array<{ key: string; value: SettingValue }> }) => {
      trackCall("PATCH", url, credential, body);
      return next(Object.fromEntries(body.changes.map((c) => [c.key, c.value])));
    }),
    check: vi.fn(async (url: string, credential: string, body: unknown) => {
      trackCall("POST", url, credential, body);
      return { errors: [] };
    }),
    reset: vi.fn(async (url: string, credential: string, body: { keys?: string[]; category?: string }) => {
      trackCall("POST", url, credential, body);
      const resetKeys = schema.settings.filter((s) => body.keys?.includes(s.key) || s.category === body.category);
      return next(Object.fromEntries(resetKeys.map((s) => [s.key, state.defaults[s.key]])));
    }),
    evaluate: vi.fn(async (url: string, credential: string, body: EvaluateRequest) => {
      trackCall("POST", url, credential, body);
      return { errors: [], outputs: [] };
    }),
  };
}

/** Builds a fake GameSettingsTransferHttp that serves presets, export, and import, tracking all calls. */
function fakeTransferHttp(overrides: Partial<GameSettingsTransferHttp> = {}): GameSettingsTransferHttp {
  return {
    presets: overrides.presets ?? vi.fn(async (url: string, credential: string) => {
      trackCall("GET", url, credential);
      return { stored: true, presets: [{ name: "Calm", createdBy: "Ana#0001", createdAt: "2026-11-20T10:00:00Z", settings: 1 }] };
    }),
    preset: overrides.preset ?? vi.fn(async (url: string, credential: string) => {
      trackCall("GET", url, credential);
      return { values: { "coins.daily": 30 } };
    }),
    savePreset: overrides.savePreset ?? vi.fn(async (url: string, credential: string, body: unknown) => {
      trackCall("POST", url, credential, body);
      return {};
    }),
    deletePreset: overrides.deletePreset ?? vi.fn(async (url: string, credential: string) => {
      trackCall("DELETE", url, credential);
      return {};
    }),
    applyPreset: overrides.applyPreset ?? vi.fn(async (url: string, credential: string, body: unknown) => {
      trackCall("POST", url, credential, body);
      return { revision: 8, values: { "coins.daily": 30 }, defaults: {} };
    }),
    exportSettings: overrides.exportSettings ?? vi.fn(async (url: string, credential: string) => {
      trackCall("GET", url, credential);
      return JSON.parse(exportFile({ "coins.daily": 20 }));
    }),
    importSettings: overrides.importSettings ?? vi.fn(async (url: string, credential: string, body: unknown) => {
      trackCall("POST", url, credential, body);
      return { revision: 8, values: {}, defaults: {} };
    }),
    check: overrides.check ?? vi.fn(async (url: string, credential: string, body: unknown) => {
      trackCall("POST", url, credential, body);
      return { errors: [] };
    }),
  };
}

beforeEach(() => {
  calls.splice(0);
  sessionStorage.setItem(ADMIN_KEY_STORAGE_KEY, ADMIN_CREDENTIAL);
});

async function mountRules(options: { locale?: AppLocale; schema?: SettingsSchema; state?: SettingsState; settingsHttp?: GameSettingsHttp; transferHttp?: GameSettingsTransferHttp } = {}) {
  const settingsHttp = options.settingsHttp ?? fakeSettingsHttp(options.schema, options.state);
  const transferHttp = options.transferHttp ?? fakeTransferHttp();
  const wrapper = mountAdmin(RulesEditor, { props: { settingsHttp, transferHttp }, locale: options.locale });
  await settle();
  return { wrapper, settingsHttp, transferHttp };
}

type Rules = Awaited<ReturnType<typeof mountRules>>["wrapper"];
const shownKeys = (wrapper: Rules) => wrapper.findAll("[data-rule]").map((field) => field.attributes("data-rule"));
const labelOf = (wrapper: Rules, key: string) => wrapper.get(`[data-rule="${key}"] label`).text();
const categoryItem = (wrapper: Rules, name: string) => wrapper.findAll("[data-test=rules-categories] .v-list-item").find((item) => item.text().startsWith(name))!;
const fieldValue = (wrapper: Rules, key: string) => (wrapper.get(`[data-rule="${key}"] input`).element as HTMLInputElement).value;

describe("RulesEditor loading", () => {
  it("loads the settings with the admin credential, then watches for changes made elsewhere", async () => {
    const { settingsHttp } = await mountRules();

    expect(settingsHttp.schema).toHaveBeenCalledWith(expect.stringContaining("/schema"), ADMIN_CREDENTIAL);
    expect(settingsHttp.settings).toHaveBeenCalledTimes(1);
    expect(revision.start).toHaveBeenCalled();
  });

  it("says it is loading until the settings come", async () => {
    let resolveSchema!: (schema: SettingsSchema) => void;
    const settingsHttp = fakeSettingsHttp();
    settingsHttp.schema = vi.fn(async () => new Promise((resolve) => { resolveSchema = resolve; }));
    const { wrapper } = await mountRules({ settingsHttp });

    expect(wrapper.text()).toContain("Loading settings…");
    expect(wrapper.find("[data-rule]").exists()).toBe(false);

    resolveSchema(rulesSchema);
    await settle();

    expect(wrapper.text()).not.toContain("Loading settings…");
    expect(wrapper.find("[data-rule]").exists()).toBe(true);
  });

  it.each([
    [500, "The manager could not be reached"],
    [401, "That key was not accepted"],
  ])("says why the settings could not be loaded (%i)", async (status, text) => {
    const settingsHttp = fakeSettingsHttp();
    settingsHttp.schema = vi.fn(async () => {
      throw Object.assign(new Error(`HTTP ${status}`), { status, response: { status, data: null } });
    });
    const { wrapper } = await mountRules({ settingsHttp });

    expect(wrapper.get("[data-test=rules-error]").text()).toBe(text);
    expect(wrapper.find("[data-rule]").exists()).toBe(false);
  });

  it("asks the manager for nothing without an admin credential", async () => {
    sessionStorage.removeItem(ADMIN_KEY_STORAGE_KEY);
    const settingsHttp = fakeSettingsHttp();
    const { wrapper } = await mountRules({ settingsHttp });

    expect(settingsHttp.schema).not.toHaveBeenCalled();
    expect(settingsHttp.settings).not.toHaveBeenCalled();
    expect(wrapper.find("[data-rule]").exists()).toBe(false);
  });

  it("says nothing matches when the manager describes no settings", async () => {
    const { wrapper } = await mountRules({ schema: { categories: [], settings: [] } });

    expect(wrapper.get("[data-test=rules-no-match]").text()).toBe("No setting matches.");
    expect(wrapper.findAll("[data-test=rules-categories] .v-list-item")).toHaveLength(0);
  });
});

describe("RulesEditor categories and search", () => {
  it("lists the categories by their names and shows the first one's settings", async () => {
    const { wrapper } = await mountRules();

    expect(wrapper.findAll("[data-test=rules-categories] .v-list-item").map((item) => item.text())).toEqual(["Coins", "Movement"]);
    expect(shownKeys(wrapper)).toEqual(["coins.daily", "coins.ownerBonus", "coins.serverOnly"]);
    expect(wrapper.get("[data-category=Coins] h3").text()).toBe("Coins");
  });

  it("shows another category's settings when it is picked, the advanced ones only when asked for", async () => {
    const { wrapper } = await mountRules();

    await categoryItem(wrapper, "Movement").trigger("click");
    expect(shownKeys(wrapper)).toEqual(["movement.turnRate"]);

    const advanced = wrapper.get("[data-test=rules-advanced] input");
    (advanced.element as HTMLInputElement).checked = true;
    await advanced.trigger("input");

    expect(shownKeys(wrapper)).toEqual(["movement.turnRate", "movement.hidden"]);
  });

  it("searches every category, and says when nothing matches", async () => {
    const { wrapper } = await mountRules();

    await wrapper.get("[data-test=rules-search] input").setValue("turn");
    expect(shownKeys(wrapper)).toEqual(["movement.turnRate"]);

    await wrapper.get("[data-test=rules-search] input").setValue("nothing like this");
    expect(wrapper.get("[data-test=rules-no-match]").text()).toBe("No setting matches.");
  });

  it("counts a category's settings that differ from default", async () => {
    const { wrapper } = await mountRules({ state: rulesState({ "coins.daily": 50 }) });

    expect(categoryItem(wrapper, "Coins").text()).toBe("Coins1");
    expect(categoryItem(wrapper, "Movement").text()).toBe("Movement");
  });
});

describe("RulesEditor labels by language", () => {
  it("in English: the locale's label, else the server's English; an owner-only setting's Portuguese never", async () => {
    const { wrapper } = await mountRules({ locale: "en" });

    expect(labelOf(wrapper, "coins.daily")).toBe("Daily coins");
    expect(labelOf(wrapper, "coins.ownerBonus")).toBe("Owner bonus");
    expect(labelOf(wrapper, "coins.serverOnly")).toBe("Server only label");
  });

  it("in Portuguese: an owner-only setting's Portuguese from the server, else the locale's label, else the server's English", async () => {
    const { wrapper } = await mountRules({ locale: "pt" });

    expect(labelOf(wrapper, "coins.ownerBonus")).toBe("Bônus do dono");
    expect(labelOf(wrapper, "coins.daily")).toBe("Moedas diárias");
    expect(labelOf(wrapper, "coins.serverOnly")).toBe("Server only label");
  });
});

describe("RulesEditor edits", () => {
  const editDaily = (wrapper: Rules, value: string) => wrapper.get('[data-rule="coins.daily"] [data-test=rule-number] input').setValue(value);

  it("keeps an edit, counts it, and saves it on the revision it was made on", async () => {
    const { wrapper, settingsHttp } = await mountRules();

    await editDaily(wrapper, "30");
    expect(wrapper.get("[data-test=rules-pending-count]").text()).toBe("1 change");
    expect(settingsHttp.change).not.toHaveBeenCalled();

    await wrapper.get("[data-test=rules-save]").trigger("click");
    await settle();

    expect(settingsHttp.change).toHaveBeenCalledWith(
      expect.stringContaining("/settings"),
      ADMIN_CREDENTIAL,
      { expectedRevision: 7, changes: [{ key: "coins.daily", value: 30 }] },
    );
    expect(wrapper.text()).toContain("Saved.");
    expect(wrapper.find("[data-test=rules-pending]").exists()).toBe(false);
    expect(categoryItem(wrapper, "Coins").text()).toBe("Coins1");
  });

  it("drops the edits on discard", async () => {
    const { wrapper, settingsHttp } = await mountRules();
    await editDaily(wrapper, "30");

    await wrapper.get("[data-test=rules-discard]").trigger("click");

    expect(wrapper.find("[data-test=rules-pending]").exists()).toBe(false);
    expect(fieldValue(wrapper, "coins.daily")).toBe("20");
    expect(settingsHttp.change).not.toHaveBeenCalled();
  });

  it("says when someone else saved first, and keeps the edit", async () => {
    const settingsHttp = fakeSettingsHttp();
    settingsHttp.change = vi.fn(async () => {
      throw Object.assign(new Error("HTTP 409"), { status: 409, response: { status: 409, data: { error: "revisionChanged" } } });
    });
    const { wrapper } = await mountRules({ settingsHttp });
    await editDaily(wrapper, "30");

    await wrapper.get("[data-test=rules-save]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=rules-error]").text()).toContain("Someone else saved first.");
    expect(wrapper.get("[data-test=rules-pending-count]").text()).toBe("1 change");
  });

  it("puts one setting back to its default", async () => {
    const { wrapper, settingsHttp } = await mountRules({ state: rulesState({ "coins.daily": 50 }) });

    await wrapper.get('[data-rule="coins.daily"] [data-test=rule-reset]').trigger("click");
    await settle();

    expect(settingsHttp.reset).toHaveBeenCalledWith(
      expect.stringContaining("/reset"),
      ADMIN_CREDENTIAL,
      { expectedRevision: 7, keys: ["coins.daily"] },
    );
    expect(fieldValue(wrapper, "coins.daily")).toBe("20");
  });

  it("puts a whole category back to its default after asking", async () => {
    const { wrapper, settingsHttp } = await mountRules();

    await wrapper.get("[data-category=Coins] [data-test=rules-reset-category]").trigger("click");
    await settle();
    expect(bodyFind(".v-dialog")?.text()).toContain("Reset Coins?");
    expect(settingsHttp.reset).not.toHaveBeenCalled();

    await bodyFind("[data-test=rules-reset-category-confirm]")!.trigger("click");
    await settle();

    expect(settingsHttp.reset).toHaveBeenCalledWith(
      expect.stringContaining("/reset"),
      ADMIN_CREDENTIAL,
      { expectedRevision: 7, category: "Coins" },
    );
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
    const { wrapper } = await mountRules();

    await wrapper.get("[data-test=rules-export]").trigger("click");
    await settle();

    expect(click).toHaveBeenCalled();
    expect(saved[0].name).toMatch(/^game-settings-\d{4}-\d{2}-\d{2}\.json$/);
    expect(JSON.parse(await saved[0].blob.text()).values).toEqual({ "coins.daily": 20 });
    click.mockRestore();
  });

  it("says why an export failed", async () => {
    const transferHttp = fakeTransferHttp({
      exportSettings: vi.fn(async () => {
        throw Object.assign(new Error("HTTP 500"), { status: 500, response: { status: 500, data: null } });
      }),
    });
    const { wrapper } = await mountRules({ transferHttp });

    await wrapper.get("[data-test=rules-export]").trigger("click");
    await settle();

    expect(wrapper.get("[data-test=rules-transfer-error]").text()).toBe("The manager could not be reached");
  });

  it("opens the import dialog", async () => {
    const { wrapper } = await mountRules();
    expect(bodyFind("[data-test=rules-import-dialog]")).toBeNull();

    await wrapper.get("[data-test=rules-import]").trigger("click");
    await settle();

    expect(bodyFind("[data-test=rules-import-dialog]")).not.toBeNull();
  });

  it("loads the presets when their menu opens, applies the one picked after showing the plan, and says it is done", async () => {
    const { wrapper, transferHttp } = await mountRules();

    await wrapper.get("[data-test=rules-presets]").trigger("click");
    await settle();
    expect(transferHttp.presets).toHaveBeenCalledTimes(1);

    await bodyFindAll("[data-test=rules-preset-apply]")[0].trigger("click");
    await settle();
    expect(bodyFind("[data-test=rules-preset-dialog]")?.text()).toContain("Apply preset Calm?");
    expect(bodyFind("[data-test=rules-plan-changes]")?.text()).toContain("Daily coins");

    await bodyFind("[data-test=rules-preset-confirm]")!.trigger("click");
    await settle();

    expect(transferHttp.applyPreset).toHaveBeenCalledWith(
      expect.stringContaining("/presets/Calm/apply"),
      ADMIN_CREDENTIAL,
      { expectedRevision: 7 },
    );
    expect(wrapper.get("[data-test=rules-transfer-notice]").text()).toBe("Preset applied.");
    expect(fieldValue(wrapper, "coins.daily")).toBe("30");
  });
});