/**
 * The MCP tab of the admin page (docs/MCP.md): what `GET /admin/mcp` answers, read safely, and the small plain functions the tab uses.
 * Everything that comes from the server is text for the page to show as text, never as HTML.
 */

/** How many changes of the history one call asks for. */
export const PAGE_SIZE = 25;

export interface McpInput {
  name: string;
  /** From the tool's schema: `string`, `integer`, `object`, `array`... or `string or integer`. */
  type: string;
  description: string | null;
  required: boolean;
}

export interface McpTool {
  name: string;
  description: string;
  kind: "read" | "write";
  /** The key level the tool needs. */
  level: "read" | "admin";
  /** The tool takes a confirm token: the first call changes nothing. */
  twoCalls: boolean;
  inputs: McpInput[];
}

export interface McpStatus {
  on: boolean;
  /** Every key that works now, by level. */
  keys: { read: number; admin: number };
  /** The same, from the deploy settings only (left out by an older manager). */
  fromSettings?: { read: number; admin: number };
  /** The same, made on this page only (left out by an older manager). */
  stored?: { read: number; admin: number };
  /** Why configured keys were left out. They carry the key's label and the reason, never the key. */
  notes: string[];
}

export interface McpHistoryItem {
  id: number;
  at: string;
  keyLevel: string;
  /** Which key of its list (`admin-1`), never the key. */
  keyLabel: string;
  tool: string;
  /** The plain-words summary shown for confirmation, one change a line. */
  summary: string;
  outcome: "applied" | "refused" | string;
  reason?: string | null;
  revisionBefore?: string | null;
  revisionAfter?: string | null;
}

export interface McpHistory {
  /** False when the manager keeps no history (no database, or its table is not there yet): `note` says why. */
  stored: boolean;
  total: number;
  skip: number;
  take: number;
  items: McpHistoryItem[];
  note: string | null;
}

export interface McpPayload {
  status: McpStatus;
  /** The public path of the server on the site, such as `/api/mcp`. */
  address: string;
  tools: McpTool[];
  guarantees: string[];
  history: McpHistory;
}

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const text = (value: unknown): string => (typeof value === "string" ? value : "");
const count = (value: unknown): number => (typeof value === "number" && Number.isFinite(value) ? value : 0);
const optionalText = (value: unknown): string | null => (typeof value === "string" ? value : null);

function inputOf(value: unknown): McpInput | null {
  if (!isObject(value) || typeof value.name !== "string") return null;
  return { name: value.name, type: text(value.type) || "any", description: optionalText(value.description), required: value.required === true };
}

function toolOf(value: unknown): McpTool | null {
  if (!isObject(value) || typeof value.name !== "string") return null;
  const inputs = Array.isArray(value.inputs) ? value.inputs.map(inputOf).filter((input): input is McpInput => input !== null) : [];
  return {
    name: value.name,
    description: text(value.description),
    kind: value.kind === "write" ? "write" : "read",
    level: value.level === "admin" ? "admin" : "read",
    twoCalls: value.twoCalls === true,
    inputs,
  };
}

function itemOf(value: unknown): McpHistoryItem | null {
  if (!isObject(value) || typeof value.id !== "number" || typeof value.tool !== "string") return null;
  return {
    id: value.id,
    at: text(value.at),
    keyLevel: text(value.keyLevel),
    keyLabel: text(value.keyLabel),
    tool: value.tool,
    summary: text(value.summary),
    outcome: text(value.outcome),
    reason: optionalText(value.reason),
    revisionBefore: optionalText(value.revisionBefore),
    revisionAfter: optionalText(value.revisionAfter),
  };
}

function historyOf(value: unknown): McpHistory {
  if (!isObject(value)) return { stored: false, total: 0, skip: 0, take: PAGE_SIZE, items: [], note: null };
  const items = Array.isArray(value.items) ? value.items.map(itemOf).filter((entry): entry is McpHistoryItem => entry !== null) : [];
  return { stored: value.stored === true, total: count(value.total), skip: count(value.skip), take: count(value.take) || PAGE_SIZE, items, note: optionalText(value.note) };
}

/** What the manager answered, kept to the fields the tab shows; null when it is not an answer of this endpoint. */
export function parseMcpPayload(data: unknown): McpPayload | null {
  if (!isObject(data) || !isObject(data.status) || typeof data.address !== "string" || !Array.isArray(data.tools)) return null;
  const levels = (value: unknown) => (isObject(value) ? { read: count(value.read), admin: count(value.admin) } : null);
  const keys = levels(data.status.keys) ?? { read: 0, admin: 0 };
  return {
    status: {
      on: data.status.on === true,
      keys,
      fromSettings: levels(data.status.fromSettings) ?? undefined,
      stored: levels(data.status.stored) ?? undefined,
      notes: Array.isArray(data.status.notes) ? data.status.notes.filter((note): note is string => typeof note === "string") : [],
    },
    address: data.address,
    tools: data.tools.map(toolOf).filter((tool): tool is McpTool => tool !== null),
    guarantees: Array.isArray(data.guarantees) ? data.guarantees.filter((line): line is string => typeof line === "string") : [],
    history: historyOf(data.history),
  };
}

/** Where the keys that work come from, by level: the settings and this page. An older manager says nothing of it: then all are from the settings. */
export function keySources(status: McpStatus): { fromSettings: number; stored: number } {
  const settings = status.fromSettings ?? status.keys;
  const stored = status.stored ?? { read: 0, admin: 0 };
  return { fromSettings: settings.read + settings.admin, stored: stored.read + stored.admin };
}

/** The tools in two groups, each by name. */
export function groupTools(tools: McpTool[]): { read: McpTool[]; write: McpTool[] } {
  const byName = (left: McpTool, right: McpTool) => left.name.localeCompare(right.name);
  return { read: tools.filter((tool) => tool.kind === "read").sort(byName), write: tools.filter((tool) => tool.kind === "write").sort(byName) };
}

/** The tools whose name, description or input names have the text in them, whatever the case. No text: all of them. */
export function filterTools(tools: McpTool[], query: string): McpTool[] {
  const wanted = query.trim().toLowerCase();
  if (!wanted) return tools;
  return tools.filter(
    (tool) =>
      tool.name.toLowerCase().includes(wanted) ||
      tool.description.toLowerCase().includes(wanted) ||
      tool.inputs.some((input) => input.name.toLowerCase().includes(wanted))
  );
}

/** The full address of the server, from the page's own origin and the path the manager gave. */
export function mcpUrl(origin: string, path: string): string {
  return `${origin.replace(/\/+$/, "")}/${path.replace(/^\/+/, "")}`;
}

/** The key is a placeholder here: the page never knows one. */
export const KEY_PLACEHOLDER = "<your key>";

/** The command that connects Claude Code to the server (docs/MCP.md). */
export function clientCommand(url: string): string {
  return `claude mcp add --transport http snake ${url} --header "Authorization: Bearer ${KEY_PLACEHOLDER}"`;
}

/** A summary as its lines, one change each. */
export function summaryLines(summary: string): string[] {
  return summary
    .split(/\r?\n/)
    .map((line) => line.trim())
    .filter((line) => line !== "");
}

export const inputTypeLabel = (input: McpInput): string => input.type;

/** More can be loaded when the history is kept and the page shown holds fewer than all. */
export const canLoadMore = (history: McpHistory): boolean => history.stored && history.items.length < history.total;

/** The next page after the ones shown. A change that is in both (new ones moved the pages) is shown once. */
export function mergeHistory(shown: McpHistory, next: McpHistory): McpHistory {
  const seen = new Set(shown.items.map((entry) => entry.id));
  return { ...next, skip: shown.skip, items: [...shown.items, ...next.items.filter((entry) => !seen.has(entry.id))] };
}

/** When a change was made, in the language of the page; the text as it came when it is not a date. */
export function whenLabel(iso: string, locale: string): string {
  const date = new Date(iso);
  return Number.isNaN(date.getTime()) ? iso : date.toLocaleString(locale, { dateStyle: "medium", timeStyle: "medium" });
}
