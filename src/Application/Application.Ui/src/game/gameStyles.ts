import type { SettingError, SettingValue } from "@/composables/useGameSettings";
import type { TransferPlan } from "./rulesTransfer";

/** A text of a style in the two languages of the site. */
export interface StyleText {
  en: string;
  pt: string;
}

/** A style as the list shows it (Controllers/AdminGameStylesController.cs): `errors` say why an invalid one cannot be applied. */
export interface StyleSummary {
  id: string;
  name: StyleText;
  description: StyleText;
  valid: boolean;
  errors: SettingError[];
  sha: string | null;
}

/** The styles as the manager last read them from GitHub; `stale` when GitHub did not answer since (then `note` says why). */
export interface StylesList {
  source: string;
  fetchedAt: string | null;
  stale: boolean;
  note: string | null;
  styles: StyleSummary[];
}

/** One setting a style changes. */
export interface StyleSettingChange {
  key: string;
  old: unknown;
  new: unknown;
}

/**
 * What applying a style would change now: the settings (how many, old to new), the rule mechanics added, removed and changed (by id), why it would be
 * refused, and whether the owner-only settings stay as they are (the reader is not the owner).
 */
export interface StyleDiff {
  revision: string | number | null;
  settingsChanged: number;
  settings: StyleSettingChange[];
  rulesAdded: string[];
  rulesRemoved: string[];
  rulesChanged: string[];
  errors: SettingError[];
  ownerOnlyKept: boolean;
}

/** One style with what applying it would change. */
export interface StyleView {
  style: StyleSummary;
  diff: StyleDiff;
}

/** What the export of the config in force as a style is given: its id (the file name) and its texts. */
export interface StyleExportRequest {
  id: string;
  nameEn: string;
  namePt: string;
  descriptionEn: string;
  descriptionPt: string;
}

/** What the styles dialog is asked to do: show what a style changes (and offer to apply it), apply one (after showing it), or export the config in force as one. */
export type StyleAction = { kind: "show"; id: string } | { kind: "apply"; id: string } | { kind: "export" };

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const text = (value: unknown): string => (typeof value === "string" ? value : "");
const textsOf = (value: unknown): StyleText => (isRecord(value) ? { en: text(value.en), pt: text(value.pt) } : { en: "", pt: "" });
const strings = (value: unknown): string[] => (Array.isArray(value) ? value.filter((entry): entry is string => typeof entry === "string") : []);
const errorsIn = (value: unknown): SettingError[] =>
  Array.isArray(value) ? value.filter((entry): entry is SettingError => isRecord(entry) && typeof entry.key === "string" && typeof entry.message === "string") : [];

function summaryOf(value: unknown): StyleSummary | null {
  if (!isRecord(value) || typeof value.id !== "string") return null;
  return {
    id: value.id,
    name: textsOf(value.name),
    description: textsOf(value.description),
    valid: value.valid === true,
    errors: errorsIn(value.errors),
    sha: typeof value.sha === "string" ? value.sha : null,
  };
}

/** The list answer, anything that is not a style dropped. */
export function stylesListOf(body: unknown): StylesList {
  const record = isRecord(body) ? body : {};
  return {
    source: text(record.source),
    fetchedAt: typeof record.fetchedAt === "string" ? record.fetchedAt : null,
    stale: record.stale === true,
    note: typeof record.note === "string" ? record.note : null,
    styles: (Array.isArray(record.styles) ? record.styles : []).map(summaryOf).filter((style): style is StyleSummary => style !== null),
  };
}

/** One style's answer; null when it holds no style. */
export function styleViewOf(body: unknown): StyleView | null {
  if (!isRecord(body)) return null;
  const style = summaryOf(body.style);
  if (!style) return null;
  const diff = isRecord(body.diff) ? body.diff : {};
  return {
    style,
    diff: {
      revision: typeof diff.revision === "string" || typeof diff.revision === "number" ? diff.revision : null,
      settingsChanged: typeof diff.settingsChanged === "number" ? diff.settingsChanged : 0,
      settings: (Array.isArray(diff.settings) ? diff.settings : [])
        .filter((entry): entry is Record<string, unknown> => isRecord(entry) && typeof entry.key === "string")
        .map((entry) => ({ key: entry.key as string, old: entry.old, new: entry.new })),
      rulesAdded: strings(diff.rulesAdded),
      rulesRemoved: strings(diff.rulesRemoved),
      rulesChanged: strings(diff.rulesChanged),
      errors: errorsIn(diff.errors).length > 0 ? errorsIn(diff.errors) : style.valid ? [] : style.errors,
      ownerOnlyKept: diff.ownerOnlyKept === true,
    },
  };
}

/** The settings part of a diff as the plan the Rules tab shows for a preset or an import. */
export const planOfDiff = (diff: StyleDiff): TransferPlan => ({
  changes: diff.settings.map((change) => ({ key: change.key, from: change.old as SettingValue | undefined, to: change.new })),
  skipped: [],
  errors: diff.errors,
});

/** Whether applying would change anything at all. */
export const diffChanges = (diff: StyleDiff): boolean =>
  diff.settings.length + diff.rulesAdded.length + diff.rulesRemoved.length + diff.rulesChanged.length > 0;

/** A style's text in the language shown, the English one when there is none in it. */
export const styleText = (value: StyleText, locale: string): string => (locale === "pt" && value.pt ? value.pt : value.en || value.pt);

/** The style's name as shown: its id when it has none. */
export const styleName = (style: StyleSummary, locale: string): string => styleText(style.name, locale) || style.id;

/** The file an exported style is saved as, to commit to `game-styles/`. */
export const styleFileName = (id: string): string => `${id}.json`;

const ID = /^[a-z0-9]+(-[a-z0-9]+)*$/;

/** Whether `id` can be a style's id, as the manager checks it (lower-case words joined by single dashes, 2 to 64 characters). */
export const isStyleId = (id: string): boolean => id.length >= 2 && id.length <= 64 && ID.test(id) && id !== "export" && id !== "refresh";

const STYLE_ERRORS = ["revisionChanged", "unknownStyle", "styleChanged", "invalid"];

/** The locale key of why a styles call failed; the admin page's own texts for a refused credential or an unreachable server. */
export const styleErrorKey = (error: string): string =>
  STYLE_ERRORS.includes(error) ? `admin.rules.styles.${error}` : error === "invalidKey" ? "admin.invalidKey" : "admin.unavailable";
