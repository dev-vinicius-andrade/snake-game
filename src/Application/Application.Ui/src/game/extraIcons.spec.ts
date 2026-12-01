import { readFileSync } from "node:fs";
import { describe, expect, it } from "vitest";
import extraNames from "./extraIconNames.json";
import extra from "./extraIcons.json";
import gameNames from "./gameIconNames.json";
import { EXTRA_ICON_SETS, extraIconSource, iconSource } from "./gameIcons";

const SETS = ["pixelarticons", "ph"] as const;

describe("the Pixelarticons and Phosphor icons the game ships", () => {
  it("are listed once each, and the lists have no other set", () => {
    expect(Object.keys(extraNames).sort()).toEqual([...SETS].sort());
    for (const set of SETS) expect(new Set(extraNames[set]).size).toBe(extraNames[set].length);
  });

  it("are all drawn: the generated file has a body for every name on the list, and nothing else", () => {
    for (const set of SETS) {
      expect(Object.keys(extra[set].icons).sort()).toEqual([...extraNames[set]].sort());
      for (const body of Object.values(extra[set].icons)) expect(body).toContain("<");
    }
  });

  it("are about sixty of each", () => {
    for (const set of SETS) {
      expect(extraNames[set].length).toBeGreaterThanOrEqual(55);
      expect(extraNames[set].length).toBeLessThanOrEqual(70);
    }
  });

  it("are drawn on their own grid: Pixelarticons on 24, Phosphor on 256, square", () => {
    expect([extra.pixelarticons.width, extra.pixelarticons.height]).toEqual([24, 24]);
    expect([extra.ph.width, extra.ph.height]).toEqual([256, 256]);
  });

  it("take the colour of the text around them: every body paints with currentColor, and with nothing else", () => {
    for (const set of SETS)
      for (const [name, body] of Object.entries(extra[set].icons)) {
        expect(body, `${set}:${name}`).toContain("currentColor");
        expect(body, `${set}:${name}`).not.toMatch(/(fill|stroke)="(?!currentColor|none)/);
      }
  });

  it("have bodies with nothing in them that could run: no scripts, no handlers", () => {
    for (const set of SETS) for (const body of Object.values(extra[set].icons)) expect(body).not.toMatch(/<script|on\w+=|javascript:/i);
  });

  it("are names the server stores: small letters, digits, single dashes, at most 40 characters with the prefix (IconNames, PerkRules)", () => {
    for (const set of SETS)
      for (const name of extraNames[set]) {
        expect(name).toMatch(/^[a-z0-9]+(-[a-z0-9]+)*$/);
        expect(`${set}:${name}`.length).toBeLessThanOrEqual(40);
      }
  });

  it("keep the manager's list for its icons tool in step: run `npm run icons` when this fails", () => {
    const shipped = JSON.parse(readFileSync(new URL("../../../Application.Manager.Api/Mcp/ShippedIcons.json", import.meta.url), "utf8")) as Record<string, string[]>;
    expect(shipped).toEqual({
      "game-icons": [...gameNames].sort(),
      pixelarticons: [...extraNames.pixelarticons].sort(),
      ph: [...extraNames.ph].sort(),
    });
  });
});

describe("EXTRA_ICON_SETS", () => {
  it("names the two sets with their prefix and size", () => {
    expect(EXTRA_ICON_SETS.map((set) => [set.prefix, set.size, set.crisp])).toEqual([
      ["pixelarticons:", 24, true],
      ["ph:", 256, false],
    ]);
  });
});

describe("extraIconSource", () => {
  it("gives the body, the size of the grid and whether to keep edges crisp for an icon that ships", () => {
    expect(extraIconSource("pixelarticons:trophy")).toEqual({ kind: "extra", body: extra.pixelarticons.icons.trophy, size: 24, crisp: true });
    expect(extraIconSource("ph:crown-fill")).toEqual({ kind: "extra", body: extra.ph.icons["crown-fill"], size: 256, crisp: false });
  });

  it("gives nothing for a name we do not ship, a set we do not know, or something that is not a name", () => {
    expect(extraIconSource("pixelarticons:not-an-icon")).toBeNull();
    expect(extraIconSource("ph:trophy")).toBeNull();
    expect(extraIconSource("lucide:trophy")).toBeNull();
    expect(extraIconSource("pixelarticons:")).toBeNull();
    expect(extraIconSource("pixelarticons:constructor")).toBeNull();
    expect(extraIconSource("ph:__proto__")).toBeNull();
    expect(extraIconSource("")).toBeNull();
    expect(extraIconSource(null)).toBeNull();
    expect(extraIconSource(undefined)).toBeNull();
  });
});

describe("iconSource with the new sets", () => {
  it("says to draw a Pixelarticons or Phosphor icon from its body", () => {
    expect(iconSource("pixelarticons:skull")).toEqual({ kind: "extra", body: extra.pixelarticons.icons.skull, size: 24, crisp: true });
    expect(iconSource("ph:skull-fill")).toEqual({ kind: "extra", body: extra.ph.icons["skull-fill"], size: 256, crisp: false });
  });

  it("falls back to the same star for a name in a known set that we do not ship", () => {
    expect(iconSource("pixelarticons:not-an-icon")).toEqual({ kind: "mdi", name: "mdi-star-four-points" });
    expect(iconSource("ph:not-an-icon")).toEqual({ kind: "mdi", name: "mdi-star-four-points" });
  });

  it("still draws game icons and Material Design icons as before", () => {
    expect(iconSource("game-icons:magnet").kind).toBe("game");
    expect(iconSource("mdi-skull")).toEqual({ kind: "mdi", name: "mdi-skull" });
  });
});
