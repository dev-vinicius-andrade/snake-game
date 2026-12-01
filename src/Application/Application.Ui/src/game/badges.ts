/** Pure helpers for the list of every badge (docs/ACHIEVEMENTS.md, Badges). */

import { ACHIEVEMENT_TIERS, type AchievementDefinition, type AchievementTier } from "./achievements";

/** A badge as the manager lists it: an achievement, how many players hold it, and when the caller unlocked it. */
export interface BadgeEntry extends AchievementDefinition {
  holders: number;
  /** ISO date; null when the caller does not hold it. */
  unlockedAt: string | null;
}

/** The answer of `GET /badges`. */
export interface BadgeCatalog {
  /** How many players there are: what `holders` is a share of. */
  players: number;
  /** False for a guest: nothing is held then. */
  signedIn: boolean;
  /** The id of the badge the caller wears next to its name; null when it has none. */
  worn: string | null;
  badges: BadgeEntry[];
}

/**
 * How rare a badge is: the tier of its achievement, from the easy ones to the hardest, and above them the unique ones that a single
 * player holds. The manager says it (it is set by design, by how hard the achievement is, not by how many players hold it).
 */
export const BADGE_RARITIES = ACHIEVEMENT_TIERS;
export type BadgeRarity = AchievementTier;

/** The colour a badge of each rarity is shown in, wherever it shows: grey, green, blue, purple, gold, and red for a unique one. */
export const BADGE_RARITY_COLORS: Record<BadgeRarity, string> = {
  common: "#b8c2cc",
  uncommon: "#5fd67a",
  rare: "#5aa9ff",
  epic: "#c084fc",
  legendary: "#ffc940",
  unique: "#ff5d73",
};

/**
 * For a manager that does not say the tier of its achievements yet: the largest share of the players (in percent) that may hold a
 * badge of each rarity; above the last it is common. Never unique: only the manager knows that.
 */
const RARITY_UP_TO: ReadonlyArray<[BadgeRarity, number]> = [
  ["legendary", 1],
  ["epic", 5],
  ["rare", 15],
  ["uncommon", 40],
];

export interface BadgeView extends BadgeEntry {
  held: boolean;
  worn: boolean;
  /** The share of the players that hold it, 0 to 100 with one decimal; null when it is not known. */
  share: number | null;
  rarity: BadgeRarity;
}

/**
 * How rare a badge is by the share of the players that hold it (`badgeShare`): the fewer, the rarer, and one nobody holds is as rare
 * as it gets. Common when the share is not known. Only what is shown when the manager says no tier (`rarityOf`).
 */
export function badgeRarity(share: number | null): BadgeRarity {
  if (share === null) return "common";
  return RARITY_UP_TO.find(([, upTo]) => share <= upTo)?.[0] ?? "common";
}

/** How rare a badge is: the tier the manager gave it, or, from a manager that gives none, what the share of its holders says. */
export function rarityOf(badge: BadgeEntry, players: number): BadgeRarity {
  return badge.tier ?? badgeRarity(badgeShare(badge.holders, players));
}

/** How rare each badge of the list is, by its id. */
export function badgeRarities(catalog: BadgeCatalog): ReadonlyMap<string, BadgeRarity> {
  return new Map(catalog.badges.map((badge) => [badge.id, rarityOf(badge, catalog.players)]));
}

/**
 * The share of the players that hold a badge, in percent with one decimal. Never above 100 (the count of players and the count of
 * holders are taken at different moments), and never 0 when somebody holds it. Null when there are no players to be a share of.
 */
export function badgeShare(holders: number, players: number): number | null {
  if (!Number.isFinite(holders) || !Number.isFinite(players) || holders < 0 || players <= 0) return null;
  if (holders === 0) return 0;
  return Math.max(0.1, Math.min(100, Math.round((holders / players) * 1000) / 10));
}

/** Every badge in the order of the game, with what the page shows of it. A guest holds none. */
export function buildBadgeViews(catalog: BadgeCatalog): BadgeView[] {
  return catalog.badges.map((badge) => {
    const held = catalog.signedIn && badge.unlockedAt !== null;
    const share = badgeShare(badge.holders, catalog.players);
    return { ...badge, held, worn: held && catalog.worn === badge.id, share, rarity: rarityOf(badge, catalog.players) };
  });
}

/**
 * The badges from the easiest tier to the unique ones (`BADGE_RARITIES`), each tier in the order of the game: so a new badge sits
 * with the others as hard as it, wherever the game's list has it.
 */
export function byTier(views: readonly BadgeView[]): BadgeView[] {
  const rank = (view: BadgeView) => BADGE_RARITIES.indexOf(view.rarity);
  return views.map((view, index) => ({ view, index })).sort((a, b) => rank(a.view) - rank(b.view) || a.index - b.index).map((entry) => entry.view);
}

export function heldCount(views: readonly BadgeView[]): number {
  return views.filter((view) => view.held).length;
}
