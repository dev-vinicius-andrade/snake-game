import { describe, expect, it } from "vitest";
import { diffChanges, isStyleId, planOfDiff, styleErrorKey, styleFileName, styleName, stylesListOf, styleText, styleViewOf, type StyleDiff } from "./gameStyles";

const diff: StyleDiff = {
  revision: "5",
  settingsChanged: 1,
  settings: [{ key: "snakeRules.shotCostMass", old: 3, new: 1 }],
  rulesAdded: [],
  rulesRemoved: [],
  rulesChanged: [],
  errors: [],
  ownerOnlyKept: false,
};

describe("gameStyles", () => {
  it("reads a list answer, whatever it holds", () => {
    expect(stylesListOf(null)).toEqual({ source: "", fetchedAt: null, stale: false, note: null, styles: [] });
    const list = stylesListOf({ stale: true, note: "Old.", styles: [{ id: "a-b", name: "wrong", valid: true }, 3] });
    expect(list.stale).toBe(true);
    expect(list.styles).toEqual([{ id: "a-b", name: { en: "", pt: "" }, description: { en: "", pt: "" }, valid: true, errors: [], sha: null }]);
  });

  it("reads a style answer, the style's errors standing for the diff's when it is invalid", () => {
    expect(styleViewOf({ nope: 1 })).toBeNull();
    const view = styleViewOf({ style: { id: "bad", valid: false, errors: [{ key: "id", message: "Wrong." }] }, diff: {} });
    expect(view?.diff.errors).toEqual([{ key: "id", message: "Wrong." }]);
    expect(view?.diff.settings).toEqual([]);
  });

  it("turns the settings of a diff into the plan the Rules tab shows", () => {
    expect(planOfDiff(diff)).toEqual({ changes: [{ key: "snakeRules.shotCostMass", from: 3, to: 1 }], skipped: [], errors: [] });
  });

  it("says whether a diff changes anything, rules included", () => {
    expect(diffChanges(diff)).toBe(true);
    expect(diffChanges({ ...diff, settings: [] })).toBe(false);
    expect(diffChanges({ ...diff, settings: [], rulesRemoved: ["x-y"] })).toBe(true);
  });

  it("shows a text in the language of the page, English when there is none in it", () => {
    expect(styleText({ en: "Classic", pt: "Clássico" }, "pt")).toBe("Clássico");
    expect(styleText({ en: "Classic", pt: "" }, "pt")).toBe("Classic");
    expect(styleText({ en: "Classic", pt: "Clássico" }, "en")).toBe("Classic");
    expect(styleName({ id: "x-y", name: { en: "", pt: "" }, description: { en: "", pt: "" }, valid: true, errors: [], sha: null }, "en")).toBe("x-y");
  });

  it("checks an id as the manager does", () => {
    expect(isStyleId("big-maps-2")).toBe(true);
    expect(isStyleId("Big")).toBe(false);
    expect(isStyleId("a")).toBe(false);
    expect(isStyleId("a--b")).toBe(false);
    expect(isStyleId("export")).toBe(false);
    expect(styleFileName("big-maps")).toBe("big-maps.json");
  });

  it("names the text of each error", () => {
    expect(styleErrorKey("styleChanged")).toBe("admin.rules.styles.styleChanged");
    expect(styleErrorKey("invalidKey")).toBe("admin.invalidKey");
    expect(styleErrorKey("other")).toBe("admin.unavailable");
  });
});
