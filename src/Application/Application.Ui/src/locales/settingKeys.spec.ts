import { readdirSync, readFileSync, statSync } from "node:fs";
import { join, relative } from "node:path";
import { describe, expect, it } from "vitest";
import en from "./messages/en";
import pt from "./messages/pt";
import settingKeys from "./settingKeys.json";

/**
 * settingKeys.json is the schema's every setting with its English label and description, kept equal to the server by a .NET test
 * (SettingKeysFileTests: UPDATE_SETTING_KEYS=1 rewrites it). Both locales must name and describe each setting that is not owner only, and
 * nothing else. The owner-only ones (the bots) must have no text here at all: the locale files are in the bundle every player downloads, and
 * bots pass for people everywhere a browser looks. Their texts come from the manager, with the schema it sends to the owner alone.
 */
type Texts = Record<string, Record<string, string>>;

const keysOf = (texts: Texts): string[] =>
  Object.entries(texts).flatMap(([group, names]) => Object.keys(names).map((name) => `${group}.${name}`));

const textOf = (texts: Texts, key: string): string | undefined => {
  const dot = key.indexOf(".");
  return texts[key.slice(0, dot)]?.[key.slice(dot + 1)];
};

const shown = settingKeys.filter((setting) => !setting.ownerOnly);
const shownKeys = shown.map((setting) => setting.key);
const ownerOnly = settingKeys.filter((setting) => setting.ownerOnly);
const ownerOnlyGroups = [...new Set(ownerOnly.map((setting) => setting.group))];

describe.each([
  ["English", en],
  ["Portuguese", pt],
])("%s rule texts", (_name, messages) => {
  const labels = messages.admin.rules.labels as Texts;
  const descriptions = messages.admin.rules.descriptions as Texts;

  it("label every setting of the schema that is not owner only", () => {
    expect(shownKeys.filter((key) => !textOf(labels, key)?.trim())).toEqual([]);
  });

  it("describe every such setting that the server describes", () => {
    const described = shown.filter((setting) => setting.description).map((setting) => setting.key);
    expect(described.filter((key) => !textOf(descriptions, key)?.trim())).toEqual([]);
  });

  it("have no text for a setting that no longer exists, nor for an owner-only one", () => {
    expect(keysOf(labels).filter((key) => !shownKeys.includes(key))).toEqual([]);
    expect(keysOf(descriptions).filter((key) => !shownKeys.includes(key))).toEqual([]);
  });

  it("name no owner-only group, nor hold an owner-only setting's text anywhere", () => {
    expect(ownerOnly.length).toBeGreaterThan(0);
    const all = JSON.stringify(messages);
    for (const group of ownerOnlyGroups) expect(Object.keys(labels)).not.toContain(group);
    const found = ownerOnly.flatMap((setting) => [setting.label, setting.description]).filter((text) => text.length > 20 && all.includes(JSON.stringify(text)));
    expect(found).toEqual([]);
  });
});

describe("English rule texts", () => {
  it("are the server's own label and description, so English has one source", () => {
    const labels = en.admin.rules.labels as Texts;
    const descriptions = en.admin.rules.descriptions as Texts;
    for (const setting of shown) {
      expect(textOf(labels, setting.key), setting.key).toBe(setting.label);
      if (setting.description) expect(textOf(descriptions, setting.key), setting.key).toBe(setting.description);
    }
  });
});

describe("settingKeys.json", () => {
  /** Every source file of the site but the specs: none may import the file, or the owner-only texts it lists would ship to every browser. */
  function sources(directory: string): string[] {
    return readdirSync(directory).flatMap((name) => {
      const path = join(directory, name);
      if (statSync(path).isDirectory()) return sources(path);
      return /\.(ts|tsx|js|mjs|vue)$/.test(name) && !/\.spec\.ts$/.test(name) ? [path] : [];
    });
  }

  it("is read by specs only, never by the site's code", () => {
    const root = join(__dirname, "..");
    const importers = sources(root).filter((path) => readFileSync(path, "utf8").includes("settingKeys.json"));
    expect(importers.map((path) => relative(root, path))).toEqual([]);
  });
});
