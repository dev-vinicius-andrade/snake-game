import axios from "axios";
import { computed, getCurrentScope, onScopeDispose, shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { adminHeaders, isRejected } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";

/** The game settings of the Rules tab, drawn from the schema the manager serves (docs/research/CONFIG_ENGINE.md, 3a and 3b). */
export type SettingType = "number" | "integer" | "boolean" | "formula";
/** When a change takes effect: next tick, next life of a snake, rooms opened after it, or after a restart. */
export type SettingApplies = "live" | "nextLife" | "newRooms" | "restart";
/** A formula's value is its expression text. */
export type SettingValue = number | boolean | string;
export type SettingsRevision = string | number;

/** A variable the game passes to a formula when it runs it, with the range it takes and a typical value. */
export interface FormulaInput {
  name: string;
  label: string;
  min: number;
  max: number;
  example: number;
}

export interface SettingSchema {
  key: string;
  category: string;
  label: string;
  description?: string;
  /** Owner-only settings only: the label and description in Portuguese, which the site's locale files never hold for them. */
  labelPt?: string;
  descriptionPt?: string;
  type: SettingType;
  min?: number;
  max?: number;
  step?: number;
  unit?: string;
  applies: SettingApplies;
  default: SettingValue;
  advanced?: boolean;
  /** Formula only: the run-time variables. */
  inputs?: FormulaInput[];
  /** Formula only: the settings of its group it may use by name. */
  names?: string[];
  /** Formula only: the result is rounded to a whole number. `min`/`max` are then the output range. */
  integer?: boolean;
}

export interface SettingsSchema {
  categories: string[];
  settings: SettingSchema[];
}

export interface SettingsState {
  revision: SettingsRevision;
  values: Record<string, SettingValue>;
  defaults: Record<string, SettingValue>;
}

export interface SettingChange {
  key: string;
  value: SettingValue;
}

export interface SettingError {
  key: string;
  message: string;
}

/** One run of a formula: the inputs it was given and what it gave. */
export interface FormulaPoint {
  inputs: Record<string, number>;
  output: number;
}

/** A few runs of a formula being checked, inputs at their examples and ends. */
export interface FormulaSamples {
  key: string;
  points: FormulaPoint[];
}

export interface CheckAnswer {
  errors: SettingError[];
  samples?: FormulaSamples[];
}

/** Runs a formula (the given text, or the saved one when left out) once, or over a range of one input. */
export interface EvaluateRequest {
  key: string;
  expression?: string;
  inputs: Record<string, number>;
  sweep?: { input: string; from: number; to: number; points: number };
}

export interface EvaluateAnswer {
  errors: SettingError[];
  outputs: FormulaPoint[];
}

export interface ResetRequest {
  expectedRevision: SettingsRevision | null;
  keys?: string[];
  category?: string;
  all?: boolean;
}

/** A failure carries the HTTP status in `status` and the body the server answered with in `body`. */
export interface GameSettingsHttp {
  schema(url: string, credential: string): Promise<SettingsSchema>;
  settings(url: string, credential: string): Promise<SettingsState>;
  change(url: string, credential: string, body: { expectedRevision: SettingsRevision | null; changes: SettingChange[] }): Promise<SettingsState>;
  check(url: string, credential: string, body: { changes: SettingChange[] }): Promise<CheckAnswer>;
  reset(url: string, credential: string, body: ResetRequest): Promise<SettingsState>;
  evaluate(url: string, credential: string, body: EvaluateRequest): Promise<EvaluateAnswer>;
}

export type GameSettingsStatus = "idle" | "loading" | "ready" | "saving" | "saved" | "signedOut" | "error";

/** A failed call: the HTTP status and the body the server answered with. */
export type Failure = Error & { status?: number; body?: unknown };

function withStatus(failure: unknown): Failure {
  const response = axios.isAxiosError(failure) ? failure.response : undefined;
  return Object.assign(new Error(failure instanceof Error ? failure.message : "Request failed"), { status: response?.status, body: response?.data });
}

/** Runs an admin request; a failure is thrown as a {@link Failure}. */
export async function call<T>(request: () => Promise<{ data: T }>): Promise<T> {
  try {
    return (await request()).data;
  } catch (failure) {
    throw withStatus(failure);
  }
}

const axiosHttp: GameSettingsHttp = {
  schema: (url, credential) => call(() => axios.get<SettingsSchema>(url, { headers: adminHeaders(credential) })),
  settings: (url, credential) => call(() => axios.get<SettingsState>(url, { headers: adminHeaders(credential) })),
  change: (url, credential, body) => call(() => axios.patch<SettingsState>(url, body, { headers: adminHeaders(credential) })),
  check: (url, credential, body) => call(() => axios.post<CheckAnswer>(url, body, { headers: adminHeaders(credential) })),
  reset: (url, credential, body) => call(() => axios.post<SettingsState>(url, body, { headers: adminHeaders(credential) })),
  evaluate: (url, credential, body) => call(() => axios.post<EvaluateAnswer>(url, body, { headers: adminHeaders(credential) })),
};

/** Milliseconds after the last edit before the edits are checked. */
export const CHECK_DELAY_MS = 400;
/** Milliseconds between two reads of the settings while the tab is shown. */
export const POLL_MS = 10000;

export interface UseGameSettingsOptions {
  managerUrl?: string;
  http?: GameSettingsHttp;
  /** Where the credential the admin page signed in with is kept (an admin key, or the signed in account). */
  storage?: KeyStorage | null;
}

export function defaultStorage(): KeyStorage | null {
  try {
    return typeof sessionStorage === "undefined" ? null : sessionStorage;
  } catch {
    return null;
  }
}

/** The errors of a refused change, as the server lists them. */
export const errorsOf = (body: unknown): SettingError[] => {
  const errors = (body as { errors?: unknown } | null)?.errors;
  return Array.isArray(errors) ? errors.filter((entry): entry is SettingError => typeof entry?.key === "string" && typeof entry?.message === "string") : [];
};

const byKey = (errors: SettingError[]): Record<string, string> => Object.fromEntries(errors.map((entry) => [entry.key, entry.message]));

const pointsOf = (list: unknown): FormulaPoint[] =>
  Array.isArray(list) ? list.filter((point): point is FormulaPoint => typeof point?.output === "number" && typeof point?.inputs === "object" && point.inputs !== null) : [];

const samplesOf = (body: unknown): Record<string, FormulaPoint[]> => {
  const samples = (body as { samples?: unknown } | null)?.samples;
  if (!Array.isArray(samples)) return {};
  return Object.fromEntries(samples.filter((entry) => typeof entry?.key === "string").map((entry: FormulaSamples) => [entry.key, pointsOf(entry.points)]));
};

const without = <T>(record: Record<string, T>, keys: Iterable<string>): Record<string, T> => {
  const copy = { ...record };
  for (const key of keys) delete copy[key];
  return copy;
};

/** Keys whose value is not the same in the two sets of values. */
function changedKeys(before: Record<string, SettingValue>, after: Record<string, SettingValue>): Set<string> {
  const keys = new Set([...Object.keys(before), ...Object.keys(after)]);
  return new Set([...keys].filter((key) => before[key] !== after[key]));
}

/**
 * The Rules tab: the schema and values of every game setting, the edits not saved yet (checked by the server as they are typed),
 * saving them all at once against the revision they were made on, resets, and a poll that notices changes made elsewhere.
 */
export function useGameSettings(options: UseGameSettingsOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/gameplay`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<GameSettingsStatus>("idle");
  /** `unavailable`, `invalidKey`, or `revisionChanged` when someone else saved first. */
  const error = shallowRef<string | null>(null);
  const schema = shallowRef<SettingsSchema | null>(null);
  const values = shallowRef<Record<string, SettingValue>>({});
  const defaults = shallowRef<Record<string, SettingValue>>({});
  const revision = shallowRef<SettingsRevision | null>(null);
  /** Edits not saved yet, by key. */
  const pending = shallowRef<Record<string, SettingValue>>({});
  /** What the server said is wrong with an edit, by key. */
  const fieldErrors = shallowRef<Record<string, string>>({});
  /** Keys with an edit here whose value someone else changed on the server meanwhile. */
  const conflictKeys = shallowRef<ReadonlySet<string>>(new Set());
  /** A few runs of each formula edit, from the last check. */
  const samples = shallowRef<Record<string, FormulaPoint[]>>({});

  function credential(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  /** Notes why a call failed. True when the credential was refused, which signs the tab out. */
  function failWith(failure: unknown): boolean {
    const code = (failure as Failure).status;
    if (isRejected(code)) {
      status.value = "signedOut";
      error.value = "invalidKey";
      return true;
    }
    error.value = "unavailable";
    return false;
  }

  /** Takes values from the server. Keys with an edit here that changed there become conflicts. */
  function take(state: SettingsState) {
    const changed = changedKeys(values.value, state.values);
    const conflicts = new Set(conflictKeys.value);
    for (const key of changed) if (key in pending.value) conflicts.add(key);
    values.value = { ...state.values };
    defaults.value = { ...state.defaults };
    revision.value = state.revision;
    conflictKeys.value = conflicts;
  }

  /** Takes values the server answered with elsewhere (a preset applied, an import); edits here stay, and those that clash become conflicts. */
  function accept(state: SettingsState) {
    take(state);
    if (status.value === "saved") status.value = "ready";
  }

  /** Takes the answer of a save or a reset: the keys it covered are no longer edits. */
  function settle(state: SettingsState, keys: Iterable<string>) {
    const settled = [...keys];
    pending.value = without(pending.value, settled);
    fieldErrors.value = without(fieldErrors.value, settled);
    samples.value = without(samples.value, settled);
    values.value = { ...state.values };
    defaults.value = { ...state.defaults };
    revision.value = state.revision;
    conflictKeys.value = new Set([...conflictKeys.value].filter((key) => !settled.includes(key)));
  }

  async function load(): Promise<void> {
    const who = credential();
    if (!who) return;
    status.value = "loading";
    error.value = null;
    try {
      const [described, state] = await Promise.all([http.schema(`${base}/schema`, who), http.settings(`${base}/settings`, who)]);
      schema.value = { categories: described.categories ?? [], settings: described.settings ?? [] };
      take(state);
      status.value = "ready";
    } catch (failure) {
      if (!failWith(failure)) status.value = "error";
    }
  }

  // ---- checking edits as they are typed

  let checkTimer: ReturnType<typeof setTimeout> | null = null;
  let checkRound = 0;

  function cancelCheck() {
    if (checkTimer) clearTimeout(checkTimer);
    checkTimer = null;
  }

  const changesOf = (edits: Record<string, SettingValue>): SettingChange[] => Object.entries(edits).map(([key, value]) => ({ key, value }));

  async function check(): Promise<void> {
    checkTimer = null;
    const round = ++checkRound;
    const changes = changesOf(pending.value);
    if (changes.length === 0) {
      fieldErrors.value = {};
      samples.value = {};
      return;
    }
    const who = credential();
    if (!who) return;
    try {
      const answer = await http.check(`${base}/settings/check`, who, { changes });
      // A later edit started another check: this answer is about edits that are gone.
      if (round === checkRound) {
        fieldErrors.value = byKey(errorsOf(answer));
        samples.value = samplesOf(answer);
      }
    } catch (failure) {
      if ((failure as Failure).status === 400 && round === checkRound) fieldErrors.value = byKey(errorsOf((failure as Failure).body));
      else failWith(failure);
    }
  }

  function scheduleCheck() {
    cancelCheck();
    checkTimer = setTimeout(() => void check(), CHECK_DELAY_MS);
  }

  /** Changes a setting here; it is saved with the others. Going back to the saved value is no edit. */
  function edit(key: string, value: SettingValue) {
    if (values.value[key] === value) {
      pending.value = without(pending.value, [key]);
      fieldErrors.value = without(fieldErrors.value, [key]);
      samples.value = without(samples.value, [key]);
      conflictKeys.value = new Set([...conflictKeys.value].filter((entry) => entry !== key));
    } else {
      pending.value = { ...pending.value, [key]: value };
    }
    if (status.value === "saved") status.value = "ready";
    scheduleCheck();
  }

  /** Drops the edit of a key someone else changed, showing what the server has now. */
  function takeServerValue(key: string) {
    edit(key, values.value[key]);
  }

  function discard() {
    cancelCheck();
    checkRound++;
    pending.value = {};
    fieldErrors.value = {};
    samples.value = {};
    conflictKeys.value = new Set();
    if (error.value === "revisionChanged") error.value = null;
  }

  // ---- running a formula for the calculator and the curve

  /**
   * Runs a formula on the server; changes nothing. Errors in the formula come back in `errors` (also when refused with 400). Null when
   * the call failed otherwise; a refused credential signs the tab out.
   */
  async function evaluate(request: EvaluateRequest): Promise<EvaluateAnswer | null> {
    const who = credential();
    if (!who) return null;
    try {
      const answer = await http.evaluate(`${base}/settings/evaluate`, who, request);
      return { errors: errorsOf(answer), outputs: pointsOf(answer?.outputs) };
    } catch (failure) {
      const { status: code, body } = failure as Failure;
      if (code === 400) return { errors: errorsOf(body), outputs: [] };
      if (isRejected(code)) failWith(failure);
      return null;
    }
  }

  // ---- saving and resetting

  /** Someone else saved first: their values are read again, the edits here stay, and those that clash become conflicts. */
  async function reloadAfterConflict(who: string) {
    error.value = "revisionChanged";
    try {
      take(await http.settings(`${base}/settings`, who));
    } catch (failure) {
      failWith(failure);
    }
  }

  /** Saves every edit at once, against the revision they were made on. True when saved. */
  async function save(): Promise<boolean> {
    const who = credential();
    const changes = changesOf(pending.value);
    if (!who || changes.length === 0 || hasErrors.value) return false;
    cancelCheck();
    status.value = "saving";
    error.value = null;
    try {
      const state = await http.change(`${base}/settings`, who, { expectedRevision: revision.value, changes });
      settle(state, changes.map((change) => change.key));
      status.value = "saved";
      return true;
    } catch (failure) {
      status.value = "ready";
      const { status: code, body } = failure as Failure;
      if (code === 400) fieldErrors.value = byKey(errorsOf(body));
      else if (code === 409) await reloadAfterConflict(who);
      else failWith(failure);
      return false;
    }
  }

  async function reset(request: Omit<ResetRequest, "expectedRevision">, keys: () => string[]): Promise<boolean> {
    const who = credential();
    if (!who) return false;
    error.value = null;
    try {
      const state = await http.reset(`${base}/settings/reset`, who, { expectedRevision: revision.value, ...request });
      settle(state, keys());
      return true;
    } catch (failure) {
      if ((failure as Failure).status === 409) await reloadAfterConflict(who);
      else failWith(failure);
      return false;
    }
  }

  /** Puts one setting back to its default on the server; an edit of it here goes. */
  const resetKey = (key: string) => reset({ keys: [key] }, () => [key]);

  /** Puts every setting of a category back to its default on the server; edits of them here go. */
  const resetCategory = (category: string) =>
    reset({ category }, () => (schema.value?.settings ?? []).filter((setting) => setting.category === category).map((setting) => setting.key));

  // ---- noticing changes made elsewhere

  let pollTimer: ReturnType<typeof setInterval> | null = null;

  async function poll(): Promise<void> {
    const who = credential();
    if (!who || status.value === "saving" || status.value === "loading" || !schema.value) return;
    try {
      const state = await http.settings(`${base}/settings`, who);
      if (state.revision !== revision.value) take(state);
    } catch (failure) {
      // A poll that fails now and then says nothing; one refused signs the tab out.
      if (isRejected((failure as Failure).status)) failWith(failure);
    }
  }

  function startPolling() {
    stopPolling();
    pollTimer = setInterval(() => void poll(), POLL_MS);
  }

  function stopPolling() {
    if (pollTimer) clearInterval(pollTimer);
    pollTimer = null;
  }

  if (getCurrentScope()) {
    onScopeDispose(() => {
      stopPolling();
      cancelCheck();
    });
  }

  // ---- derived

  /** What a field shows: the edit when there is one, else the saved value. */
  const valueOf = (key: string): SettingValue | undefined => (key in pending.value ? pending.value[key] : values.value[key]);

  /** The settings of each category, in the order the schema has them. */
  const byCategory = computed(() => {
    const groups = new Map<string, SettingSchema[]>((schema.value?.categories ?? []).map((category) => [category, []]));
    for (const setting of schema.value?.settings ?? []) {
      const group = groups.get(setting.category);
      if (group) group.push(setting);
      else groups.set(setting.category, [setting]);
    }
    return groups;
  });

  /** Keys whose value (the edit, when there is one) is not the default. */
  const changedFromDefault = computed(() => {
    const changed = new Set<string>();
    for (const setting of schema.value?.settings ?? []) {
      const fallback = setting.key in defaults.value ? defaults.value[setting.key] : setting.default;
      const value = valueOf(setting.key);
      if (value !== undefined && value !== fallback) changed.add(setting.key);
    }
    return changed;
  });

  const pendingCount = computed(() => Object.keys(pending.value).length);
  const hasErrors = computed(() => Object.keys(fieldErrors.value).length > 0);

  return {
    status,
    error,
    schema,
    values,
    defaults,
    revision,
    pending,
    fieldErrors,
    conflictKeys,
    samples,
    byCategory,
    changedFromDefault,
    pendingCount,
    hasErrors,
    valueOf,
    credential,
    accept,
    load,
    edit,
    takeServerValue,
    discard,
    evaluate,
    save,
    resetKey,
    resetCategory,
    poll,
    startPolling,
    stopPolling,
  };
}

export type GameSettings = ReturnType<typeof useGameSettings>;
