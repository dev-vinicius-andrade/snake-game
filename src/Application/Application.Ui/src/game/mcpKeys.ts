/**
 * The keys section of the MCP tab (docs/MCP.md): what `GET /admin/mcp/keys` and `POST /admin/mcp/keys` answer, read safely, and the small plain functions the
 * section uses. A new key is in the answer to its create request only: it is never kept anywhere by the page (no storage, no URL, no log), and is dropped
 * when the dialog that shows it closes.
 */

export type McpKeyLevel = "read" | "admin";
export type McpKeyState = "active" | "expired" | "revoked";
export type McpKeySource = "settings" | "page";

export interface McpKeyEntry {
  /** Null for a key of the deploy settings: it cannot be revoked here. */
  id: string | null;
  label: string;
  level: McpKeyLevel;
  source: McpKeySource;
  /** The start of a key made on the page (`snk_admin_AbCdEf`), not secret; null for a key of the settings. */
  prefix: string | null;
  createdAt: string | null;
  createdBy: string | null;
  lastUsedAt: string | null;
  expiresAt: string | null;
  revokedAt: string | null;
  state: McpKeyState;
  /** An admin key the owner made on the page: it acts as the owner, owner-only settings included (docs/MCP.md, "Keys of the owner"). */
  speaksForOwner: boolean;
}

export interface McpKeyLimits {
  maxActive: number;
  maxLabel: number;
  expiries: string[];
}

export interface McpKeyList {
  /** The viewer holds the site admin key: only then can keys be made and revoked. */
  canManage: boolean;
  /** Keys can be made here (a database with the table): else `note` says why. */
  available: boolean;
  note: string | null;
  limits: McpKeyLimits;
  keys: McpKeyEntry[];
}

/** The expiries the page offers, in order, when the manager does not say. */
export const DEFAULT_EXPIRIES = ["never", "30d", "90d", "1y"];

export const DEFAULT_LIMITS: McpKeyLimits = { maxActive: 20, maxLabel: 32, expiries: DEFAULT_EXPIRIES };

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const optionalText = (value: unknown): string | null => (typeof value === "string" && value !== "" ? value : null);
const positive = (value: unknown, fallback: number): number => (typeof value === "number" && Number.isFinite(value) && value > 0 ? value : fallback);

function entryOf(value: unknown): McpKeyEntry | null {
  if (!isObject(value) || typeof value.label !== "string") return null;
  const source: McpKeySource = value.source === "page" ? "page" : "settings";
  const state: McpKeyState = value.state === "revoked" || value.state === "expired" ? value.state : "active";
  const level: McpKeyLevel = value.level === "admin" ? "admin" : "read";
  return {
    id: source === "page" ? optionalText(value.id) : null,
    label: value.label,
    level,
    source,
    prefix: optionalText(value.prefix),
    createdAt: optionalText(value.createdAt),
    createdBy: optionalText(value.createdBy),
    lastUsedAt: optionalText(value.lastUsedAt),
    expiresAt: optionalText(value.expiresAt),
    revokedAt: optionalText(value.revokedAt),
    state,
    // Only a key made on the page with the admin level can speak for the owner, whatever else the answer says.
    speaksForOwner: value.speaksForOwner === true && source === "page" && level === "admin",
  };
}

/** What the manager answered for the list, kept to the fields the section shows; null when it is not an answer of this endpoint. */
export function parseKeyList(data: unknown): McpKeyList | null {
  if (!isObject(data) || !Array.isArray(data.keys)) return null;
  const limits = isObject(data.limits) ? data.limits : {};
  const expiries = Array.isArray(limits.expiries) ? limits.expiries.filter((item): item is string => typeof item === "string") : [];
  return {
    canManage: data.canManage === true,
    available: data.available === true,
    note: optionalText(data.note),
    limits: {
      maxActive: positive(limits.maxActive, DEFAULT_LIMITS.maxActive),
      maxLabel: positive(limits.maxLabel, DEFAULT_LIMITS.maxLabel),
      expiries: expiries.length > 0 ? expiries : DEFAULT_EXPIRIES,
    },
    keys: data.keys.map(entryOf).filter((entry): entry is McpKeyEntry => entry !== null),
  };
}

/** The new key from the answer to a create request, and its line for the list; null when the answer is not one. */
export function parseCreated(data: unknown): { key: string; entry: McpKeyEntry } | null {
  if (!isObject(data) || typeof data.key !== "string" || data.key === "") return null;
  const entry = entryOf(data.entry);
  return entry ? { key: data.key, entry } : null;
}

/** The keys in the order shown: from the settings first, then the working ones, then the expired and revoked; newest first within each. */
export function sortKeys(keys: McpKeyEntry[]): McpKeyEntry[] {
  const rank = (entry: McpKeyEntry) => (entry.source === "settings" ? 0 : entry.state === "active" ? 1 : 2);
  return [...keys].sort((left, right) => rank(left) - rank(right) || (right.createdAt ?? "").localeCompare(left.createdAt ?? ""));
}

/** How many keys made on the page work now. */
export const activeStored = (keys: McpKeyEntry[]): number => keys.filter((entry) => entry.source === "page" && entry.state === "active").length;

/** Whether the list marks the key with the owner chip: an admin key the owner made on the page, which acts as the owner. */
export const ownerChip = (entry: McpKeyEntry): boolean => entry.speaksForOwner && entry.source === "page" && entry.level === "admin";

/** Whether a key the owner makes at this level acts as the owner (the new-key dialog says so): an admin key does, a read key never. */
export const speaksForOwnerWhenMade = (level: McpKeyLevel): boolean => level === "admin";

/** Only a working key made on the page can be revoked here. */
export const canRevoke = (entry: McpKeyEntry): boolean => entry.source === "page" && entry.state === "active" && entry.id !== null;

/** The label as the manager will keep it: trimmed, runs of spaces made one. */
export const cleanLabel = (label: string): string => label.trim().replace(/\s+/g, " ");

/** What is wrong with a label before it is sent, as a message key; null when it can go. The manager checks again. */
export function labelProblem(label: string, keys: McpKeyEntry[], maxLabel: number): "labelRequired" | "labelTooLong" | "labelTaken" | null {
  const cleaned = cleanLabel(label);
  if (cleaned === "") return "labelRequired";
  if (cleaned.length > maxLabel) return "labelTooLong";
  const lowered = cleaned.toLowerCase();
  if (keys.some((entry) => entry.source === "page" && entry.state === "active" && entry.label.toLowerCase() === lowered)) return "labelTaken";
  return null;
}

/** The command that connects Claude Code to the server with this key filled in (docs/MCP.md). */
export function clientCommandWithKey(url: string, key: string): string {
  return `claude mcp add --transport http snake ${url} --header "Authorization: Bearer ${key}"`;
}

/** The error codes the manager answers with, as message keys of the section; anything else is `unavailable`. */
const KNOWN_ERRORS = ["ownerOnly", "invalidLabel", "invalidLevel", "invalidExpiry", "labelTaken", "tooManyKeys", "alreadyRevoked", "notFound", "unavailable", "clash"];

export function errorCodeOf(code: unknown): string {
  return typeof code === "string" && KNOWN_ERRORS.includes(code) ? code : "unavailable";
}
