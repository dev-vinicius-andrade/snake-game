import type { GameplayConfig, HasRoomLists } from "@/composables/useAdminGameplay";
import { listsAllow, perkWorksInRoom, type RoomRef } from "./perkRooms";
import { botOfferOf, type BotOffer } from "./roomBots";
import { skillOfferOf, type SkillOffer } from "./roomSkills";

/** One thing the administrator made that a room can switch: a perk, a prize, a reward or a world event. */
export interface ToggleItem {
  id: string;
  name: string;
  /** Whether it is on in a room that changes nothing. */
  onByDefault: boolean;
  /** It still carries an old room list, which decides for a room that made no choice. */
  legacy: boolean;
}

export interface EventToggleItem extends ToggleItem {
  /** The storms, the boss and the vault can also be made calm or wild. */
  intensity: boolean;
  /** A custom event an administrator made (docs/CUSTOM_EVENTS.md): `name` is its own, plain text, and it is started as `custom:<id>`. */
  custom?: boolean;
  /** The Portuguese name of a custom event; left out: the English one. */
  namePt?: string;
  icon?: string;
  colour?: string;
}

/** The name of a custom event in a language, English when it has none in it. Plain text, shown as text. */
export function customEventLabel(event: Pick<EventToggleItem, "id" | "name" | "namePt">, language: string): string {
  return (language === "pt" && event.namePt ? event.namePt : event.name) || event.id;
}

/** The name the manager takes to start a custom event in a room (`POST /admin/rooms/{id}/events/{kind}`). */
export const customEventTrigger = (id: string): string => `custom:${id}`;

/** What a room can switch, with the master switches the administrator has on the Gameplay tab. */
export interface RoomToggleCatalog {
  perksEnabled: boolean;
  prizesEnabled: boolean;
  worldEventsEnabled: boolean;
  perks: ToggleItem[];
  prizes: ToggleItem[];
  rewards: ToggleItem[];
  events: EventToggleItem[];
  /** Whether the host of a private room may ask for bots, and of which difficulties (docs/BOTS.md). Left out: it may not. */
  bots?: BotOffer;
  /** How much the host of a private room may let skills count (docs/PROGRESSION.md). Left out: it may not choose, and they do not count. */
  skills?: SkillOffer;
}

/**
 * The world events a room can switch, by the names the server switches them under, in the order they are shown. `key` is where the
 * event is in the gameplay config; `trigger` is the name the manager takes to start it in a room.
 */
export const EVENT_TOGGLES = [
  { id: "lightning", key: "lightning", trigger: "lightning", intensity: true },
  { id: "meteors", key: "meteors", trigger: "meteors", intensity: true },
  { id: "turret", key: "turret", trigger: "turret", intensity: true },
  { id: "zone", key: "zone", trigger: "zone", intensity: true },
  { id: "fruit_shower", key: "fruitShower", trigger: "fruitshower", intensity: false },
  { id: "bounty", key: "bounty", trigger: "bounty", intensity: false },
  { id: "mine_field", key: "mines", trigger: "mines", intensity: false },
  { id: "sugar_rush", key: "sugarRush", trigger: "sugarrush", intensity: false },
  { id: "maze", key: "maze", trigger: "maze", intensity: false },
  { id: "vault", key: "vault", trigger: "vault", intensity: true },
] as const;

export const emptyCatalog = (): RoomToggleCatalog => ({
  perksEnabled: true,
  prizesEnabled: true,
  worldEventsEnabled: true,
  perks: [],
  prizes: [],
  rewards: [],
  events: [],
});

const hasLists = (item: HasRoomLists) => item.rooms.length > 0 || item.excludedRooms.length > 0;

/**
 * What a room can switch, from the whole config (the admin page has it). With the room, "on by default" is what the room does today with no
 * choice of its own, old room lists included, so the toggles start from what really runs there.
 */
export function catalogFromConfig(config: GameplayConfig, place: RoomRef | null): RoomToggleCatalog {
  const events = EVENT_TOGGLES.map((event): EventToggleItem => {
    const settings = config.worldEvents[event.key] as { enabled: boolean } & HasRoomLists;
    return {
      id: event.id,
      name: event.id,
      intensity: event.intensity,
      onByDefault: settings.enabled && (place === null || listsAllow(settings, place, false)),
      legacy: hasLists(settings),
    };
  });
  return {
    perksEnabled: config.perks.enabled,
    prizesEnabled: config.prize.enabled,
    worldEventsEnabled: config.worldEvents.enabled,
    perks: config.perks.perks.map((perk) => ({
      id: perk.id,
      name: perk.name || perk.id,
      onByDefault: place === null ? perk.enabled && !perk.script?.trim() : perkWorksInRoom(perk, place),
      legacy: hasLists(perk),
    })),
    prizes: config.prize.prizes.map((prize) => ({
      id: prize.id,
      name: prize.name || prize.id,
      onByDefault: prize.enabled && (place === null || listsAllow(prize, place, false)),
      legacy: hasLists(prize),
    })),
    rewards: (config.rewards ?? []).map((reward) => ({ id: reward.id, name: reward.name || reward.id, onByDefault: true, legacy: false })),
    events: [...events, ...customEventsOf(config)],
  };
}

/** The custom events a room can switch, after the built-ins: Trial ones (off until a room switches them on) and Live ones (on unless it switches them off). */
function customEventsOf(config: GameplayConfig): EventToggleItem[] {
  return (config.customEvents ?? [])
    .filter((recipe) => recipe.status === "Trial" || recipe.status === "Live")
    .map((recipe) => ({
      id: recipe.id,
      name: recipe.nameEn || recipe.id,
      intensity: false,
      onByDefault: recipe.status === "Live",
      legacy: false,
      custom: true,
      ...(recipe.namePt ? { namePt: recipe.namePt } : {}),
      icon: recipe.icon,
      colour: recipe.colour,
    }));
}

const textOf = (value: unknown): string | undefined => (typeof value === "string" && value ? value : undefined);

/** A custom event of the public list, with its own name. */
function customEventOf(entry: Record<string, unknown>): EventToggleItem {
  const id = entry.id as string;
  const item: EventToggleItem = { id, name: textOf(entry.name) ?? id, onByDefault: entry.onByDefault !== false, legacy: false, intensity: false, custom: true };
  const namePt = textOf(entry.namePt);
  const icon = textOf(entry.icon);
  const colour = textOf(entry.colour);
  if (namePt) item.namePt = namePt;
  if (icon) item.icon = icon;
  if (colour) item.colour = colour;
  return item;
}

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);

const itemsOf = (raw: unknown): ToggleItem[] =>
  (Array.isArray(raw) ? raw : []).filter(isObject).flatMap((entry) =>
    typeof entry.id === "string" && entry.id
      ? [{ id: entry.id, name: typeof entry.name === "string" && entry.name ? entry.name : entry.id, onByDefault: entry.onByDefault !== false, legacy: false }]
      : []
  );

/** Reads the public list of what a room can switch (`GET /gameplay/toggles`). Whatever it cannot use is left out. */
export function catalogFromReply(raw: unknown): RoomToggleCatalog {
  if (!isObject(raw)) return emptyCatalog();
  const events = (Array.isArray(raw.events) ? raw.events : []).filter(isObject).flatMap((entry): EventToggleItem[] => {
    if (entry.custom === true && typeof entry.id === "string" && entry.id) return [customEventOf(entry)];
    const known = EVENT_TOGGLES.find((event) => event.id === entry.id);
    return known ? [{ id: known.id, name: known.id, onByDefault: entry.onByDefault !== false, legacy: false, intensity: known.intensity }] : [];
  });
  return {
    perksEnabled: raw.perksEnabled !== false,
    prizesEnabled: raw.prizesEnabled !== false,
    worldEventsEnabled: raw.worldEventsEnabled !== false,
    perks: itemsOf(raw.perks),
    prizes: itemsOf(raw.prizes),
    rewards: itemsOf(raw.rewards),
    events,
    bots: botOfferOf(raw.bots),
    skills: skillOfferOf(raw.skills),
  };
}

export const itemsOnByDefault = (items: ToggleItem[]): number => items.filter((item) => item.onByDefault).length;
