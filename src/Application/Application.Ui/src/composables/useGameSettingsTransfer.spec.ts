import { beforeEach, describe, expect, it, vi } from "vitest";
import { shallowRef } from "vue";
import type { SettingsSchema, SettingsState, SettingValue } from "./useGameSettings";
import { useGameSettingsTransfer, type GameSettingsTransferHttp, type TransferSettings } from "./useGameSettingsTransfer";

const BASE = "http://manager.test/admin/gameplay";

const schema: SettingsSchema = {
  categories: ["Shots"],
  settings: [
    { key: "snakeRules.shotRange", category: "Shots", label: "Shot range", type: "number", applies: "live", default: 400 },
    { key: "snakeRules.shotCostMass", category: "Shots", label: "Shot cost", type: "integer", applies: "live", default: 1 },
  ],
};

const failure = (status: number, body?: unknown) => Object.assign(new Error(`HTTP ${status}`), { status, body });

type Mocked = { [K in keyof GameSettingsTransferHttp]: ReturnType<typeof vi.fn> };
let http: Mocked;
let settings: TransferSettings & { accept: ReturnType<typeof vi.fn>; poll: ReturnType<typeof vi.fn> };
let downloads: Array<{ name: string; text: string }>;

const saved = (revision: number, values: Record<string, SettingValue>): SettingsState => ({ revision, values, defaults: { "snakeRules.shotRange": 400, "snakeRules.shotCostMass": 1 } });

const create = () =>
  useGameSettingsTransfer(settings, {
    managerUrl: "http://manager.test/",
    http: http as unknown as GameSettingsTransferHttp,
    download: (name, text) => downloads.push({ name, text }),
    now: () => new Date(2026, 11, 3),
  });

beforeEach(() => {
  downloads = [];
  settings = {
    schema: shallowRef(schema),
    values: shallowRef<Record<string, SettingValue>>({ "snakeRules.shotRange": 400, "snakeRules.shotCostMass": 1 }),
    revision: shallowRef<string | number | null>("5"),
    credential: () => "secret",
    accept: vi.fn(),
    poll: vi.fn(async () => undefined),
  };
  http = {
    presets: vi.fn(async () => ({
      stored: true,
      note: null,
      presets: [
        { name: "Calm", createdBy: "admin", createdAt: "2026-12-01T10:00:00Z", settings: 2 },
        { name: "Wild", createdBy: "owner", createdAt: "2026-12-02T10:00:00Z", settings: 3 },
      ],
    })),
    preset: vi.fn(async () => ({ name: "Wild", values: { "snakeRules.shotRange": 600, "snakeRules.shotCostMass": 1, "gone.key": 2 } })),
    savePreset: vi.fn(async () => ({ preset: { name: "Mine", createdBy: "admin", createdAt: "2026-12-03T10:00:00Z", settings: 2 } })),
    deletePreset: vi.fn(async () => undefined),
    applyPreset: vi.fn(async () => ({ ...saved(6, { "snakeRules.shotRange": 600, "snakeRules.shotCostMass": 1 }), skipped: [{ key: "gone.key", message: "Unknown setting." }] })),
    exportSettings: vi.fn(async () => ({ format: "snake-game-settings", version: 1, revision: "5", exportedAt: "2026-12-03T10:00:00Z", values: { "snakeRules.shotRange": 400 } })),
    importSettings: vi.fn(async () => ({ ...saved(6, { "snakeRules.shotRange": 450, "snakeRules.shotCostMass": 1 }), skipped: [{ key: "old.key", message: "Unknown setting." }] })),
    check: vi.fn(async () => ({ errors: [] })),
  };
});

describe("useGameSettingsTransfer presets", () => {
  it("lists the presets, newest first", async () => {
    const transfer = create();
    await transfer.loadPresets();
    expect(http.presets).toHaveBeenCalledWith(`${BASE}/presets`, "secret");
    expect(transfer.presets.value.map((preset) => preset.name)).toEqual(["Wild", "Calm"]);
    expect(transfer.stored.value).toBe(true);
  });

  it("says when presets are not kept", async () => {
    http.presets.mockResolvedValue({ stored: false, note: "No table.", presets: [] });
    const transfer = create();
    await transfer.loadPresets();
    expect(transfer.stored.value).toBe(false);
    expect(transfer.note.value).toBe("No table.");
  });

  it("plans a preset from its values and the server's check, then applies it on the revision the page has", async () => {
    const transfer = create();
    const plan = await transfer.planPreset("Wild");

    expect(http.preset).toHaveBeenCalledWith(`${BASE}/presets/Wild`, "secret");
    expect(http.check).toHaveBeenCalledWith(`${BASE}/settings/check`, "secret", { changes: [{ key: "snakeRules.shotRange", value: 600 }] });
    expect(plan).toEqual({ changes: [{ key: "snakeRules.shotRange", from: 400, to: 600 }], skipped: ["gone.key"], errors: [] });
    expect(http.applyPreset).not.toHaveBeenCalled();

    const applied = await transfer.applyPreset("Wild");
    expect(http.applyPreset).toHaveBeenCalledWith(`${BASE}/presets/Wild/apply`, "secret", { expectedRevision: "5" });
    expect(settings.accept).toHaveBeenCalledWith(expect.objectContaining({ revision: 6 }));
    expect(applied).toEqual({ skipped: ["gone.key"] });
  });

  it("shows the errors the server's check finds in a preset", async () => {
    http.check.mockRejectedValue(failure(400, { errors: [{ key: "snakeRules.shotRange", message: "Too big." }] }));
    const plan = await create().planPreset("Wild");
    expect(plan?.errors).toEqual([{ key: "snakeRules.shotRange", message: "Too big." }]);
  });

  it("escapes a preset name in its route", async () => {
    await create().planPreset("Calm night");
    expect(http.preset).toHaveBeenCalledWith(`${BASE}/presets/Calm%20night`, "secret");
  });

  it("reads the settings again when someone else saved first", async () => {
    http.applyPreset.mockRejectedValue(failure(409, { error: "revisionChanged", revision: "7" }));
    const transfer = create();
    expect(await transfer.applyPreset("Wild")).toBeNull();
    expect(transfer.error.value).toBe("revisionChanged");
    expect(settings.poll).toHaveBeenCalled();
  });

  it("saves the current values as a preset, and asks to replace one of that name", async () => {
    http.savePreset.mockRejectedValueOnce(failure(409, { error: "presetExists", message: "There is one." }));
    const transfer = create();
    expect(await transfer.savePreset("Mine", false)).toBe("exists");
    expect(await transfer.savePreset("Mine", true)).toBe("saved");
    expect(http.savePreset).toHaveBeenLastCalledWith(`${BASE}/presets`, "secret", { name: "Mine", replace: true });
    expect(http.presets).toHaveBeenCalled();
  });

  it("shows why a name is refused, and that presets are not kept", async () => {
    http.savePreset.mockRejectedValueOnce(failure(400, { errors: [{ key: "name", message: "Bad name." }] }));
    const transfer = create();
    expect(await transfer.savePreset("?", false)).toBe("invalid");
    expect(transfer.messages.value).toEqual(["Bad name."]);

    http.savePreset.mockRejectedValueOnce(failure(503, { error: "presetsNotKept", message: "No table." }));
    expect(await transfer.savePreset("Mine", false)).toBe("failed");
    expect(transfer.error.value).toBe("presetsNotKept");
  });

  it("deletes a preset and lists them again", async () => {
    const transfer = create();
    expect(await transfer.deletePreset("Calm")).toBe(true);
    expect(http.deletePreset).toHaveBeenCalledWith(`${BASE}/presets/Calm`, "secret");
    expect(http.presets).toHaveBeenCalled();
  });

  it("signs out when the credential is refused", async () => {
    http.presets.mockRejectedValue(failure(403));
    const transfer = create();
    await transfer.loadPresets();
    expect(transfer.error.value).toBe("invalidKey");
  });

  it("notes ownerOnly when a 403 says so", async () => {
    http.presets.mockRejectedValue(failure(403, { error: "ownerOnly" }));
    const transfer = create();
    await transfer.loadPresets();
    expect(transfer.error.value).toBe("ownerOnly");
  });
});

describe("useGameSettingsTransfer export and import", () => {
  it("downloads the export as a dated JSON file", async () => {
    expect(await create().exportSettings()).toBe(true);
    expect(http.exportSettings).toHaveBeenCalledWith(`${BASE}/export`, "secret");
    expect(downloads).toHaveLength(1);
    expect(downloads[0].name).toBe("game-settings-2026-12-03.json");
    expect(JSON.parse(downloads[0].text).values).toEqual({ "snakeRules.shotRange": 400 });
  });

  it("plans a file, showing the keys it skips, then imports it on the page's revision", async () => {
    const transfer = create();
    const file = { format: "snake-game-settings", version: 1, revision: "2", values: { "snakeRules.shotRange": 450, "old.key": 3 } };
    const plan = await transfer.planImport(JSON.stringify(file));

    expect(plan).toEqual({ changes: [{ key: "snakeRules.shotRange", from: 400, to: 450 }], skipped: ["old.key"], errors: [] });
    expect(http.importSettings).not.toHaveBeenCalled();

    const imported = await transfer.applyImport();
    expect(http.importSettings).toHaveBeenCalledWith(`${BASE}/import`, "secret", { ...file, expectedRevision: "5" });
    expect(settings.accept).toHaveBeenCalledWith(expect.objectContaining({ revision: 6 }));
    expect(imported).toEqual({ skipped: ["old.key"] });
  });

  it("says what is wrong with a file before asking the server", async () => {
    const transfer = create();
    expect(await transfer.planImport("not json")).toEqual({ error: "notJson" });
    expect(await transfer.planImport(JSON.stringify({ version: 3, values: {} }))).toEqual({ error: "version" });
    expect(http.check).not.toHaveBeenCalled();
    expect(await transfer.applyImport()).toBeNull();
  });

  it("shows the errors of a refused import", async () => {
    http.importSettings.mockRejectedValue(failure(400, { errors: [{ key: "snakeRules.shotRange", message: "Too big." }], skipped: [] }));
    const transfer = create();
    await transfer.planImport(JSON.stringify({ version: 1, values: { "snakeRules.shotRange": 9999 } }));
    expect(await transfer.applyImport()).toBeNull();
    expect(transfer.error.value).toBe("invalid");
    expect(transfer.messages.value).toEqual(["snakeRules.shotRange: Too big."]);
  });
});
