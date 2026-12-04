import type { DOMWrapper } from "@vue/test-utils";
import { vi } from "vitest";
import { bodyFindAll, settle } from "./mountAdmin";
import { useAdminCustomEvents, type CustomEventsHttp } from "@/composables/useAdminCustomEvents";
import type { AdminRoom } from "@/composables/useAdminRooms";
import { goldRushExample, newEffect, newRecipe, type CustomEventRecipe } from "@/game/customEventForm";

/**
 * Data and a fake manager for the specs of the Events tab (src/components/admin/events). The fake stands in for the routes of
 * `/admin/custom-events` at the composable's `http` option, so `useAdminCustomEvents` runs as in the site and the specs see what it sends.
 */
export const EVENTS_URL = "http://manager.test/admin/custom-events";

/** A Trial gold rush, a Live hailstorm whose strikes hit heads (dangerous), and an Off calm sea with no Portuguese name. */
export const goldRush = (): CustomEventRecipe => goldRushExample("gold-rush");
export const hailstorm = (): CustomEventRecipe => ({
  ...newRecipe("hailstorm"),
  status: "Live",
  nameEn: "Hailstorm",
  namePt: "Chuva de granizo",
  icon: "mdi-weather-hail",
  colour: "#aaccff",
  effects: [{ ...newEffect("Strikes"), count: 20, headsToo: true }],
});
export const calmSea = (): CustomEventRecipe => ({ ...newRecipe("calm-sea"), nameEn: "Calm sea", namePt: "", status: "Off" });

/** The list as the manager answers it: the hailstorm costs the most, the calm sea nothing. */
export const eventListing = () => [
  { event: goldRush(), cost: { objects: 4, snapshotBytes: 240, danger: 12 } },
  { event: hailstorm(), cost: { objects: 9, snapshotBytes: 465, danger: 300 } },
  { event: calmSea(), cost: { objects: 0, snapshotBytes: 60, danger: 0 } },
];

/** What the manager offers the form: a share, a switch and a plain power-up, two sounds, and at most three blocks. */
export const eventOptions = {
  sounds: ["shower", "alarm"],
  placeholders: ["{n}", "{s}", "{d}"],
  effects: [
    { effect: "Magnet", maxAmount: 1, isShare: true, isSwitch: false },
    { effect: "Invulnerable", maxAmount: 0, isShare: false, isSwitch: true },
    { effect: "BoostSpeed", maxAmount: 3, isShare: false, isSwitch: false },
  ],
  statuses: ["Off", "Trial", "Live"],
  places: ["Map", "Circle", "AroundSnake"],
  blocks: ["Strikes", "FoodRain", "AreaEffect"],
  looks: ["Lightning", "Meteor"],
  limits: { maxEffects: 3 },
};

/** A failed call as the composable's http makes it: the HTTP status and what the server answered. */
export const eventFailure = (status: number, data: unknown = null) => Object.assign(new Error(`HTTP ${status}`), { status, data });

/** The manager's custom events routes: the list (owner or not), check (no problems, its own cost), save, status, delete and start. */
export function fakeEventsHttp(options: { isOwner?: boolean; events?: unknown[] } = {}) {
  return {
    get: vi.fn<[string, string], Promise<unknown>>(async () => ({ events: options.events ?? eventListing(), isOwner: options.isOwner ?? true, options: eventOptions })),
    put: vi.fn<[string, string, unknown], Promise<unknown>>(async () => ({})),
    post: vi.fn<[string, string, unknown?], Promise<unknown>>(async (url) => (url.endsWith("/check") ? { problems: [], cost: { objects: 5, snapshotBytes: 285, danger: 20 } } : {})),
    delete: vi.fn<[string, string], Promise<void>>(async () => undefined),
  } satisfies CustomEventsHttp;
}

/** A real `useAdminCustomEvents` on the fake routes, signed in with an admin key. Loaded when `load` is true. */
export async function fakeEvents(http = fakeEventsHttp(), load = true) {
  const events = useAdminCustomEvents({ managerUrl: "http://manager.test", http, storage: { getItem: () => "admin-key", setItem: () => {}, removeItem: () => {} } });
  if (load) await events.load();
  return { events, http };
}

/** The requests the fake got at a url that ends with this, oldest first. */
export const callsTo = (fn: ReturnType<typeof vi.fn>, ending: string) => fn.mock.calls.filter(([url]) => String(url).endsWith(ending));

/**
 * Picks an option of a VSelect as a person does: a click on its field opens the menu (Vuetify 3.0 opens it on click), then a click on the option with
 * this text. `select` finds the VSelect's root (or an element inside it with its `.v-field`). The specs of the Gameplay tab use it too.
 */
export async function chooseOption(select: Pick<DOMWrapper<Element>, "get">, title: string) {
  await select.get(".v-field").trigger("click");
  await settle();
  const option = bodyFindAll(".v-overlay--active .v-list-item").find((item) => item.text() === title);
  if (!option) throw new Error(`No option "${title}" in ${bodyFindAll(".v-overlay--active .v-list-item").map((item) => item.text()).join(", ")}`);
  await option.trigger("click");
  await settle();
}

/** The Vuetify input (text field, select, switch) of the page whose label reads `label`, inside `within` (a selector) when given. */
export function fieldByLabel(label: string, within = "body"): DOMWrapper<Element> {
  const field = bodyFindAll(`${within} .v-input`).find((input) => input.find("label").exists() && input.get("label").text() === label);
  if (!field) throw new Error(`No field labelled "${label}"`);
  return field;
}

/** Two open rooms, the second with players in it. */
export const eventRooms: AdminRoom[] = [
  { id: "room-a", code: null, name: null, isPrivate: false, players: 0, maxPlayers: 20, createdAt: "2026-12-03T10:00:00Z", server: "game-1" },
  { id: "room-b", code: "XKCD", name: "Friends", isPrivate: true, players: 3, maxPlayers: 8, createdAt: "2026-12-03T11:00:00Z", server: "game-1" },
];
