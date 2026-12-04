import { vi } from "vitest";
import { useAdminAchievements, type AchievementsHttp, type AchievementsPayload, type AdminAchievement } from "@/composables/useAdminAchievements";
import { ACHIEVEMENT_TIERS } from "@/game/achievements";

/**
 * Data and a fake manager for the specs of the Achievements tab (AchievementsEditor). `fakeAchievementsHttp` stands in for the
 * `/admin/achievements` routes at the composable's `http` option.
 */
export const ACHIEVEMENTS_URL = "http://manager.test/admin/achievements";

/**
 * Three achievements: a built-in one with the site's words (first-blood), one an admin made of two conditions in one life (switched off), and a
 * unique title on a record.
 */
export function adminAchievements(): AdminAchievement[] {
  return [
    { id: "first-blood", icon: "game-icons:bloody-sword", stat: "kills", threshold: 1, enabled: true, tier: "common", texts: {} },
    {
      id: "speed-demon",
      icon: "mdi-run-fast",
      stat: "kills",
      threshold: 3,
      enabled: false,
      tier: "epic",
      scope: "oneLife",
      conditions: [
        { stat: "kills", threshold: 3 },
        { stat: "longestLife", threshold: 60 },
      ],
      texts: { en: { name: "Speed demon", description: "Three kills in a short life." }, pt: { name: "Demônio veloz", description: "Três abates numa vida curta." } },
    },
    {
      id: "top-score",
      icon: "game-icons:crown",
      stat: "bestScore",
      threshold: 1000,
      enabled: true,
      tier: "unique",
      title: true,
      texts: { en: { name: "Top score", description: "Hold the best score." } },
    },
  ];
}

/** What `GET /admin/achievements` answers: the list, the stats, the tiers, at most 3 conditions, writable. */
export function achievementsPayload(overrides: Partial<AchievementsPayload> = {}): AchievementsPayload {
  return {
    achievements: adminAchievements(),
    stats: ["games", "deaths", "kills", "foods", "bestScore", "longestLife"],
    tiers: [...ACHIEVEMENT_TIERS],
    titleStats: ["bestScore"],
    perLifeStats: ["kills", "foods", "longestLife"],
    maxConditions: 3,
    writable: true,
    ...overrides,
  };
}

/** A failed call as the composable's http makes it: the HTTP status and the manager's error code. */
export const achievementsFailure = (status: number, serverMessage?: string) => Object.assign(new Error(`HTTP ${status}`), { status, serverMessage });

/** The achievements routes: the list, save and remove. */
export function fakeAchievementsHttp(payload: AchievementsPayload = achievementsPayload()) {
  const http = {
    get: vi.fn<[string, string], Promise<AchievementsPayload>>(async () => payload),
    put: vi.fn<[string, string, unknown], Promise<void>>(async () => undefined),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
  };
  return http satisfies AchievementsHttp;
}

/** A real `useAdminAchievements` on the fake routes, signed in with an admin key. */
export function fakeAdminAchievements(http = fakeAchievementsHttp()) {
  const achievements = useAdminAchievements({ managerUrl: "http://manager.test", http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  return { achievements, http };
}
