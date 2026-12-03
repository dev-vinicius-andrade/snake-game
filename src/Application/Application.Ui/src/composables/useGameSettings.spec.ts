import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { effectScope } from "vue";
import { ACCOUNT_CREDENTIAL } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY } from "./useAdminRooms";
import { CHECK_DELAY_MS, POLL_MS, useGameSettings, type GameSettingsHttp, type SettingsSchema, type SettingsState } from "./useGameSettings";

class MemoryStorage {
  values = new Map<string, string>();
  getItem = (key: string) => this.values.get(key) ?? null;
  setItem = (key: string, value: string) => void this.values.set(key, value);
  removeItem = (key: string) => void this.values.delete(key);
}

const schema: SettingsSchema = {
  categories: ["Shots", "Damage"],
  settings: [
    { key: "snakeRules.shotCostMass", category: "Shots", label: "Mass a shot costs at least", type: "integer", min: 0, max: 1000, unit: "mass", applies: "live", default: 1 },
    { key: "snakeRules.shotCostShare", category: "Shots", label: "Share a shot costs", type: "number", min: 0, max: 0.1, step: 0.001, unit: "share", applies: "live", default: 0.005 },
    { key: "massDamage.bodyShare", category: "Damage", label: "Body share", type: "number", min: 0, max: 1, applies: "live", default: 0.08 },
    { key: "massDamage.headShare", category: "Damage", label: "Head share", type: "number", applies: "nextLife", default: 0.25, advanced: true },
  ],
};

const defaults = { "snakeRules.shotCostMass": 1, "snakeRules.shotCostShare": 0.005, "massDamage.bodyShare": 0.08, "massDamage.headShare": 0.25 };
const state = (revision: number, values: Record<string, number> = {}): SettingsState => ({ revision, values: { ...defaults, ...values }, defaults });

const failure = (status: number, body?: unknown) => Object.assign(new Error(`HTTP ${status}`), { status, body });

type Mocked = { [K in keyof GameSettingsHttp]: ReturnType<typeof vi.fn> };
let http: Mocked;
let storage: MemoryStorage;

const create = (credential: string | null = "secret") => {
  if (credential) storage.setItem(ADMIN_KEY_STORAGE_KEY, credential);
  return useGameSettings({ managerUrl: "http://manager.test/", http: http as unknown as GameSettingsHttp, storage });
};

const loaded = async () => {
  const settings = create();
  await settings.load();
  return settings;
};

beforeEach(() => {
  vi.useFakeTimers();
  http = {
    schema: vi.fn(async () => schema),
    settings: vi.fn(async () => state(1, { "massDamage.bodyShare": 0.1 })),
    change: vi.fn(async (_url: string, _who: string, body: { changes: { key: string; value: number }[] }) =>
      state(2, { "massDamage.bodyShare": 0.1, ...Object.fromEntries(body.changes.map((change) => [change.key, change.value])) })
    ),
    check: vi.fn(async () => ({ errors: [] })),
    reset: vi.fn(async () => state(2)),
    evaluate: vi.fn(async () => ({ errors: [], outputs: [{ inputs: { mass: 100 }, output: 1 }] })),
  };
  storage = new MemoryStorage();
});

afterEach(() => {
  vi.useRealTimers();
});

describe("useGameSettings", () => {
  it("loads the schema and the values, grouped by category, and knows which differ from default", async () => {
    const settings = await loaded();

    expect(http.schema).toHaveBeenCalledWith("http://manager.test/admin/gameplay/schema", "secret");
    expect(http.settings).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings", "secret");
    expect(settings.status.value).toBe("ready");
    expect(settings.revision.value).toBe(1);
    expect([...settings.byCategory.value.keys()]).toEqual(["Shots", "Damage"]);
    expect(settings.byCategory.value.get("Damage")?.map((setting) => setting.key)).toEqual(["massDamage.bodyShare", "massDamage.headShare"]);
    expect([...settings.changedFromDefault.value]).toEqual(["massDamage.bodyShare"]);
    expect(settings.pendingCount.value).toBe(0);
  });

  it("asks with the signed in account as well as with a key, and does nothing without either", async () => {
    await create(ACCOUNT_CREDENTIAL).load();
    expect(http.schema).toHaveBeenCalledWith("http://manager.test/admin/gameplay/schema", ACCOUNT_CREDENTIAL);

    storage = new MemoryStorage();
    http.schema.mockClear();
    await create(null).load();
    expect(http.schema).not.toHaveBeenCalled();
  });

  it("refused (401 or 403) signs the tab out", async () => {
    http.schema.mockRejectedValue(failure(401));
    const settings = await loaded();

    expect(settings.status.value).toBe("signedOut");
    expect(settings.error.value).toBe("invalidKey");
  });

  it("checks every edit together 400 ms after the last one, and shows the errors by key", async () => {
    http.check.mockResolvedValue({ errors: [{ key: "snakeRules.shotCostMass", message: "Must be a whole number" }] });
    const settings = await loaded();

    settings.edit("snakeRules.shotCostMass", 2.5);
    await vi.advanceTimersByTimeAsync(CHECK_DELAY_MS - 100);
    settings.edit("snakeRules.shotCostShare", 0.01);
    await vi.advanceTimersByTimeAsync(CHECK_DELAY_MS - 1);
    expect(http.check).not.toHaveBeenCalled();
    await vi.advanceTimersByTimeAsync(1);

    expect(http.check).toHaveBeenCalledTimes(1);
    expect(http.check).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/check", "secret", {
      changes: [
        { key: "snakeRules.shotCostMass", value: 2.5 },
        { key: "snakeRules.shotCostShare", value: 0.01 },
      ],
    });
    expect(settings.fieldErrors.value).toEqual({ "snakeRules.shotCostMass": "Must be a whole number" });
    expect(settings.hasErrors.value).toBe(true);
    expect(settings.pendingCount.value).toBe(2);
    expect(settings.valueOf("snakeRules.shotCostShare")).toBe(0.01);
  });

  it("an edit back to the saved value is no edit, and discard drops them all", async () => {
    const settings = await loaded();

    settings.edit("snakeRules.shotCostMass", 3);
    settings.edit("massDamage.bodyShare", 0.2);
    settings.edit("snakeRules.shotCostMass", 1);
    expect(Object.keys(settings.pending.value)).toEqual(["massDamage.bodyShare"]);

    settings.discard();
    expect(settings.pendingCount.value).toBe(0);
    await vi.advanceTimersByTimeAsync(CHECK_DELAY_MS);
    expect(http.check).not.toHaveBeenCalled();
  });

  it("saves every edit against the revision they were made on", async () => {
    const settings = await loaded();
    settings.edit("snakeRules.shotCostMass", 5);

    expect(await settings.save()).toBe(true);

    expect(http.change).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings", "secret", {
      expectedRevision: 1,
      changes: [{ key: "snakeRules.shotCostMass", value: 5 }],
    });
    expect(settings.status.value).toBe("saved");
    expect(settings.revision.value).toBe(2);
    expect(settings.values.value["snakeRules.shotCostMass"]).toBe(5);
    expect(settings.pendingCount.value).toBe(0);
  });

  it("does not save while a field has an error", async () => {
    http.check.mockResolvedValue({ errors: [{ key: "snakeRules.shotCostMass", message: "Too big" }] });
    const settings = await loaded();
    settings.edit("snakeRules.shotCostMass", 5000);
    await vi.advanceTimersByTimeAsync(CHECK_DELAY_MS);

    expect(await settings.save()).toBe(false);
    expect(http.change).not.toHaveBeenCalled();
  });

  it("a save refused with 400 shows the errors on their fields and keeps the edits", async () => {
    http.change.mockRejectedValue(failure(400, { errors: [{ key: "massDamage.bodyShare", message: "Body share must be at most the max share" }] }));
    const settings = await loaded();
    settings.edit("massDamage.bodyShare", 0.5);

    expect(await settings.save()).toBe(false);

    expect(settings.fieldErrors.value).toEqual({ "massDamage.bodyShare": "Body share must be at most the max share" });
    expect(settings.pending.value).toEqual({ "massDamage.bodyShare": 0.5 });
    expect(settings.status.value).toBe("ready");
  });

  it("a save that finds someone saved first (409) reads the values again, keeps the edits and flags the keys that changed there", async () => {
    http.change.mockRejectedValue(failure(409, { error: "revisionChanged", revision: 2 }));
    const settings = await loaded();
    settings.edit("snakeRules.shotCostMass", 4);
    settings.edit("snakeRules.shotCostShare", 0.02);
    http.settings.mockResolvedValue(state(2, { "massDamage.bodyShare": 0.1, "snakeRules.shotCostMass": 7 }));

    expect(await settings.save()).toBe(false);

    expect(settings.error.value).toBe("revisionChanged");
    expect(settings.revision.value).toBe(2);
    expect(settings.values.value["snakeRules.shotCostMass"]).toBe(7);
    expect(settings.pending.value).toEqual({ "snakeRules.shotCostMass": 4, "snakeRules.shotCostShare": 0.02 });
    expect([...settings.conflictKeys.value]).toEqual(["snakeRules.shotCostMass"]);

    settings.takeServerValue("snakeRules.shotCostMass");
    expect(settings.conflictKeys.value.size).toBe(0);
    expect(settings.pending.value).toEqual({ "snakeRules.shotCostShare": 0.02 });
  });

  it("polls every 10 s: a new revision updates the values and flags a pending edit that changed there", async () => {
    const settings = await loaded();
    settings.startPolling();
    settings.edit("massDamage.bodyShare", 0.3);
    settings.edit("snakeRules.shotCostShare", 0.02);

    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(http.settings).toHaveBeenCalledTimes(2);
    expect(settings.conflictKeys.value.size).toBe(0);

    http.settings.mockResolvedValue(state(5, { "massDamage.bodyShare": 0.12, "snakeRules.shotCostMass": 3 }));
    await vi.advanceTimersByTimeAsync(POLL_MS);

    expect(settings.revision.value).toBe(5);
    expect(settings.values.value["snakeRules.shotCostMass"]).toBe(3);
    expect(settings.valueOf("snakeRules.shotCostMass")).toBe(3);
    expect([...settings.conflictKeys.value]).toEqual(["massDamage.bodyShare"]);
    expect(settings.valueOf("massDamage.bodyShare")).toBe(0.3);
    settings.stopPolling();
  });

  it("resets one key on the server and drops its edit", async () => {
    const settings = await loaded();
    settings.edit("massDamage.bodyShare", 0.3);

    expect(await settings.resetKey("massDamage.bodyShare")).toBe(true);

    expect(http.reset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/reset", "secret", { expectedRevision: 1, keys: ["massDamage.bodyShare"] });
    expect(settings.pendingCount.value).toBe(0);
    expect(settings.values.value["massDamage.bodyShare"]).toBe(0.08);
    expect(settings.changedFromDefault.value.size).toBe(0);
  });

  it("resets a category on the server and drops only the edits of that category", async () => {
    const settings = await loaded();
    settings.edit("massDamage.bodyShare", 0.3);
    settings.edit("snakeRules.shotCostMass", 9);

    expect(await settings.resetCategory("Damage")).toBe(true);

    expect(http.reset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/reset", "secret", { expectedRevision: 1, category: "Damage" });
    expect(settings.pending.value).toEqual({ "snakeRules.shotCostMass": 9 });
  });

  describe("formulas (string values)", () => {
    const COST = "snakeRules.shotCostFormula";
    const DEFAULT_COST = "max(shotCostMass, floor(mass * shotCostShare + 1e-9))";
    const formulaSchema: SettingsSchema = {
      categories: ["Shots"],
      settings: [
        ...schema.settings.slice(0, 1),
        {
          key: COST,
          category: "Shots",
          label: "Shot cost",
          type: "formula",
          min: 0,
          max: 1e6,
          integer: true,
          applies: "live",
          default: DEFAULT_COST,
          inputs: [{ name: "mass", label: "Mass", min: 0, max: 100000, example: 100 }],
          names: ["shotCostMass", "shotCostShare"],
        },
      ],
    };
    const formulaDefaults = { "snakeRules.shotCostMass": 1, [COST]: DEFAULT_COST };
    const formulaState = (revision: number, values: Record<string, number | string> = {}): SettingsState => ({
      revision,
      values: { ...formulaDefaults, ...values },
      defaults: formulaDefaults,
    });

    beforeEach(() => {
      http.schema.mockResolvedValue(formulaSchema);
      http.settings.mockResolvedValue(formulaState(1));
    });

    it("an edited expression is pending, differs from default, and going back to the saved text is no edit", async () => {
      const settings = await loaded();
      settings.edit(COST, "mass * 0.01");

      expect(settings.pending.value).toEqual({ [COST]: "mass * 0.01" });
      expect(settings.valueOf(COST)).toBe("mass * 0.01");
      expect(settings.changedFromDefault.value.has(COST)).toBe(true);

      settings.edit(COST, DEFAULT_COST);
      expect(settings.pendingCount.value).toBe(0);
      expect(settings.changedFromDefault.value.has(COST)).toBe(false);
    });

    it("keeps the samples of a check and the per key error of a formula", async () => {
      http.check.mockResolvedValue({
        errors: [{ key: COST, message: "Unknown name 'mas' at position 0" }],
        samples: [{ key: COST, points: [{ inputs: { mass: 0 }, output: 1 }, { inputs: { mass: 100000 }, output: 500 }] }],
      });
      const settings = await loaded();
      settings.edit(COST, "mas");
      await vi.advanceTimersByTimeAsync(CHECK_DELAY_MS);

      expect(http.check).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/check", "secret", { changes: [{ key: COST, value: "mas" }] });
      expect(settings.fieldErrors.value).toEqual({ [COST]: "Unknown name 'mas' at position 0" });
      expect(settings.samples.value[COST]).toHaveLength(2);

      settings.discard();
      expect(settings.samples.value).toEqual({});
    });

    it("flags a formula edit someone else changed, and resets it like any setting", async () => {
      const settings = await loaded();
      settings.edit(COST, "mass");
      http.settings.mockResolvedValue(formulaState(2, { [COST]: "mass / 2" }));
      await settings.poll();

      expect([...settings.conflictKeys.value]).toEqual([COST]);
      expect(settings.valueOf(COST)).toBe("mass");

      http.reset.mockResolvedValue(formulaState(3));
      expect(await settings.resetKey(COST)).toBe(true);
      expect(http.reset).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/reset", "secret", { expectedRevision: 2, keys: [COST] });
      expect(settings.valueOf(COST)).toBe(DEFAULT_COST);
      expect(settings.conflictKeys.value.size).toBe(0);
    });

    it("evaluates a formula on the evaluate route", async () => {
      const settings = await loaded();
      const request = { key: COST, expression: "mass", inputs: { mass: 0 }, sweep: { input: "mass", from: 0, to: 10, points: 41 } };

      expect(await settings.evaluate(request)).toEqual({ errors: [], outputs: [{ inputs: { mass: 100 }, output: 1 }] });
      expect(http.evaluate).toHaveBeenCalledWith("http://manager.test/admin/gameplay/settings/evaluate", "secret", request);
    });

    it("an evaluate refused with 400 gives its errors; a refused credential signs out; other failures give null", async () => {
      const settings = await loaded();
      http.evaluate.mockRejectedValueOnce(failure(400, { errors: [{ key: COST, message: "Expected ')' at position 4" }] }));
      expect(await settings.evaluate({ key: COST, inputs: {} })).toEqual({ errors: [{ key: COST, message: "Expected ')' at position 4" }], outputs: [] });

      http.evaluate.mockRejectedValueOnce(failure(500));
      expect(await settings.evaluate({ key: COST, inputs: {} })).toBeNull();
      expect(settings.status.value).toBe("ready");

      http.evaluate.mockRejectedValueOnce(failure(403));
      expect(await settings.evaluate({ key: COST, inputs: {} })).toBeNull();
      expect(settings.status.value).toBe("signedOut");
    });
  });

  it("stops polling when the component that used it goes away", async () => {
    const scope = effectScope();
    const settings = scope.run(() => create())!;
    await settings.load();
    settings.startPolling();

    await vi.advanceTimersByTimeAsync(POLL_MS);
    expect(http.settings).toHaveBeenCalledTimes(2);

    scope.stop();
    await vi.advanceTimersByTimeAsync(POLL_MS * 3);
    expect(http.settings).toHaveBeenCalledTimes(2);
  });
});
