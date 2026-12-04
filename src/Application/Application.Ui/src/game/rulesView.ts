import type { SettingApplies, SettingSchema, SettingValue } from "@/composables/useGameSettings";

/** How a setting is edited: a switch, a formula field, or a number field with a slider when both ends of its range are known. */
export type RuleControl = { kind: "switch" } | { kind: "formula" } | { kind: "number"; slider: boolean; step: number | undefined };

export function controlOf(setting: Pick<SettingSchema, "type" | "min" | "max" | "step">): RuleControl {
  if (setting.type === "boolean") return { kind: "switch" };
  if (setting.type === "formula") return { kind: "formula" };
  const step = setting.step ?? (setting.type === "integer" ? 1 : undefined);
  return { kind: "number", slider: typeof setting.min === "number" && typeof setting.max === "number", step };
}

/** What a typed number field holds, as a value to send: null when it is not a number at all. */
export function parseNumber(text: unknown): number | null {
  if (typeof text === "number") return Number.isFinite(text) ? text : null;
  if (typeof text !== "string" || text.trim() === "") return null;
  const value = Number(text.trim().replace(",", "."));
  return Number.isFinite(value) ? value : null;
}

/** The locale key of the chip a setting that does not take effect at once gets; null for a live one. */
export const appliesKey = (applies: SettingApplies): string | null => (applies === "live" ? null : `admin.rules.applies.${applies}`);

/**
 * A setting's label: in Portuguese, the server's own Portuguese when it sends one (an owner-only setting, whose texts are never in the locale
 * files every browser downloads); else the one of the locale when it has one; else what the server says.
 */
export const ruleLabel = (setting: Pick<SettingSchema, "key" | "label" | "labelPt">, translate: (path: string) => string | null, language?: string): string =>
  (language === "pt" ? setting.labelPt : undefined) || (translate(`admin.rules.labels.${setting.key}`) ?? setting.label);

/** A setting's description, found as its label is (empty when there is none). */
export const ruleDescription = (
  setting: Pick<SettingSchema, "key" | "description" | "descriptionPt">,
  translate: (path: string) => string | null,
  language?: string
): string => (language === "pt" ? setting.descriptionPt : undefined) || (translate(`admin.rules.descriptions.${setting.key}`) ?? setting.description ?? "");

/** The locale key of a category name: `Rooms and map` is `roomsAndMap`. */
export const categoryKey = (category: string): string =>
  category
    .trim()
    .toLowerCase()
    .replace(/[^a-z0-9]+(.)/g, (_match, next: string) => next.toUpperCase())
    .replace(/[^a-zA-Z0-9]/g, "");

export const categoryLabel = (category: string, translate: (path: string) => string | null): string =>
  translate(`admin.rules.categoryNames.${categoryKey(category)}`) ?? category;

/** The unit codes a setting may have (SettingUnits in Domain.Game), each with its locale key under `admin.rules.units`. */
const UNIT_KEYS: Readonly<Record<string, string>> = {
  mass: "mass",
  share: "share",
  ms: "ms",
  s: "s",
  "deg/s": "degPerSecond",
  units: "units",
  x: "times",
  count: "count",
  min: "min",
  h: "h",
  "%": "percent",
  xp: "xp",
  coins: "coins",
  deg: "deg",
  rad: "rad",
};

export const SETTING_UNITS: readonly string[] = Object.keys(UNIT_KEYS);

/** The locale key of a unit code (`deg/s` is `degPerSecond`); null for a code the page does not know. */
export const unitKey = (unit: string): string | null => UNIT_KEYS[unit] ?? null;

/** A setting's unit in words of the locale; the server's code when the locale has none, empty when there is no unit. */
export function unitLabel(unit: string | undefined, translate: (path: string) => string | null): string {
  if (!unit) return "";
  const key = unitKey(unit);
  return (key ? translate(`admin.rules.units.${key}`) : null) ?? unit;
}

export const formatValue =(value: SettingValue | undefined): string => (value === undefined ? "" : String(value));

export interface RuleFilter {
  query: string;
  advanced: boolean;
  changedOnly: boolean;
}

/** Whether a setting is shown: advanced ones only when asked for, changed ones only when only those are asked for, and matching the search. */
export function isShown(setting: SettingSchema, filter: RuleFilter, changed: ReadonlySet<string>, label: string): boolean {
  if (setting.advanced && !filter.advanced) return false;
  if (filter.changedOnly && !changed.has(setting.key)) return false;
  const query = filter.query.trim().toLowerCase();
  if (!query) return true;
  return [label, setting.label, setting.key, setting.description ?? ""].some((text) => text.toLowerCase().includes(query));
}

/** Settings changed from default in each category, counting only the ones the advanced switch lets through. */
export function changedCounts(groups: ReadonlyMap<string, SettingSchema[]>, changed: ReadonlySet<string>, advanced: boolean): Map<string, number> {
  const counts = new Map<string, number>();
  for (const [category, settings] of groups) {
    counts.set(category, settings.filter((setting) => (advanced || !setting.advanced) && changed.has(setting.key)).length);
  }
  return counts;
}

/** The categories in the list: those with a setting the advanced switch lets through. */
export const listedCategories = (groups: ReadonlyMap<string, SettingSchema[]>, advanced: boolean): string[] =>
  [...groups].filter(([, settings]) => settings.some((setting) => advanced || !setting.advanced)).map(([category]) => category);

/**
 * The settings on show, grouped by category: those of the selected category, or, while searching, every match of every category.
 */
export function visibleGroups(
  groups: ReadonlyMap<string, SettingSchema[]>,
  selected: string | null,
  filter: RuleFilter,
  changed: ReadonlySet<string>,
  labelOf: (setting: SettingSchema) => string
): Array<{ category: string; settings: SettingSchema[] }> {
  const searching = filter.query.trim() !== "";
  const result: Array<{ category: string; settings: SettingSchema[] }> = [];
  for (const [category, settings] of groups) {
    if (!searching && category !== selected) continue;
    const shown = settings.filter((setting) => isShown(setting, filter, changed, labelOf(setting)));
    if (shown.length > 0 || (!searching && category === selected)) result.push({ category, settings: shown });
  }
  return result;
}

/** The text of the bottom bar: how many edits wait to be saved. */
export const pendingText = (count: number): { key: string; params?: { count: number } } =>
  count === 1 ? { key: "admin.rules.pendingOne" } : { key: "admin.rules.pending", params: { count } };
