import { beforeEach, describe, expect, it } from "vitest";
import {
  KEEP_KEY_STORAGE,
  REJOIN_GIVE_UP_MS,
  parseLifeResumed,
  parseServerRestarting,
  readKeepKey,
  rejoinDelayMs,
  resumeNoticeOf,
  shouldKeepTrying,
} from "./lifeKeeping";

function memory(initial: Record<string, string> = {}) {
  const data = new Map(Object.entries(initial));
  return { getItem: (key: string) => data.get(key) ?? null, setItem: (key: string, value: string) => void data.set(key, value), data };
}

beforeEach(() => {
  localStorage.clear();
});

describe("the key of this device", () => {
  it("is made once, base64url, and kept", () => {
    const storage = memory();
    const first = readKeepKey(storage, (bytes) => bytes.fill(7));

    expect(first).toMatch(/^[A-Za-z0-9_-]{43}$/);
    expect(readKeepKey(storage, (bytes) => bytes.fill(9))).toBe(first);
    expect(storage.data.get(KEEP_KEY_STORAGE)).toBe(first);
  });

  it("is made again when what is kept is not a key", () => {
    const storage = memory({ [KEEP_KEY_STORAGE]: "not a key" });

    expect(readKeepKey(storage, (bytes) => bytes.fill(1))).toMatch(/^[A-Za-z0-9_-]{43}$/);
  });

  it("is none when the browser keeps nothing", () => {
    const refusing = {
      getItem: () => null,
      setItem: () => {
        throw new Error("blocked");
      },
    };

    expect(readKeepKey(refusing)).toBeNull();
    // Pass an explicit empty storage instead of undefined (which falls back to globalThis.localStorage,
    // shared across specs via the Node 26 MemoryStorage setup file).
    expect(readKeepKey({ getItem: () => null, setItem: () => {} })).toBeNull();
  });
});

describe("what the server says", () => {
  it("reads whether a life was kept when the server restarts", () => {
    expect(parseServerRestarting({ kept: true })).toEqual({ kept: true });
    expect(parseServerRestarting({})).toEqual({ kept: false });
    expect(parseServerRestarting(null)).toEqual({ kept: false });
  });

  it("reads the life that came back, and nothing else", () => {
    expect(parseLifeResumed({ score: 240, perks: 3 })).toEqual({ score: 240, perks: 3 });
    expect(parseLifeResumed({ score: 240 })).toEqual({ score: 240, perks: 0 });
    expect(parseLifeResumed({ score: "x" })).toBeNull();
    expect(parseLifeResumed({ score: -1 })).toBeNull();
  });
});

describe("getting back in", () => {
  it("waits longer between tries, and longer first after a restart", () => {
    const delays = [0, 1, 2, 3, 4, 5, 6, 20].map((attempt) => rejoinDelayMs(attempt));

    expect(delays).toEqual([...delays].sort((a, b) => a - b));
    expect(rejoinDelayMs(0, true)).toBeGreaterThan(rejoinDelayMs(0));
    expect(rejoinDelayMs(50)).toBe(30_000);
  });

  it("stops after a few minutes", () => {
    expect(shouldKeepTrying(0)).toBe(true);
    expect(shouldKeepTrying(REJOIN_GIVE_UP_MS)).toBe(false);
  });

  it("says what came back, or once that nothing could, or nothing when nothing was expected", () => {
    expect(resumeNoticeOf({ score: 240, perks: 3 }, true)).toEqual({ kind: "back", score: 240, perks: 3 });
    expect(resumeNoticeOf(null, true)).toEqual({ kind: "fresh" });
    expect(resumeNoticeOf(null, false)).toBeNull();
  });
});
