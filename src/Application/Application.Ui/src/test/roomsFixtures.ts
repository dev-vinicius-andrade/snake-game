import { vi } from "vitest";
import { shallowRef } from "vue";
import type { GameplayConfig, useAdminGameplay } from "@/composables/useAdminGameplay";
import { useAdminRooms, type AdminHttp, type AdminRoom } from "@/composables/useAdminRooms";

/**
 * Data and a fake manager for the specs of the Rooms tab (AdminRoomsTable, RoomConfigDialog, LegacyRooms). `fakeRoomsHttp` stands in for the
 * `/admin/rooms` routes at the composable's `http` option.
 */
export const ROOMS_MANAGER_URL = "http://manager.test";
export const ROOMS_URL = `${ROOMS_MANAGER_URL}/admin/rooms`;

const minutesAgo = (minutes: number) => new Date(Date.now() - minutes * 60000).toISOString();

/**
 * Three rooms: a public one, a private one with a name, a private one with no name. Each carries fields a manager might add about bots, which
 * the page must never show (bots pass for people, docs/BOTS.md).
 */
export function adminRooms(): AdminRoom[] {
  return [
    { id: "aaaaaaaa-0000-0000-0000-000000000001", code: null, name: null, isPrivate: false, players: 7, maxPlayers: 0, createdAt: minutesAgo(30), server: "game-b" },
    { id: "bbbbbbbb-0000-0000-0000-000000000002", code: "ABC234", name: "Friends", isPrivate: true, players: 2, maxPlayers: 8, createdAt: minutesAgo(5), server: "game-a", gameplay: { lightning: "wild", "perk:magnet": "off" } },
    { id: "cccccccc-0000-0000-0000-000000000003", code: "XYZ987", name: "", isPrivate: true, players: 12, maxPlayers: 16, createdAt: minutesAgo(90), server: "game-c" },
  ].map((room, index) => ({ ...room, bots: index + 2, isBot: false, botCount: index + 2, humans: 1 }) as unknown as AdminRoom);
}

/** A failed call as the composable's http makes it: the HTTP status. */
export const roomsFailure = (status: number) => Object.assign(new Error(`HTTP ${status}`), { status });

/** The admin rooms routes: the list, delete, gameplay, and starting an event. */
export function fakeRoomsHttp(rooms: AdminRoom[] = adminRooms()) {
  const http = {
    get: vi.fn<[string, string], Promise<AdminRoom[]>>(async () => rooms),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
    put: vi.fn<[string, string, unknown], Promise<void>>(async () => undefined),
    post: vi.fn<[string, string], Promise<void>>(async () => undefined),
  };
  return http satisfies AdminHttp;
}

/** A real `useAdminRooms` on the fake routes, signed in with an admin key. */
export async function fakeAdminRooms(http = fakeRoomsHttp()) {
  const admin = useAdminRooms({ managerUrl: ROOMS_MANAGER_URL, http, storage: null });
  await admin.signIn("admin-key");
  return { admin, http };
}

/** A gameplay config with just what a room's configuration reads: a perk, a prize, a reward, the world events, and a Trial and a Live custom event. */
export function roomGameplayConfig(): GameplayConfig {
  const events = Object.fromEntries(
    ["lightning", "meteors", "turret", "zone", "fruitShower", "bounty", "mines", "sugarRush", "maze", "vault"].map((key) => [key, { enabled: true, rooms: [], excludedRooms: [] }])
  );
  return {
    perks: { enabled: true, perks: [{ id: "magnet", name: "Magnet", enabled: true, rooms: [], excludedRooms: [], effects: [{ effect: "Magnet", amount: 1 }] }] },
    prize: { enabled: true, prizes: [{ id: "gold", name: "Gold", enabled: true, rooms: [], excludedRooms: [] }] },
    rewards: [{ id: "life", name: "Extra life", reward: {} }],
    worldEvents: { enabled: true, ...events },
    customEvents: [
      { id: "gold-rush", nameEn: "Gold rush", namePt: "Corrida do ouro", status: "Trial" },
      { id: "storm", nameEn: "Storm", status: "Live" },
      { id: "draft", nameEn: "Draft", status: "Off" },
    ],
  } as unknown as GameplayConfig;
}

/** What the room dialog reads of the gameplay editor: its draft. */
export const fakeGameplay = (config: GameplayConfig | null = roomGameplayConfig()) => ({ draft: shallowRef(config) }) as unknown as ReturnType<typeof useAdminGameplay>;
