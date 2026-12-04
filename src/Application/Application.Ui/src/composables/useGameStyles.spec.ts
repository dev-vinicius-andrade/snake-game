import { beforeEach, describe, expect, it, vi } from "vitest";
import { shallowRef } from "vue";
import type { SettingsSchema, SettingValue } from "./useGameSettings";
import { useGameStyles, type GameStylesHttp } from "./useGameStyles";
import type { TransferSettings } from "./useGameSettingsTransfer";

const BASE = "http://manager.test/admin/gameplay/styles";

const schema: SettingsSchema = {
  categories: ["Shots"],
  settings: [{ key: "snakeRules.shotCostMass", category: "Shots", label: "Shot cost", type: "integer", applies: "live", default: 1 }],
};

const failure = (status: number, body?: unknown) => Object.assign(new Error(`HTTP ${status}`), { status, body });

const listBody = {
  source: "owner/repo@main:game-styles",
  fetchedAt: "2026-12-03T12:00:00Z",
  stale: false,
  note: null,
  styles: [
    { id: "classic", name: { en: "Classic", pt: "Clássico" }, description: { en: "As it comes.", pt: "Como vem." }, valid: true, errors: [], sha: "s1" },
    { id: "broken", name: { en: "broken", pt: "broken" }, description: { en: "", pt: "" }, valid: false, errors: [{ key: "", message: "The file is not JSON." }], sha: "s2" },
    { nope: true },
  ],
};

const styleBody = {
  style: listBody.styles[0],
  settings: { "snakeRules.shotCostMass": 1 },
  ruleMechanics: [],
  diff: {
    revision: "5",
    settingsChanged: 1,
    settings: [{ key: "snakeRules.shotCostMass", old: 3, new: 1 }],
    rulesAdded: [],
    rulesRemoved: ["giant-slayer"],
    rulesChanged: [],
    errors: [],
    ownerOnlyKept: true,
  },
};

type Mocked = { [K in keyof GameStylesHttp]: ReturnType<typeof vi.fn> };
let http: Mocked;
let settings: TransferSettings & { accept: ReturnType<typeof vi.fn>; poll: ReturnType<typeof vi.fn> };
let downloads: Array<{ name: string; text: string }>;

const create = () =>
  useGameStyles(settings, { managerUrl: "http://manager.test/", http: http as unknown as GameStylesHttp, download: (name, text) => downloads.push({ name, text }) });

beforeEach(() => {
  downloads = [];
  settings = {
    schema: shallowRef(schema),
    values: shallowRef<Record<string, SettingValue>>({ "snakeRules.shotCostMass": 3 }),
    revision: shallowRef<string | number | null>("5"),
    credential: () => "secret",
    accept: vi.fn(),
    poll: vi.fn(async () => undefined),
  };
  http = {
    list: vi.fn(async () => listBody),
    refresh: vi.fn(async () => ({ ...listBody, styles: [listBody.styles[0]] })),
    style: vi.fn(async () => styleBody),
    apply: vi.fn(async () => ({ revision: 6, values: { "snakeRules.shotCostMass": 1 }, defaults: { "snakeRules.shotCostMass": 1 }, skipped: [], ruleMechanics: ["Rule mechanic 'giant-slayer' removed."] })),
    exportStyle: vi.fn(async () => '{\n  "format": "snake-game-style"\n}\n'),
  };
});

describe("useGameStyles list", () => {
  it("lists the styles, valid or not, dropping what is no style", async () => {
    const styles = create();
    await styles.load();

    expect(http.list).toHaveBeenCalledWith(BASE, "secret");
    expect(styles.list.value?.styles.map((style) => [style.id, style.valid])).toEqual([
      ["classic", true],
      ["broken", false],
    ]);
    expect(styles.list.value?.styles[1].errors).toEqual([{ key: "", message: "The file is not JSON." }]);
    expect(styles.list.value?.stale).toBe(false);
  });

  it("says when the list is stale", async () => {
    http.list.mockResolvedValue({ ...listBody, stale: true, note: "GitHub could not be reached." });
    const styles = create();
    await styles.load();
    expect(styles.list.value?.stale).toBe(true);
    expect(styles.list.value?.note).toBe("GitHub could not be reached.");
  });

  it("reads the folder again on refresh", async () => {
    const styles = create();
    await styles.refresh();
    expect(http.refresh).toHaveBeenCalledWith(`${BASE}/refresh`, "secret");
    expect(styles.list.value?.styles.map((style) => style.id)).toEqual(["classic"]);
  });

  it("does nothing without a credential, and signs out when it is refused", async () => {
    const styles = create();
    settings.credential = () => null;
    await styles.load();
    expect(http.list).not.toHaveBeenCalled();

    settings.credential = () => "secret";
    http.list.mockRejectedValue(failure(401));
    await styles.load();
    expect(styles.error.value).toBe("invalidKey");
  });

  it("says the manager is unavailable on any other failure", async () => {
    http.list.mockRejectedValue(failure(500));
    const styles = create();
    await styles.load();
    expect(styles.error.value).toBe("unavailable");
  });
});

describe("useGameStyles show and apply", () => {
  it("shows a style with what applying it would change", async () => {
    const view = await create().show("classic");

    expect(http.style).toHaveBeenCalledWith(`${BASE}/classic`, "secret");
    expect(view?.diff).toEqual(styleBody.diff);
    expect(view?.style.name.pt).toBe("Clássico");
  });

  it("escapes the id in its route, and says a style that is gone is unknown", async () => {
    http.style.mockRejectedValue(failure(404, { error: "unknownStyle" }));
    const styles = create();
    expect(await styles.show("a b")).toBeNull();
    expect(http.style).toHaveBeenCalledWith(`${BASE}/a%20b`, "secret");
    expect(styles.error.value).toBe("unknownStyle");
  });

  it("applies a style on the page's revision with the sha shown, and takes the settings saved", async () => {
    const applied = await create().apply("classic", "s1");

    expect(http.apply).toHaveBeenCalledWith(`${BASE}/classic/apply`, "secret", { expectedRevision: "5", sha: "s1" });
    expect(settings.accept).toHaveBeenCalledWith(expect.objectContaining({ revision: 6 }));
    expect(applied).toEqual({ ruleMechanics: ["Rule mechanic 'giant-slayer' removed."] });
  });

  it("reads the settings again when someone else saved first", async () => {
    http.apply.mockRejectedValue(failure(409, { error: "revisionChanged", revision: "7" }));
    const styles = create();
    expect(await styles.apply("classic", "s1")).toBeNull();
    expect(styles.error.value).toBe("revisionChanged");
    expect(settings.poll).toHaveBeenCalled();
    expect(settings.accept).not.toHaveBeenCalled();
  });

  it("reads the list again when the file changed since it was shown, keeping the error", async () => {
    http.apply.mockRejectedValue(failure(409, { error: "styleChanged", sha: "s9" }));
    const styles = create();
    expect(await styles.apply("classic", "s1")).toBeNull();
    expect(styles.error.value).toBe("styleChanged");
    expect(http.list).toHaveBeenCalled();
  });

  it("shows the reasons the server refuses a style", async () => {
    http.apply.mockRejectedValue(failure(400, { errors: [{ key: "snakeRules.shotCostMass", message: "Too big." }, { key: "", message: "No." }] }));
    const styles = create();
    expect(await styles.apply("classic", null)).toBeNull();
    expect(styles.error.value).toBe("invalid");
    expect(styles.messages.value).toEqual(["snakeRules.shotCostMass: Too big.", "No."]);
  });
});

describe("useGameStyles export", () => {
  it("downloads the config in force as <id>.json, exactly as the manager wrote it", async () => {
    const styles = create();
    const done = await styles.exportStyle({ id: " event-night ", nameEn: "Event night", namePt: "", descriptionEn: "Busy.", descriptionPt: "" });

    expect(done).toBe(true);
    expect(http.exportStyle).toHaveBeenCalledWith(`${BASE}/export?id=event-night&nameEn=Event+night&descriptionEn=Busy.`, "secret");
    expect(downloads).toEqual([{ name: "event-night.json", text: '{\n  "format": "snake-game-style"\n}\n' }]);
  });

  it("shows why the export is refused", async () => {
    http.exportStyle.mockRejectedValue(failure(400, { errors: [{ key: "id", message: "Bad id." }] }));
    const styles = create();
    expect(await styles.exportStyle({ id: "x", nameEn: "", namePt: "", descriptionEn: "", descriptionPt: "" })).toBe(false);
    expect(styles.messages.value).toEqual(["id: Bad id."]);
    expect(downloads).toEqual([]);
  });
});
