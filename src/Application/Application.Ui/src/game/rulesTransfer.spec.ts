import { describe, expect, it } from "vitest";
import en from "@/locales/messages/en";
import pt from "@/locales/messages/pt";
import { exportFileName, planOf, planValue, presetDetail, presetsOf, readExport, transferErrorKey } from "./rulesTransfer";

const settings = [{ key: "snakeRules.shotRange" }, { key: "massDamage.bodyShare" }, { key: "snakeRules.lengthFormula" }];
const current = { "snakeRules.shotRange": 400, "massDamage.bodyShare": 0.08, "snakeRules.lengthFormula": "mass / 2" };

describe("planOf", () => {
  it("lists what changes, from the value in force, and leaves equal values out", () => {
    const plan = planOf({ "snakeRules.shotRange": 500, "massDamage.bodyShare": 0.08 }, settings, current);
    expect(plan.changes).toEqual([{ key: "snakeRules.shotRange", from: 400, to: 500 }]);
    expect(plan.skipped).toEqual([]);
    expect(plan.errors).toEqual([]);
  });

  it("skips keys that are no setting here and matches the others in any case, as the server does", () => {
    const plan = planOf({ "SNAKERULES.SHOTRANGE": 450, "old.gone": 1, "bots.count": 3 }, settings, current);
    expect(plan.changes).toEqual([{ key: "snakeRules.shotRange", from: 400, to: 450 }]);
    expect(plan.skipped).toEqual(["old.gone", "bots.count"]);
  });

  it("compares a formula's text", () => {
    expect(planOf({ "snakeRules.lengthFormula": "mass / 2" }, settings, current).changes).toEqual([]);
    expect(planOf({ "snakeRules.lengthFormula": "mass / 3" }, settings, current).changes).toHaveLength(1);
  });
});

describe("readExport", () => {
  it("reads an export the manager made", () => {
    const read = readExport(JSON.stringify({ format: "snake-game-settings", version: 1, revision: "7", values: { a: 1 } }));
    expect(read).toEqual({ document: { format: "snake-game-settings", version: 1, revision: "7", values: { a: 1 } }, values: { a: 1 } });
  });

  it("says what is wrong with a file that is not one", () => {
    expect(readExport("{ not json")).toEqual({ error: "notJson" });
    expect(readExport("[]")).toEqual({ error: "notExport" });
    expect(readExport(JSON.stringify({ version: 1 }))).toEqual({ error: "notExport" });
    expect(readExport(JSON.stringify({ format: "other", version: 1, values: {} }))).toEqual({ error: "notExport" });
    expect(readExport(JSON.stringify({ version: 2, values: {} }))).toEqual({ error: "version" });
  });
});

describe("presets", () => {
  it("lists the presets of the answer newest first, with who saved them, when and how many settings", () => {
    const presets = presetsOf({
      stored: true,
      presets: [
        { name: "Calm", createdBy: "admin", createdAt: "2026-12-01T10:00:00Z", settings: 12 },
        { name: "Wild", createdBy: "owner", createdAt: "2026-12-02T10:00:00Z", settings: 40 },
        { nope: true },
      ],
    });
    expect(presets.map((preset) => preset.name)).toEqual(["Wild", "Calm"]);
    expect(presetDetail(presets[0], (iso) => iso.slice(0, 10))).toEqual({ by: "owner", date: "2026-12-02", count: 40 });
    expect(presetsOf({ stored: false, presets: [] })).toEqual([]);
    expect(presetsOf(null)).toEqual([]);
  });
});

describe("texts", () => {
  it("say why a call failed, with the admin page's texts for a refused key or an unreachable server", () => {
    expect(transferErrorKey("revisionChanged")).toBe("admin.rules.transfer.revisionChanged");
    expect(transferErrorKey("presetsNotKept")).toBe("admin.rules.transfer.presetsNotKept");
    expect(transferErrorKey("invalidKey")).toBe("admin.invalidKey");
    expect(transferErrorKey("unavailable")).toBe("admin.unavailable");
    expect(transferErrorKey("ownerOnly")).toBe("admin.rules.transfer.ownerOnly");
    expect(transferErrorKey("other")).toBe("admin.unavailable");
  });

  it("exist in English and Portuguese alike", () => {
    expect(Object.keys(pt.admin.rules.transfer)).toEqual(Object.keys(en.admin.rules.transfer));
    for (const error of ["revisionChanged", "presetsNotKept", "unknownPreset", "invalid", "notJson", "notExport", "version"]) {
      expect(Object.keys(en.admin.rules.transfer)).toContain(error);
    }
  });
});

describe("files", () => {
  it("names an export by the local date", () => {
    expect(exportFileName(new Date(2026, 11, 3, 15, 0))).toBe("game-settings-2026-12-03.json");
  });

  it("shows plan values plainly", () => {
    expect(planValue(undefined)).toBe("—");
    expect(planValue("mass / 2")).toBe("mass / 2");
    expect(planValue(0.5)).toBe("0.5");
    expect(planValue(true)).toBe("true");
  });
});
