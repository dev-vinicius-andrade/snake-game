import { describe, expect, it, vi } from "vitest";
import { ADMIN_KEY_STORAGE_KEY } from "@/composables/useAdminRooms";
import { useAdminAchievements, type AdminAchievement, type AchievementsHttp, type AchievementsPayload } from "@/composables/useAdminAchievements";
import { parseBadgeCatalog } from "@/composables/useBadges";
import { parseDefinitions } from "@/composables/useProfile";
import { ACHIEVEMENT_TIERS, parseTier } from "./achievements";
import { BADGE_RARITIES, BADGE_RARITY_COLORS, badgeRarities, buildBadgeViews, rarityOf, type BadgeEntry } from "./badges";

/** The tier of an achievement, as the manager says it, is what a badge is coloured by: not how many players hold it. */

function badge(id: string, holders: number, extra: Partial<BadgeEntry> = {}): BadgeEntry {
  return { id, icon: "mdi-star", stat: "bestScore", threshold: 1, holders, unlockedAt: null, ...extra };
}

describe("the tiers", () => {
  it("go from common to unique, and a badge can be of any of them", () => {
    expect(ACHIEVEMENT_TIERS).toEqual(["common", "uncommon", "rare", "epic", "legendary", "unique"]);
    expect(BADGE_RARITIES).toEqual(ACHIEVEMENT_TIERS);
    expect(new Set(ACHIEVEMENT_TIERS.map((tier) => BADGE_RARITY_COLORS[tier])).size).toBe(ACHIEVEMENT_TIERS.length);
  });

  it.each(["mythic", "", null, undefined, 3])("take %j for no tier", (raw) => {
    expect(parseTier(raw)).toBeUndefined();
  });
});

describe("rarityOf", () => {
  it("is the tier the manager gave, however many players hold the badge", () => {
    expect(rarityOf(badge("easy", 1, { tier: "common" }), 1000)).toBe("common");
    expect(rarityOf(badge("hard", 900, { tier: "legendary" }), 1000)).toBe("legendary");
    expect(rarityOf(badge("only", 1, { tier: "unique" }), 1000)).toBe("unique");
  });

  it("falls back to the share of the holders for a manager that gives no tier, and that is never unique", () => {
    expect(rarityOf(badge("old", 2), 1000)).toBe("legendary");
    expect(rarityOf(badge("old", 900), 1000)).toBe("common");
  });

  it("is what the views and the colours next to a name use", () => {
    const catalog = { players: 1000, signedIn: false, worn: null, badges: [badge("easy", 1, { tier: "common" }), badge("only", 1, { tier: "unique", title: true })] };

    expect(buildBadgeViews(catalog).map((view) => view.rarity)).toEqual(["common", "unique"]);
    expect(badgeRarities(catalog).get("only")).toBe("unique");
  });
});

describe("what the manager says", () => {
  it("is read with the tier and whether it is a title", () => {
    const [plain, title, odd] = parseDefinitions([
      { id: "legend", icon: "a", stat: "bestScore", threshold: 5000, tier: "epic", title: false },
      { id: "score-king", icon: "b", stat: "bestScore", threshold: 2000, tier: "unique", title: true },
      { id: "odd", icon: "c", stat: "kills", threshold: 1, tier: "mythic" },
    ]);

    expect([plain.tier, plain.title]).toEqual(["epic", undefined]);
    expect([title.tier, title.title]).toEqual(["unique", true]);
    expect(odd.tier).toBeUndefined();
  });

  it("is read the same in the list of badges", () => {
    const catalog = parseBadgeCatalog({ players: 3, badges: [{ id: "score-king", icon: "b", stat: "bestScore", threshold: 2000, tier: "unique", title: true, holders: 1 }] });

    expect(catalog.badges[0]).toMatchObject({ tier: "unique", title: true, holders: 1 });
  });
});

describe("the admin editor", () => {
  const payload: AchievementsPayload = { achievements: [], stats: ["kills", "bestScore"], tiers: [...ACHIEVEMENT_TIERS], titleStats: ["bestScore"], writable: true };

  function setup(answer: AchievementsPayload = payload) {
    const http = { get: vi.fn(async () => answer), put: vi.fn(async () => undefined), delete: vi.fn(async () => undefined) };
    const storage = { getItem: (key: string) => (key === ADMIN_KEY_STORAGE_KEY ? "secret" : null), setItem: () => undefined, removeItem: () => undefined };
    return { http, admin: useAdminAchievements({ managerUrl: "http://manager.test/", http: http as unknown as AchievementsHttp, storage }) };
  }

  const entry: AdminAchievement = { id: "score-king", icon: "mdi-chess-king", stat: "bestScore", threshold: 2000, enabled: true, texts: {} };

  it("knows the tiers and the stats a title can be for", async () => {
    const { admin } = setup();

    await admin.load();

    expect(admin.tiers.value).toEqual([...ACHIEVEMENT_TIERS]);
    expect(admin.titleStats.value).toEqual(["bestScore"]);
  });

  it("knows none from a manager that has no tiers yet", async () => {
    const { admin } = setup({ achievements: [], stats: ["kills"], writable: true });

    await admin.load();

    expect(admin.tiers.value).toEqual([]);
    expect(admin.titleStats.value).toEqual([]);
  });

  it("saves the tier, and the title of a unique one", async () => {
    const { admin, http } = setup();

    await admin.save({ ...entry, tier: "unique", title: true });

    expect((http.put.mock.calls[0] as unknown[])[2]).toMatchObject({ tier: "unique", title: true });
  });

  it("saves no title for one that is not unique", async () => {
    const { admin, http } = setup();

    await admin.save({ ...entry, tier: "epic", title: true });

    expect((http.put.mock.calls[0] as unknown[])[2]).toEqual({ icon: "mdi-chess-king", stat: "bestScore", threshold: 2000, enabled: true, texts: {}, tier: "epic" });
  });
});
