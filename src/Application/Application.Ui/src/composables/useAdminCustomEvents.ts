import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import {
  DEFAULT_OPTIONS,
  costFrom,
  optionsFrom,
  recipeFrom,
  toRequestBody,
  type CustomEventCost,
  type CustomEventOptions,
  type CustomEventRecipe,
  type CustomEventStatus,
} from "@/game/customEventForm";
import { adminHeaders } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";

/** One recipe of the list, with what the server says it costs. */
export interface CustomEventListing {
  event: CustomEventRecipe;
  cost: CustomEventCost;
}

/** A failure carries the HTTP status in `status` and what the server answered in `data`. */
export interface CustomEventsHttp {
  get(url: string, credential: string): Promise<unknown>;
  put(url: string, credential: string, body: unknown): Promise<unknown>;
  post(url: string, credential: string, body?: unknown): Promise<unknown>;
  delete(url: string, credential: string): Promise<void>;
}

export type CustomEventsStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

/**
 * What a call came to. `invalid`: the server listed `problems`; `ownerOnly`: only the owner (with the admin key) can put an event Live or
 * change a Live one; `notNow`: the event cannot start in that room now; `signedOut`: the credential was refused.
 */
export type CustomEventOutcome = "done" | "invalid" | "ownerOnly" | "notFound" | "notNow" | "serverUnreachable" | "signedOut" | "unavailable";

export interface CustomEventResult {
  outcome: CustomEventOutcome;
  problems: string[];
}

export interface CustomEventCheck {
  problems: string[];
  cost: CustomEventCost | null;
}

function withStatus(failure: unknown): Error & { status?: number; data?: unknown } {
  const response = axios.isAxiosError(failure) ? failure.response : undefined;
  return Object.assign(new Error(failure instanceof Error ? failure.message : "Request failed"), { status: response?.status, data: response?.data });
}

const axiosHttp: CustomEventsHttp = {
  async get(url, credential) {
    try {
      return (await axios.get(url, { headers: adminHeaders(credential) })).data;
    } catch (failure) {
      throw withStatus(failure);
    }
  },
  async put(url, credential, body) {
    try {
      return (await axios.put(url, body, { headers: adminHeaders(credential) })).data;
    } catch (failure) {
      throw withStatus(failure);
    }
  },
  async post(url, credential, body) {
    try {
      return (await axios.post(url, body ?? null, { headers: adminHeaders(credential) })).data;
    } catch (failure) {
      throw withStatus(failure);
    }
  },
  async delete(url, credential) {
    try {
      await axios.delete(url, { headers: adminHeaders(credential) });
    } catch (failure) {
      throw withStatus(failure);
    }
  },
};

export interface UseAdminCustomEventsOptions {
  managerUrl?: string;
  http?: CustomEventsHttp;
  /** Where the admin key is kept; the one the admin page signed in with. */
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

/** What a failed call means. A 403 that says `ownerOnly` is the owner rule, any other 401 or 403 a refused credential. */
export function outcomeOf(failure: unknown): CustomEventResult {
  const { status, data } = failure as { status?: number; data?: unknown };
  if (status === 403 && isObject(data) && data.error === "ownerOnly") return { outcome: "ownerOnly", problems: [] };
  if (status === 401 || status === 403) return { outcome: "signedOut", problems: [] };
  if (status === 400) {
    const problems = problemsOf(data);
    const error = isObject(data) && typeof data.error === "string" ? data.error : "";
    return { outcome: "invalid", problems: problems.length > 0 ? problems : error ? [error] : [] };
  }
  if (status === 404) return { outcome: "notFound", problems: [] };
  if (status === 409) return { outcome: "notNow", problems: [] };
  if (status === 502) return { outcome: "serverUnreachable", problems: [] };
  return { outcome: "unavailable", problems: [] };
}

const DONE: CustomEventResult = { outcome: "done", problems: [] };

/**
 * The administrator's editor of custom world events (docs/CUSTOM_EVENTS.md, section 4): the list with costs, check, save, status, delete,
 * and start now in a room. Any admin makes and tries events; only the owner (with the admin key) puts one Live or changes a Live one.
 */
export function useAdminCustomEvents(options: UseAdminCustomEventsOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/custom-events`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<CustomEventsStatus>("idle");
  /** The outcome of the last list load or quick action (status, delete) that failed, for the page to say. */
  const error = shallowRef<CustomEventOutcome | null>(null);
  const entries = shallowRef<CustomEventListing[]>([]);
  const isOwner = shallowRef(false);
  const eventOptions = shallowRef<CustomEventOptions>(DEFAULT_OPTIONS);

  function key(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  const url = (id: string, rest = "") => `${base}/${encodeURIComponent(id)}${rest}`;

  /** Notes a failure; a refused credential signs the editor out. */
  function fail(failure: unknown): CustomEventResult {
    const result = outcomeOf(failure);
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
      if (!isObject(data) || !Array.isArray(data.events)) throw new Error("Unexpected answer");
      entries.value = data.events.filter(isObject).flatMap((entry): CustomEventListing[] => {
        const recipe = recipeFrom(entry.event);
        return recipe ? [{ event: recipe, cost: costFrom(entry.cost) ?? { objects: 0, snapshotBytes: 0, danger: 0 } }] : [];
      });
      isOwner.value = data.isOwner === true;
      eventOptions.value = optionsFrom(data.options);
      status.value = "ready";
    } catch (failure) {
      const result = fail(failure);
      if (result.outcome !== "signedOut") {
        status.value = "error";
        error.value = result.outcome;
      }
    }
  }

  /** Asks the server whether the recipe would be accepted, and what it costs. Nothing is saved. */
  async function check(recipe: CustomEventRecipe): Promise<CustomEventCheck | CustomEventResult> {
    const credential = key();
    if (!credential) return { outcome: "signedOut", problems: [] };
    try {
      const data = await http.post(`${base}/check`, credential, toRequestBody(recipe));
      return { problems: problemsOf(data), cost: costFrom(isObject(data) ? data.cost : null) };
    } catch (failure) {
      return fail(failure);
    }
  }

  /** Creates the recipe, or replaces the one with its id. The list is loaded again after. */
  async function save(recipe: CustomEventRecipe): Promise<CustomEventResult> {
    const credential = key();
    if (!credential) return { outcome: "signedOut", problems: [] };
    const body = toRequestBody(recipe);
    try {
      await http.put(url(body.id), credential, body);
    } catch (failure) {
      return fail(failure);
    }
    await load();
    return DONE;
  }

  async function quick(call: (credential: string) => Promise<unknown>): Promise<CustomEventResult> {
    const credential = key();
    if (!credential) return { outcome: "signedOut", problems: [] };
    error.value = null;
    try {
      await call(credential);
    } catch (failure) {
      const result = fail(failure);
      error.value = result.outcome;
      return result;
    }
    await load();
    return DONE;
  }

  /** Puts the recipe Off, Trial or Live. */
  const setStatus = (id: string, next: CustomEventStatus) => quick((credential) => http.put(url(id, "/status"), credential, { status: next }));

  const remove = (id: string) => quick((credential) => http.delete(url(id), credential));

  /** Starts the event now in a room, to try it. `notNow`: off in that room, nobody in it, or already going. */
  async function startNow(id: string, roomId: string): Promise<CustomEventResult> {
    const credential = key();
    if (!credential) return { outcome: "signedOut", problems: [] };
    try {
      await http.post(url(id, `/start/${encodeURIComponent(roomId)}`), credential);
    } catch (failure) {
      return fail(failure);
    }
    return DONE;
  }

  return { status, error, entries, isOwner, options: eventOptions, load, check, save, setStatus, remove, startNow };
}

export const isCheck = (value: CustomEventCheck | CustomEventResult): value is CustomEventCheck => !("outcome" in value);
