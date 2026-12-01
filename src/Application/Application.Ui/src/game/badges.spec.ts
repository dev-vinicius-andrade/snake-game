import { describe, expect, it } from "vitest";
import { BADGE_RARITIES, BADGE_RARITY_COLORS, badgeRarities, badgeRarity, badgeShare, buildBadgeViews, byTier, heldCount, type BadgeEntry } from "./badges";

function badge(id: string, holders: number, unlockedAt: string | null = null): BadgeEntry {
  return { id, icon: `game-icons:${id}`, stat: "games", threshold: 1, holders, unlockedAt };
}

describe("badgeShare", () => {
  it("is the share of the players that hold the badge, in percent", () => {
    expect(badgeShare(25, 100)).toBe(25);
    expect(badgeShare(1, 3)).toBe(33.3);
    expect(badgeShare(0, 40)).toBe(0);
  });

  it("is never more than all of the players", () => {
    expect(badgeShare(12, 10)).toBe(100);
  });

  it("is never shown as nobody when somebody holds it", () => {
    expect(badgeShare(1, 5000)).toBe(0.1);
  });

  it.each([
    [3, 0],
    [3, -1],
    [Number.NaN, 10],
    [-1, 10],
  ])("is not known for %d holders of %d players", (holders, players) => {
    expect(badgeShare(holders, players)).toBeNull();
  });
});

describe("buildBadgeViews", () => {
  const catalog = { players: 10, signedIn: true, worn: "crown", badges: [badge("snake", 8, "2026-11-01T10:00:00Z"), badge("crown", 1, "2026-11-02T10:00:00Z"), badge("skull", 0)] };

  it("keeps the order of the game and says which are held, which is worn and how rare each is", () => {
    expect(buildBadgeViews(catalog).map((view) => [view.id, view.held, view.worn, view.share])).toEqual([
      ["snake", true, false, 80],
      ["crown", true, true, 10],
      ["skull", false, false, 0],
    ]);
  });

  it("holds nothing for a guest, whatever the answer says", () => {
    const views = buildBadgeViews({ ...catalog, signedIn: false });

    expect(views.every((view) => !view.held && !view.worn)).toBe(true);
  });

  it("wears nothing that is not held", () => {
    expect(buildBadgeViews({ ...catalog, worn: "skull" }).some((view) => view.worn)).toBe(false);
  });

  it("counts the held ones", () => {
    expect(heldCount(buildBadgeViews(catalog))).toBe(2);
  });
});

describe("byTier", () => {
  const tiered = (id: string, tier: BadgeEntry["tier"]): BadgeEntry => ({ ...badge(id, 0), tier });
  const catalog = {
    players: 10,
    signedIn: false,
    worn: null,
    badges: [tiered("a", "rare"), tiered("b", "common"), tiered("c", "unique"), tiered("d", "legendary"), tiered("e", "common"), tiered("f", "epic"), tiered("g", "uncommon"), tiered("h", "epic")],
  };

  it("goes from the easiest tier to the unique ones, keeping the order of the game inside a tier", () => {
    expect(byTier(buildBadgeViews(catalog)).map((view) => view.id)).toEqual(["b", "e", "g", "a", "f", "h", "d", "c"]);
  });

  it("leaves the list it was given as it was", () => {
    const views = buildBadgeViews(catalog);
    byTier(views);
    expect(views.map((view) => view.id)).toEqual(["a", "b", "c", "d", "e", "f", "g", "h"]);
  });
});

describe("badgeRarity", () => {
  it.each([
    [100, "common"],
    [40.1, "common"],
    [40, "uncommon"],
    [15.1, "uncommon"],
    [15, "rare"],
    [5.1, "rare"],
    [5, "epic"],
    [1.1, "epic"],
    [1, "legendary"],
    [0.1, "legendary"],
    [0, "legendary"],
  ])("a badge %s%% of the players hold is %s", (share, rarity) => {
    expect(badgeRarity(share)).toBe(rarity);
  });

  it("is common when the share is not known", () => {
    expect(badgeRarity(null)).toBe("common");
  });

  it("has a colour for each rarity, each its own", () => {
    const colors = BADGE_RARITIES.map((rarity) => BADGE_RARITY_COLORS[rarity]);

    expect(new Set(colors).size).toBe(BADGE_RARITIES.length);
  });
});

describe("badgeRarities", () => {
  it("says how rare each badge of the list is, by its id", () => {
    const rarities = badgeRarities({
      players: 200,
      signedIn: false,
      worn: null,
      badges: [
        { id: "first-steps", icon: "a", stat: "games", threshold: 1, holders: 150, unlockedAt: null },
        { id: "champion", icon: "b", stat: "bestScore", threshold: 1000, holders: 2, unlockedAt: null },
      ],
    });

    expect(rarities.get("first-steps")).toBe("common");
    expect(rarities.get("champion")).toBe("legendary");
  });
});
