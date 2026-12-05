import { vi } from "vitest";
import { EMPTY_REWARD, useAdminGameplay, type GameplayConfig, type GameplayDocument, type GameplayHttp, type GameplayPayload, type ScriptCheck } from "@/composables/useAdminGameplay";

/**
 * Data and a fake manager for the specs of the Gameplay tab (GameplayEditor, WorldEventsEditor, RewardsEditor and their parts). The fake stands in for
 * `/admin/gameplay` at the composable's `http` option, so `useAdminGameplay` runs as in the site (filling in what a config leaves out) and the specs see
 * what it sends.
 */
export const GAMEPLAY_URL = "http://manager.test/admin/gameplay";

/**
 * A config with two perks (a scripted extra shots, and a switched-off dash with a tier and an old room list), two kinds of prize, two rewards (one
 * picked by the first prize and the turret), and world events the composable completes with its defaults. It also carries the settings groups only
 * the owner sees (bots, botBrain, botCareer) and the rule mechanics, which the server keeps whatever this tab sends.
 */
export function gameplayConfig(): GameplayConfig {
  const config = {
    perks: {
      enabled: true,
      shotSpreadDegrees: 8,
      burstIntervalMilliseconds: 120,
      killFoodsCredit: 3,
      extraLifeKeepShare: 0.5,
      extraLifeProtectSeconds: 3,
      perks: [
        {
          id: "sharpshooter",
          name: "Sharpshooter",
          foodsRequired: 10,
          enabled: true,
          effects: [{ effect: "ExtraShots", amount: 1 }],
          tiers: [],
          rooms: [],
          excludedRooms: [],
          script: "function modify() { return {}; }",
        },
        {
          id: "dasher",
          name: "Dasher",
          foodsRequired: 20,
          enabled: false,
          effects: [{ effect: "Dash", amount: 1 }],
          tiers: [{ foodsRequired: 40, multiplier: 1.5 }],
          cooldownSeconds: 12,
          durationSeconds: 2,
          rooms: ["XKCD"],
          excludedRooms: [],
        },
      ],
    },
    prize: {
      enabled: true,
      prizes: [
        { id: "golden-apple", name: "Golden apple", enabled: true, spawnIntervalSeconds: 60, lifetimeSeconds: 45, value: 20, foodsCredit: 8, minPlayers: 2, rewardIds: ["lives"], color: "#ffd23f", rooms: [], excludedRooms: [] },
        { id: "silver-pear", name: "Silver pear", enabled: false, spawnIntervalSeconds: 90, lifetimeSeconds: 30, value: 10, foodsCredit: 4, minPlayers: 1, rewardIds: [], color: "#cccccc", rooms: [], excludedRooms: [] },
      ],
    },
    rewards: [
      { id: "lives", name: "Two lives", reward: { ...EMPTY_REWARD, extraLives: 2 } },
      { id: "surge", name: "Surge", reward: { ...EMPTY_REWARD, tierSurgeMin: 1, tierSurgeMax: 2, powerUpEffect: "Armor", powerUpAmount: 0.3, powerUpSeconds: 10 } },
    ],
    rooms: { emptyPrivateRoomMinutes: 10, maxPrivateRoomMinutes: 0 },
    worldEvents: { enabled: true, turret: { rewardIds: ["lives"], grantsPerk: "sharpshooter" }, maze: { prizeColor: "#00ff00" } },
    ruleMechanics: [{ id: "double-food" }],
    bots: { count: 6, names: ["Ana", "Bia"] },
    botBrain: { aggression: 0.7 },
    botCareer: { levels: 3 },
  };
  return config as unknown as GameplayConfig;
}

/** The sections the server keeps whatever a save sends, as it names them in `storedSections`. */
export const STORED_SECTIONS = ["bots", "botBrain", "botCareer", "ruleMechanics", "customEvents"];

/** What the manager answers to a load: the config, the defaults (one perk, no rewards) and the effects it knows. */
export function gameplayPayload(config: GameplayConfig = gameplayConfig()): GameplayPayload {
  const defaults = { ...gameplayConfig(), rewards: [], perks: { ...gameplayConfig().perks, perks: [gameplayConfig().perks.perks[0]] } } as GameplayConfig;
  return {
    current: { revision: "r1", config },
    defaults,
    effects: ["ExtraShots", "BoostSpeed", "Dash", "ShieldBurst", "HealPulse", "EventResistance"],
    storedSections: STORED_SECTIONS,
  };
}

/** A failed call as the composable's http makes it: the HTTP status, and what the server said. */
export const gameplayFailure = (status: number, serverMessage?: string) => Object.assign(new Error(`HTTP ${status}`), { status, serverMessage });

/** The manager's gameplay routes: load, save (answers with what was sent as revision r2) and the script check (accepted). */
export function fakeGameplayHttp(payload: GameplayPayload = gameplayPayload()) {
  return {
    get: vi.fn<[string, string], Promise<GameplayPayload>>(async () => payload),
    put: vi.fn<[string, string, GameplayConfig, string | null], Promise<GameplayDocument>>(async (_url, _key, body) => ({ revision: "r2", config: body })),
    checkScript: vi.fn<[string, string, string], Promise<ScriptCheck>>(async () => ({ ok: true, error: null })),
  } satisfies GameplayHttp;
}

/** A real `useAdminGameplay` on the fake routes, signed in with an admin key; loaded unless told. */
export async function fakeGameplay(http = fakeGameplayHttp(), load = true) {
  const gameplay = useAdminGameplay({ managerUrl: "http://manager.test", http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  if (load) await gameplay.load();
  return { gameplay, http };
}

/**
 * jsdom lays nothing out, and its Range has no client rects; CodeMirror (the perk script editor) measures text with them after each render and logs
 * an error when it cannot. Ranges answer with no rects here, which CodeMirror takes as text not shown.
 */
export function polyfillTextRanges() {
  const empty = () => Object.assign([], { item: () => null }) as unknown as DOMRectList;
  Range.prototype.getClientRects ??= empty;
  Range.prototype.getBoundingClientRect ??= () => new DOMRect(0, 0, 0, 0);
}

/** What the last save sent. */
export const lastSaved = (http: ReturnType<typeof fakeGameplayHttp>) => http.put.mock.calls[http.put.mock.calls.length - 1][2] as GameplayConfig & Record<string, unknown>;
