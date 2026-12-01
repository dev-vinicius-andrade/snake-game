/** Pure helpers for stats and achievements (docs/ACHIEVEMENTS.md). */

export interface AchievementDefinition {
  id: string;
  /** A game-icons name such as `game-icons:snake`. */
  icon: string;
  stat: string;
  threshold: number;
  /** The name and description an administrator gave it, by language. The built-in ones have none here: the site has their texts. */
  texts?: Record<string, { name: string; description: string }>;
  /** How hard it is, by design (`ACHIEVEMENT_TIERS`). Missing from a manager that does not say it yet. */
  tier?: AchievementTier;
  /** For a unique one: it belongs to whoever has the record, and passes on when that is beaten. */
  title?: boolean;
  /** `oneLife`: every condition must be met in the same single life. Missing means over all lives, as every achievement was. */
  scope?: AchievementScope;
  /** Everything it asks for, all of which must hold, the first one first (which is also `stat` and `threshold`). Missing from a manager that has none, or when it is one thing. */
  conditions?: AchievementCondition[];
}

/** One thing an achievement asks for: a stat that reaches a threshold. */
export interface AchievementCondition {
  stat: string;
  threshold: number;
}

/** Where the conditions of an achievement are checked: the totals of the account, or one single life. */
export const ACHIEVEMENT_SCOPES = ["lifetime", "oneLife"] as const;
export type AchievementScope = (typeof ACHIEVEMENT_SCOPES)[number];

/** The stats a life reports for itself, so a one-life condition can name them (not `games`, not `deaths`). Everything else the manager keeps is one. */
export const NOT_PER_LIFE_STATS: readonly string[] = ["games", "deaths"];

/** The most conditions an achievement can ask for. */
export const MAX_CONDITIONS = 4;

/** Everything it asks for, the first one first: its `conditions`, or its one stat and threshold. */
export function conditionsOf(definition: Pick<AchievementDefinition, "stat" | "threshold" | "conditions">): AchievementCondition[] {
  return definition.conditions && definition.conditions.length > 0 ? definition.conditions : [{ stat: definition.stat, threshold: definition.threshold }];
}

export function isOneLife(definition: Pick<AchievementDefinition, "scope">): boolean {
  return definition.scope === "oneLife";
}

/** More than one thing is asked for. */
export function isCombined(definition: Pick<AchievementDefinition, "stat" | "threshold" | "conditions">): boolean {
  return conditionsOf(definition).length > 1;
}

/** How far a player is in one condition. `value` is null where it cannot be known: what a single life did is not kept, only what the lives added up to. */
export interface ConditionProgress {
  stat: string;
  threshold: number;
  value: number | null;
  /** 0 to 100, whole number; null when `value` is. */
  percent: number | null;
  met: boolean;
}

/**
 * Each condition of the achievement with how far the player is. Over all lives it is the totals of the account. For a one-life achievement the best single
 * life so far is not stored (the maxima are each from a life of their own, and the lives that came closest may differ), so nothing is said of progress, only
 * whether it is unlocked: `value` and `percent` stay null.
 */
export function conditionProgress(stats: Readonly<Record<string, number>>, definition: AchievementDefinition, unlocked = false): ConditionProgress[] {
  const oneLife = isOneLife(definition);
  return conditionsOf(definition).map(({ stat, threshold }) => {
    if (oneLife) return { stat, threshold, value: null, percent: null, met: unlocked };
    const value = Math.max(0, stats[stat] ?? 0);
    const met = unlocked || value >= threshold;
    return { stat, threshold, value, percent: met ? 100 : Math.min(100, Math.floor((threshold > 0 ? value / threshold : 1) * 100)), met };
  });
}

/** The tiers of an achievement, easiest first. One of the last has a single holder. */
export const ACHIEVEMENT_TIERS = ["common", "uncommon", "rare", "epic", "legendary", "unique"] as const;
export type AchievementTier = (typeof ACHIEVEMENT_TIERS)[number];

/** The tier a manager said, or undefined when it is not one. */
export function parseTier(raw: unknown): AchievementTier | undefined {
  return ACHIEVEMENT_TIERS.find((tier) => tier === raw);
}

export interface AchievementUnlock {
  id: string;
  /** ISO date string from the manager. */
  unlockedAt: string;
}

export interface AchievementProgress {
  value: number;
  threshold: number;
  /** 0 to 100, whole number. */
  percent: number;
  unlocked: boolean;
}

export interface AchievementView extends AchievementProgress {
  id: string;
  icon: string;
  stat: string;
  unlockedAt: string | null;
  /** Each thing it asks for, with how far the player is in it. */
  conditions: ConditionProgress[];
  /** Every condition must be met in the same single life. */
  oneLife: boolean;
  /** Whether `percent` says anything: false for a one-life achievement that is not unlocked. */
  progressKnown: boolean;
}

export type AchievementTexts = Record<string, Record<string, { name: string; description: string }>>;

export const STAT_KEYS = [
  "games",
  "deaths",
  "kills",
  "foods",
  "prizes",
  "bossKills",
  "lightningHits",
  "meteorHits",
  "playSeconds",
  "bestScore",
  "longestSnake",
  "bestKillsInLife",
  "shotsFired",
  "shotsHit",
  "damageDealt",
  "segmentsBroken",
  "boostSeconds",
  "bounties",
  "mazePrizes",
  "zonesSurvived",
  "snakesEaten",
  "longestLife",
  "bestFoodsInLife",
  "bestKillsIn30s",
  "bestBossKillsInLife",
  "bestPrizesInLife",
  "bestBountiesInLife",
  "bestSnakesEatenInLife",
  "bestSegmentsBrokenInLife",
  "bestShotsHitInLife",
] as const;

/** The stats that count seconds, which the profile shows as a time. */
export const TIME_STATS: readonly string[] = ["playSeconds", "boostSeconds", "longestLife"];

export type StatKey = (typeof STAT_KEYS)[number];

export function achievementProgress(
  stats: Readonly<Record<string, number>>,
  definition: AchievementDefinition,
  unlocked = false
): AchievementProgress {
  const value = Math.max(0, stats[definition.stat] ?? 0);
  const threshold = definition.threshold;
  const reached = unlocked || value >= threshold;
  const ratio = threshold > 0 ? value / threshold : 1;
  return { value, threshold, percent: reached ? 100 : Math.min(100, Math.floor(ratio * 100)), unlocked: reached };
}

export function buildAchievementViews(
  definitions: readonly AchievementDefinition[],
  unlocks: readonly AchievementUnlock[],
  stats: Readonly<Record<string, number>>
): AchievementView[] {
  const when = new Map(unlocks.map((unlock) => [unlock.id, unlock.unlockedAt]));
  return definitions.map((definition) => {
    const unlockedAt = when.get(definition.id) ?? null;
    const conditions = conditionProgress(stats, definition, unlockedAt !== null);
    const oneLife = isOneLife(definition);
    const progress = achievementProgress(stats, definition, unlockedAt !== null);
    // With several conditions the bar is how much of what they ask is done, the average of the conditions; for a one-life one, what is done is not known.
    const percent = unlockedAt !== null ? 100 : oneLife ? 0 : Math.floor(conditions.reduce((sum, condition) => sum + (condition.percent ?? 0), 0) / conditions.length);
    return {
      id: definition.id,
      icon: definition.icon,
      stat: definition.stat,
      unlockedAt,
      ...progress,
      conditions,
      oneLife,
      progressKnown: unlockedAt !== null || !oneLife,
      percent: conditions.length > 1 || oneLife ? percent : progress.percent,
    };
  });
}

/** Unlocked first (oldest unlock first), then the ones closest to done. */
export function sortAchievements(views: readonly AchievementView[]): AchievementView[] {
  return [...views].sort((a, b) => {
    if (a.unlocked !== b.unlocked) return a.unlocked ? -1 : 1;
    if (a.unlocked) return Date.parse(a.unlockedAt ?? "") - Date.parse(b.unlockedAt ?? "") || 0;
    return b.percent - a.percent;
  });
}

/** The built-in texts with what the definitions carry laid over them, by language: an achievement an administrator made has its words this way. */
export function mergeAchievementTexts(base: AchievementTexts, definitions: readonly AchievementDefinition[]): AchievementTexts {
  const merged: AchievementTexts = Object.fromEntries(Object.entries(base).map(([locale, byId]) => [locale, { ...byId }]));
  for (const definition of definitions) {
    for (const [locale, text] of Object.entries(definition.texts ?? {})) (merged[locale] ??= {})[definition.id] = text;
  }
  return merged;
}

/** Name and description for a locale; falls back to English, then to the id. */
export function achievementText(texts: AchievementTexts, locale: string, id: string): { name: string; description: string } {
  return texts[locale]?.[id] ?? texts.en?.[id] ?? { name: id, description: "" };
}

/** What a badge says when pointed at: the name of its achievement and what it is for. */
export function badgeLabel(texts: AchievementTexts, locale: string, id: string): string {
  const text = achievementText(texts, locale, id);
  return text.description && text.description !== text.name ? `${text.name}: ${text.description}` : text.name;
}

export function formatPlayTime(totalSeconds: number): { hours: number; minutes: number; seconds: number } {
  const whole = Math.max(0, Math.floor(totalSeconds));
  return { hours: Math.floor(whole / 3600), minutes: Math.floor((whole % 3600) / 60), seconds: whole % 60 };
}

/** The ids of the hub event `AchievementsUnlocked` ({ ids }); anything odd gives an empty list. */
export function parseUnlockedIds(raw: unknown): string[] {
  const list = (typeof raw === "object" && raw !== null ? ((raw as Record<string, unknown>).ids ?? (raw as Record<string, unknown>).Ids) : null) ?? [];
  return Array.isArray(list) ? list.filter((id): id is string => typeof id === "string" && id.length > 0) : [];
}
