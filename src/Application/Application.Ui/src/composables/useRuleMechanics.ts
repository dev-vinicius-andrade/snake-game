import axios from "axios";
import { getCurrentScope, onScopeDispose, shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { emptyRuleOptions, ruleFrom, ruleOptionsFrom, toRuleBody, type RuleMechanic, type RuleMechanicOptions, type RuleStatus } from "@/game/ruleMechanics";
import { adminHeaders } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";
import type { EvaluateAnswer, EvaluateRequest, FormulaPoint } from "./useGameSettings";

/** A failure carries the HTTP status in `status` and what the server answered in `data`. */
export interface RuleMechanicsHttp {
  get(url: string, credential: string): Promise<unknown>;
  put(url: string, credential: string, body: unknown): Promise<unknown>;
  post(url: string, credential: string, body?: unknown): Promise<unknown>;
  delete(url: string, credential: string): Promise<void>;
}

export type RuleMechanicsStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

/** What a call came to. `invalid`: the server listed `problems`; `stale`: someone else changed the rule first (409). */
export type RuleMechanicOutcome = "done" | "invalid" | "stale" | "notFound" | "serverUnreachable" | "signedOut" | "unavailable";

export interface RuleMechanicResult {
  outcome: RuleMechanicOutcome;
  problems: string[];
  /** The rule as saved, after a save or a change of status that went through. */
  rule?: RuleMechanic;
}

/** Milliseconds after the last change of the form before the rule is checked. */
export const RULE_CHECK_DELAY_MS = 400;

function withStatus(failure: unknown): Error & { status?: number; data?: unknown } {
  const response = axios.isAxiosError(failure) ? failure.response : undefined;
  return Object.assign(new Error(failure instanceof Error ? failure.message : "Request failed"), { status: response?.status, data: response?.data });
}

async function guarded<T>(call: () => Promise<T>): Promise<T> {
  try {
    return await call();
  } catch (failure) {
    throw withStatus(failure);
  }
}

const axiosHttp: RuleMechanicsHttp = {
  get: (url, credential) => guarded(async () => (await axios.get(url, { headers: adminHeaders(credential) })).data),
  put: (url, credential, body) => guarded(async () => (await axios.put(url, body, { headers: adminHeaders(credential) })).data),
  post: (url, credential, body) => guarded(async () => (await axios.post(url, body ?? null, { headers: adminHeaders(credential) })).data),
  delete: (url, credential) => guarded(async () => void (await axios.delete(url, { headers: adminHeaders(credential) }))),
};

export interface UseRuleMechanicsOptions {
  managerUrl?: string;
  http?: RuleMechanicsHttp;
  /** Where the admin credential is kept; the one the admin page signed in with. */
  storage?: KeyStorage | null;
}

function defaultStorage(): KeyStorage | null {
  try {
    return typeof sessionStorage === "undefined" ? null : sessionStorage;
  } catch {
    return null;
  }
}

const isObject = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);
const problemsOf = (data: unknown): string[] =>
  isObject(data) && Array.isArray(data.problems) ? data.problems.filter((entry): entry is string => typeof entry === "string") : [];

/** What a failed call means. */
export function ruleOutcomeOf(failure: unknown): RuleMechanicResult {
  const { status, data } = failure as { status?: number; data?: unknown };
  if (status === 401 || status === 403) return { outcome: "signedOut", problems: [] };
  if (status === 400) {
    const problems = problemsOf(data);
    const error = isObject(data) && typeof data.error === "string" ? data.error : "";
    return { outcome: "invalid", problems: problems.length > 0 ? problems : error ? [error] : [] };
  }
  if (status === 404) return { outcome: "notFound", problems: [] };
  if (status === 409) return { outcome: "stale", problems: problemsOf(data) };
  if (status === 502) return { outcome: "serverUnreachable", problems: [] };
  return { outcome: "unavailable", problems: [] };
}

const SIGNED_OUT: RuleMechanicResult = { outcome: "signedOut", problems: [] };

/**
 * The administrator's editor of rule mechanics (docs/RULE_MECHANICS.md): the list with the options of the editor, check, save, status and
 * delete, against `/admin/rule-mechanics` of the manager with the admin page's credential. Any admin makes rules and puts them Live.
 */
export function useRuleMechanics(options: UseRuleMechanicsOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/rule-mechanics`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<RuleMechanicsStatus>("idle");
  /** The outcome of the last list load or quick action (status, delete) that failed, for the page to say. */
  const error = shallowRef<RuleMechanicOutcome | null>(null);
  const rules = shallowRef<RuleMechanic[]>([]);
  const ruleOptions = shallowRef<RuleMechanicOptions>(emptyRuleOptions());

  function key(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  const url = (id: string, rest = "") => `${base}/${encodeURIComponent(id)}${rest}`;
  const body = (rule: RuleMechanic) => toRuleBody(rule, ruleOptions.value);

  function fail(failure: unknown): RuleMechanicResult {
    const result = ruleOutcomeOf(failure);
    if (result.outcome === "signedOut") status.value = "signedOut";
    return result;
  }

  async function load(): Promise<void> {
    const credential = key();
    if (!credential) return;
    status.value = "loading";
    error.value = null;
    try {
      const data = await http.get(base, credential);
      if (!isObject(data) || !Array.isArray(data.rules)) throw new Error("Unexpected answer");
      rules.value = data.rules.map(ruleFrom).filter((rule): rule is RuleMechanic => rule !== null);
      ruleOptions.value = ruleOptionsFrom(data.options);
      status.value = "ready";
    } catch (failure) {
      const result = fail(failure);
      if (result.outcome !== "signedOut") {
        status.value = "error";
        error.value = result.outcome;
      }
    }
  }

  /** Asks the server what is wrong with the rule, each problem as "path: message". Nothing is saved. */
  async function check(rule: RuleMechanic): Promise<RuleMechanicResult> {
    const credential = key();
    if (!credential) return SIGNED_OUT;
    try {
      return { outcome: "done", problems: problemsOf(await http.post(`${base}/check`, credential, body(rule))) };
    } catch (failure) {
      return fail(failure);
    }
  }

  /** Creates the rule, or replaces the one with its id. The list is loaded again after. */
  async function save(rule: RuleMechanic): Promise<RuleMechanicResult> {
    const credential = key();
    if (!credential) return SIGNED_OUT;
    const sent = body(rule);
    let saved: RuleMechanic | null;
    try {
      const data = await http.put(url(sent.id), credential, sent);
      saved = ruleFrom(isObject(data) ? data.rule : null);
    } catch (failure) {
      return fail(failure);
    }
    await load();
    return { outcome: "done", problems: [], ...(saved ? { rule: saved } : {}) };
  }

  async function quick(call: (credential: string) => Promise<unknown>): Promise<RuleMechanicResult> {
    const credential = key();
    if (!credential) return SIGNED_OUT;
    error.value = null;
    try {
      await call(credential);
    } catch (failure) {
      const result = fail(failure);
      error.value = result.outcome;
      return result;
    }
    await load();
    return { outcome: "done", problems: [] };
  }

  /** Puts the rule Off, Trial or Live. */
  /**
   * Runs one expression of a rule for the calculator, through `POST /admin/rule-mechanics/evaluate` (inputs left out take their sample value). A
   * sweep runs it once per point. Problems come back as errors of the field; null when signed out.
   */
  async function evaluate(trigger: string, request: EvaluateRequest): Promise<EvaluateAnswer | null> {
    const credential = key();
    if (!credential) return null;
    const runs = sweepInputs(request);
    const outputs: FormulaPoint[] = [];
    for (const inputs of runs) {
      try {
        const data = await http.post(`${base}/evaluate`, credential, { trigger, expression: request.expression ?? "", inputs });
        const value = isObject(data) && typeof data.value === "number" ? data.value : NaN;
        if (Number.isFinite(value)) outputs.push({ inputs, output: value });
      } catch (failure) {
        const result = fail(failure);
        if (result.outcome === "signedOut") return null;
        return { errors: result.problems.map((message) => ({ key: request.key, message })), outputs: [] };
      }
    }
    return { errors: [], outputs };
  }

  const setStatus = (id: string, next: RuleStatus) => quick((credential) => http.put(url(id, "/status"), credential, { status: next }));

  const remove = (id: string) => quick((credential) => http.delete(url(id), credential));

  return { status, error, rules, options: ruleOptions, load, check, evaluate, save, setStatus, remove };
}

/**
 * The check of the form as it is edited: a moment after the last change the rule is checked, and its problems kept. An answer that comes after
 * a newer check started is dropped.
 */
export function useRuleCheck(check: (rule: RuleMechanic) => Promise<RuleMechanicResult>, delayMs = RULE_CHECK_DELAY_MS) {
  const problems = shallowRef<string[]>([]);
  /** A check is waiting or on its way. */
  const checking = shallowRef(false);
  /** A check that did not come to problems (signed out, server away). */
  const outcome = shallowRef<RuleMechanicOutcome | null>(null);
  let timer: ReturnType<typeof setTimeout> | null = null;
  let round = 0;

  async function run(rule: RuleMechanic) {
    timer = null;
    const mine = ++round;
    const answer = await check(rule);
    if (mine !== round) return;
    checking.value = false;
    outcome.value = answer.outcome === "done" ? null : answer.outcome;
    problems.value = answer.outcome === "done" || answer.outcome === "invalid" ? answer.problems : [];
  }

  function schedule(rule: RuleMechanic) {
    if (timer) clearTimeout(timer);
    round++;
    checking.value = true;
    const copy: RuleMechanic = JSON.parse(JSON.stringify(rule));
    timer = setTimeout(() => void run(copy), delayMs);
  }

  function cancel() {
    if (timer) clearTimeout(timer);
    timer = null;
    round++;
    checking.value = false;
  }

  /** Shows these problems (a refused save's) until the next check. */
  function set(next: string[]) {
    cancel();
    problems.value = next;
  }

  if (getCurrentScope()) onScopeDispose(cancel);

  return { problems, checking, outcome, schedule, cancel, set };
}

/** The inputs of each run of a calculator request: one run, or one per point of its sweep (at most 50). */
export function sweepInputs(request: EvaluateRequest): Record<string, number>[] {
  const sweep = request.sweep;
  if (!sweep || sweep.points < 2) return [{ ...request.inputs }];
  const points = Math.min(50, Math.floor(sweep.points));
  return Array.from({ length: points }, (_, index) => ({
    ...request.inputs,
    [sweep.input]: sweep.from + ((sweep.to - sweep.from) * index) / (points - 1),
  }));
}
