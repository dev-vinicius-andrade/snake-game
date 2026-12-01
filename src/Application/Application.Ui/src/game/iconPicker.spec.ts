import { describe, expect, it } from "vitest";
import extraNames from "./extraIconNames.json";
import gameNames from "./gameIconNames.json";
import { ICON_NAME, filterIconGroups, iconGroups, isIconName } from "./iconPicker";

describe("iconGroups", () => {
  const groups = iconGroups();

  it("has one group for each set, the game icons first, each name written with its prefix", () => {
    expect(groups.map((group) => group.prefix)).toEqual(["game-icons:", "pixelarticons:", "ph:"]);
    expect(groups.map((group) => group.names.length)).toEqual([gameNames.length, extraNames.pixelarticons.length, extraNames.ph.length]);
    for (const group of groups) for (const name of group.names) expect(name.startsWith(group.prefix)).toBe(true);
  });

  it("lists the names of a set in alphabetical order", () => {
    for (const group of groups) expect(group.names).toEqual([...group.names].sort());
  });

  it("offers only names the server accepts", () => {
    for (const group of groups) for (const name of group.names) expect(isIconName(name), name).toBe(true);
  });
});

describe("filterIconGroups", () => {
  const groups = iconGroups();

  it("gives everything for an empty search", () => {
    expect(filterIconGroups(groups, "")).toEqual(groups);
    expect(filterIconGroups(groups, "   ")).toEqual(groups);
  });

  it("keeps the names that hold the search, whatever the case, in every set", () => {
    const found = filterIconGroups(groups, "TROPHY");
    expect(found.flatMap((group) => group.names)).toEqual(expect.arrayContaining(["game-icons:trophy", "pixelarticons:trophy", "ph:trophy-fill"]));
    for (const name of found.flatMap((group) => group.names)) expect(name).toContain("trophy");
  });

  it("drops a set with nothing left in it", () => {
    const found = filterIconGroups(groups, "pixelarticons:trophy");
    expect(found.map((group) => group.prefix)).toEqual(["pixelarticons:"]);
    expect(found[0].names).toContain("pixelarticons:trophy");
  });

  it("gives nothing for a search that matches nothing", () => {
    expect(filterIconGroups(groups, "zzzzzz")).toEqual([]);
  });

  it("does not change the groups it was given", () => {
    const before = JSON.stringify(groups);
    filterIconGroups(groups, "skull");
    expect(JSON.stringify(groups)).toBe(before);
  });
});

describe("isIconName", () => {
  it("accepts a name of any of the three sets and a Material Design name", () => {
    for (const name of ["game-icons:magnet", "pixelarticons:trophy", "ph:crown-fill", "mdi-skull"]) expect(isIconName(name)).toBe(true);
  });

  it("refuses anything the server would", () => {
    for (const name of ["", "trophy", "ph:", "ph:Crown", "lucide:trophy", "mdi-", "pixelarticons:a--b", "ph:crown fill", null, undefined]) expect(isIconName(name)).toBe(false);
  });

  it("is the same rule as the server's (IconNames)", () => {
    expect(ICON_NAME.source).toContain("pixelarticons:");
    expect(ICON_NAME.source).toContain("ph:");
  });
});
