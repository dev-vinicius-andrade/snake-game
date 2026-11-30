import axios from "axios";
import { shallowRef } from "vue";
import { resolveManagerUrl } from "@/config/env";
import { adminHeaders, isRejected } from "./adminAuth";
import { ADMIN_KEY_STORAGE_KEY, type KeyStorage } from "./useAdminRooms";

/** A cosmetic as the admin api has it (docs/COSMETICS.md). `names` has only the languages an administrator wrote. */
export interface AdminCosmetic {
  id: string;
  /** `skin`, `glow`, `background`, `eyes`, `trail` or `burst`. Of a cosmetic that exists it cannot change. */
  kind: string;
  price: number;
  /** `#rrggbb` colours. */
  colors: string[];
  step: number;
  enabled: boolean;
  names: Record<string, string>;
  /** How it is drawn, when its kind has more than one way. Null or left out: the plain way. */
  style?: string | null;
  /** The id of the achievement that gives it. Null or left out: it is sold. */
  unlockedBy?: string | null;
  /** When it leaves the shop, for one the manager made for a day. Null or left out: it stays. */
  until?: string | null;
  /** Only one account can own it. */
  unique?: boolean;
}

/** What the manager makes by itself every day (docs/COSMETICS.md, "Drops and uniques"). */
export interface DropSettings {
  enabled: boolean;
  perDay: number;
  hours: number;
  unique: boolean;
}

/** What the manager would make on one day. */
export interface SampleDay {
  day: string;
  cosmetics: AdminCosmetic[];
}

export interface CosmeticsPayload {
  cosmetics: AdminCosmetic[];
  kinds: string[];
  /** The styles each kind has besides its plain one. Left out by an older manager: none. */
  styles?: Record<string, string[]>;
  /** Left out by an older manager, which makes none. */
  drops?: DropSettings;
  /** False when the manager has no database: the cosmetics are the code's and cannot be changed. */
  writable: boolean;
}

/** A failure has the HTTP status in `status`, and what the server said in `serverMessage`. */
export interface CosmeticsHttp {
  get(url: string, adminKey: string): Promise<CosmeticsPayload>;
  put(url: string, adminKey: string, body: unknown): Promise<void>;
  delete(url: string, adminKey: string): Promise<void>;
}

export type CosmeticsStatus = "idle" | "loading" | "ready" | "signedOut" | "error";

function withStatus(failure: unknown): Error & { status?: number; serverMessage?: string } {
  const response = axios.isAxiosError(failure) ? failure.response : undefined;
  const serverMessage = typeof response?.data?.error === "string" ? response.data.error : undefined;
  return Object.assign(new Error(failure instanceof Error ? failure.message : "Request failed"), { status: response?.status, serverMessage });
}

async function asked<T>(call: () => Promise<T>): Promise<T> {
  try {
    return await call();
  } catch (failure) {
    throw withStatus(failure);
  }
}

const axiosHttp: CosmeticsHttp = {
  get: (url, adminKey) => asked(async () => (await axios.get<CosmeticsPayload>(url, { headers: adminHeaders(adminKey) })).data),
  put: (url, adminKey, body) => asked(async () => void (await axios.put(url, body, { headers: adminHeaders(adminKey) }))),
  delete: (url, adminKey) => asked(async () => void (await axios.delete(url, { headers: adminHeaders(adminKey) }))),
};

export interface UseAdminCosmeticsOptions {
  managerUrl?: string;
  http?: CosmeticsHttp;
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

function isPayload(data: unknown): data is CosmeticsPayload {
  const body = data as Partial<CosmeticsPayload> | null;
  return !!body && Array.isArray(body.cosmetics) && Array.isArray(body.kinds) && typeof body.writable === "boolean";
}

/** The colours typed in one field, separated by commas or spaces, as a list. */
export function parseColorList(text: string): string[] {
  return text
    .split(/[\s,;]+/)
    .map((color) => color.trim().toLowerCase())
    .filter((color) => color !== "")
    .map((color) => (color.startsWith("#") ? color : `#${color}`));
}

/** The administrator's editor for the cosmetics of the game: the list, adding and changing one, switching one off, removing one. */
export function useAdminCosmetics(options: UseAdminCosmeticsOptions = {}) {
  const base = `${(options.managerUrl ?? resolveManagerUrl()).replace(/\/+$/, "")}/admin/cosmetics`;
  const http = options.http ?? axiosHttp;
  const storage = options.storage === undefined ? defaultStorage() : options.storage;

  const status = shallowRef<CosmeticsStatus>("idle");
  /** `unavailable`, `invalidKey`, or a code of the server: `invalidId`, `invalidKind`, `invalidPrice`, `invalidColors`, `invalidStep`, `invalidText`, `invalidStyle`, `invalidUnlock`, `readOnly`, `inUse`, `notFound`. */
  const error = shallowRef<string | null>(null);
  const entries = shallowRef<AdminCosmetic[]>([]);
  const kinds = shallowRef<string[]>([]);
  const styles = shallowRef<Record<string, string[]>>({});
  const drops = shallowRef<DropSettings | null>(null);
  const samples = shallowRef<SampleDay[]>([]);
  const writable = shallowRef(true);

  function key(): string | null {
    try {
      return storage?.getItem(ADMIN_KEY_STORAGE_KEY) || null;
    } catch {
      return null;
    }
  }

  /** Notes why a call failed. True when the credential was refused, which signs the editor out. */
  function failWith(failure: unknown): boolean {
    const { status: code, serverMessage } = failure as { status?: number; serverMessage?: string };
    if (isRejected(code)) {
      status.value = "signedOut";
      error.value = "invalidKey";
      return true;
    }
    error.value = serverMessage ?? "unavailable";
    return false;
  }

  async function load(): Promise<void> {
    const credential = key();
    if (!credential) return;
    status.value = "loading";
    error.value = null;
    try {
      const data = await http.get(base, credential);
      if (!isPayload(data)) throw new Error("Unexpected answer");
      entries.value = data.cosmetics;
      kinds.value = data.kinds;
      styles.value = data.styles ?? {};
      drops.value = data.drops ?? null;
      writable.value = data.writable;
      status.value = "ready";
    } catch (failure) {
      if (!failWith(failure)) status.value = "error";
    }
  }

  /** What the manager would make today and in the days after it. Nothing is made by asking. */
  async function loadSamples(days = 7): Promise<void> {
    const credential = key();
    if (!credential) return;
    error.value = null;
    try {
      const data = (await http.get(`${base}/samples?days=${days}`, credential)) as unknown as { days?: unknown };
      samples.value = Array.isArray(data?.days)
        ? data.days.filter((day): day is SampleDay => typeof day?.day === "string" && Array.isArray(day?.cosmetics))
        : [];
    } catch (failure) {
      failWith(failure);
    }
  }

  async function save(entry: AdminCosmetic): Promise<boolean> {
    const credential = key();
    if (!credential) return false;
    error.value = null;
    const names = Object.fromEntries(
      Object.entries(entry.names)
        .filter(([, name]) => name.trim() !== "")
        .map(([locale, name]) => [locale, name.trim()])
    );
    try {
      await http.put(`${base}/${encodeURIComponent(entry.id)}`, credential, {
        kind: entry.kind,
        price: entry.price,
        colors: entry.colors,
        step: entry.step,
        enabled: entry.enabled,
        names,
        style: entry.style || null,
        unlockedBy: entry.unlockedBy?.trim() || null,
      });
    } catch (failure) {
      failWith(failure);
      return false;
    }
    await load();
    return true;
  }

  async function remove(id: string): Promise<boolean> {
    const credential = key();
    if (!credential) return false;
    error.value = null;
    try {
      await http.delete(`${base}/${encodeURIComponent(id)}`, credential);
    } catch (failure) {
      failWith(failure);
      return false;
    }
    await load();
    return true;
  }

  return { status, error, entries, kinds, styles, drops, samples, writable, load, loadSamples, save, remove };
}
