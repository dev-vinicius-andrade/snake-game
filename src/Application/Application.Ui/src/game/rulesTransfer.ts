import type { SettingError, SettingSchema, SettingValue } from "@/composables/useGameSettings";

/** The format and version of the file the manager exports (docs/GAME_SETTINGS.md, Presets, export, import). */
export const EXPORT_FORMAT = "snake-game-settings";
export const EXPORT_VERSION = 1;

/** A preset as the list shows it: `settings` counts the values the reader may see. */
export interface PresetSummary {
  name: string;
  createdBy: string;
  createdAt: string;
  settings: number;
}

/** What the preset dialog is asked to do: apply a preset (after showing what changes), delete one, or save the current settings as one. */
export type PresetAction = { kind: "apply"; name: string } | { kind: "delete"; name: string } | { kind: "save" };

/** One setting a preset or a file would change: what the server has now and what it would get. */
export interface PlanChange {
  key: string;
  from: SettingValue | undefined;
  to: unknown;
}

/**
 * What applying a preset or importing a file would do: the settings that change, the keys left out because they are no setting here
 * (as the server skips them), and what the server's check says is wrong with the values (nothing is saved while there is any).
 */
export interface TransferPlan {
  changes: PlanChange[];
  skipped: string[];
  errors: SettingError[];
}

const same = (a: unknown, b: unknown): boolean => a === b || JSON.stringify(a) === JSON.stringify(b);

/**
 * The plan of a set of values against the settings of the schema and the values in force. Keys match in any case, as on the server;
 * a key that is no setting is skipped; a value equal to the one in force is no change.
 */
export function planOf(values: Record<string, unknown>, settings: Pick<SettingSchema, "key">[], current: Record<string, SettingValue>): TransferPlan {
  const known = new Map(settings.map((setting) => [setting.key.toLowerCase(), setting.key]));
  const changes: PlanChange[] = [];
  const skipped: string[] = [];
  const seen = new Set<string>();
  for (const [key, value] of Object.entries(values)) {
    const canonical = known.get(key.toLowerCase());
    if (!canonical) skipped.push(key);
    else if (!seen.has(canonical)) {
      seen.add(canonical);
      if (!same(current[canonical], value)) changes.push({ key: canonical, from: current[canonical], to: value });
    }
  }
  return { changes, skipped, errors: [] };
}

export type ExportReadError = "notJson" | "notExport" | "version";

/** An export read from a file: the whole document (sent back as it is) and its values. */
export interface ReadExport {
  document: Record<string, unknown>;
  values: Record<string, unknown>;
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);

/** Reads a file the manager exported, with the checks the manager makes on import. */
export function readExport(text: string): ReadExport | { error: ExportReadError } {
  let document: unknown;
  try {
    document = JSON.parse(text);
  } catch {
    return { error: "notJson" };
  }
  if (!isRecord(document) || !isRecord(document.values)) return { error: "notExport" };
  if (document.format !== undefined && document.format !== EXPORT_FORMAT) return { error: "notExport" };
  if (document.version !== EXPORT_VERSION) return { error: "version" };
  return { document, values: document.values };
}

const two = (value: number) => String(value).padStart(2, "0");

/** The name of an exported file: `game-settings-2026-12-03.json`, the local date. */
export const exportFileName = (date: Date): string => `game-settings-${date.getFullYear()}-${two(date.getMonth() + 1)}-${two(date.getDate())}.json`;

/** The presets of a list answer, newest first; entries that are not a preset are dropped. */
export function presetsOf(body: unknown): PresetSummary[] {
  const list = isRecord(body) && Array.isArray(body.presets) ? body.presets : [];
  return list
    .filter((entry): entry is PresetSummary => isRecord(entry) && typeof entry.name === "string")
    .map((entry) => ({ name: entry.name, createdBy: String(entry.createdBy ?? ""), createdAt: String(entry.createdAt ?? ""), settings: Number(entry.settings) || 0 }))
    .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
}

/** What a preset row says under its name: who saved it, when, and how many settings it holds. */
export function presetDetail(preset: PresetSummary, formatDate: (iso: string) => string): { by: string; date: string; count: number } {
  return { by: preset.createdBy, date: preset.createdAt ? formatDate(preset.createdAt) : "", count: preset.settings };
}

const TRANSFER_ERRORS = ["ownerOnly", "revisionChanged", "presetsNotKept", "unknownPreset", "invalid"];

/** The locale key of why a preset, export or import call failed; the admin page's own texts for a refused credential or an unreachable server. */
export const transferErrorKey = (error: string): string =>
  TRANSFER_ERRORS.includes(error) ? `admin.rules.transfer.${error}` : error === "invalidKey" ? "admin.invalidKey" : "admin.unavailable";

/** A value as the plan shows it. */
export const planValue = (value: unknown): string => (value === undefined ? "—" : typeof value === "string" ? value : JSON.stringify(value));
