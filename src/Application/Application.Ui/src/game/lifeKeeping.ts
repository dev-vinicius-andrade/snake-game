/**
 * A life in keeping, as the page sees it (docs/GAME_DESIGN.md, 5c): the device key that owns a guest's life, what the server says about it, and how
 * long to wait between tries to get back in. The life itself never reaches the page: only the server holds it.
 */

/** Where the device key is kept. */
export const KEEP_KEY_STORAGE = "snake.keepKey";

/** Waits between tries to get back in, in milliseconds: soon at first, then less often. */
export const REJOIN_DELAYS_MS = [1_500, 3_000, 5_000, 10_000, 20_000, 30_000] as const;

/** After this long trying, the page stops and offers a button instead of trying for ever. */
export const REJOIN_GIVE_UP_MS = 3 * 60_000;

/** After the server says it is restarting, the first try waits this long: it is not back yet. */
export const RESTART_FIRST_WAIT_MS = 5_000;

export interface KeepKeyStorage {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
}

const KEY_PATTERN = /^[A-Za-z0-9_-]{22,128}$/;

function randomKey(random: (bytes: Uint8Array) => Uint8Array): string {
  const bytes = random(new Uint8Array(32));
  let text = "";
  bytes.forEach((byte) => (text += String.fromCharCode(byte)));
  return btoa(text).replace(/\+/g, "-").replace(/\//g, "_").replace(/=+$/, "");
}

/**
 * The key of this device: made once (32 random bytes, base64url) and kept. Null when the browser keeps nothing (a private window that refuses storage):
 * then a guest's life is not kept, as before.
 */
export function readKeepKey(
  storage: KeepKeyStorage | undefined = globalThis.localStorage,
  random: (bytes: Uint8Array) => Uint8Array = (bytes) => globalThis.crypto.getRandomValues(bytes)
): string | null {
  try {
    if (!storage) return null;
    const kept = storage.getItem(KEEP_KEY_STORAGE);
    if (kept && KEY_PATTERN.test(kept)) return kept;
    const made = randomKey(random);
    storage.setItem(KEEP_KEY_STORAGE, made);
    return storage.getItem(KEEP_KEY_STORAGE) === made ? made : null;
  } catch {
    return null;
  }
}

export interface ResumedLife {
  score: number;
  perks: number;
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null;

/** `ServerRestarting { kept }`: whether the life was put into keeping. */
export function parseServerRestarting(raw: unknown): { kept: boolean } {
  return { kept: isRecord(raw) && raw.kept === true };
}

/** `LifeResumed { score, perks }`, or null for anything else. */
export function parseLifeResumed(raw: unknown): ResumedLife | null {
  if (!isRecord(raw)) return null;
  const { score, perks } = raw;
  if (typeof score !== "number" || !Number.isFinite(score) || score < 0) return null;
  return { score: Math.round(score), perks: typeof perks === "number" && Number.isFinite(perks) && perks > 0 ? Math.round(perks) : 0 };
}

/** How long to wait before try number `attempt` (0 is the first). */
export function rejoinDelayMs(attempt: number, afterRestart = false): number {
  if (attempt <= 0) return afterRestart ? RESTART_FIRST_WAIT_MS : REJOIN_DELAYS_MS[0];
  return REJOIN_DELAYS_MS[Math.min(attempt, REJOIN_DELAYS_MS.length - 1)];
}

/** Whether there is still time to try again, `elapsedMs` after the first try. */
export function shouldKeepTrying(elapsedMs: number): boolean {
  return elapsedMs < REJOIN_GIVE_UP_MS;
}

export type ResumeNotice =
  | { kind: "back"; score: number; perks: number }
  | { kind: "fresh" }
  | { kind: "restarting"; kept: boolean };

/** What to tell the player once it is back in: what came back, or once that nothing could. */
export function resumeNoticeOf(resumed: ResumedLife | null, expected: boolean): ResumeNotice | null {
  if (resumed) return { kind: "back", score: resumed.score, perks: resumed.perks };
  return expected ? { kind: "fresh" } : null;
}
