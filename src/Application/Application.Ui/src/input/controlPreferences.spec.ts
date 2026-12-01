import { describe, expect, it } from "vitest";
import {
  LEGACY_KEYS,
  PREFERENCES_KEY,
  applyPatch,
  clampVolume,
  defaultPreferences,
  isDefault,
  loadPreferences,
  newerOf,
  parsePreferences,
  parseRemote,
  readLegacy,
  savePreferences,
  steeringPatch,
  toSynced,
  withRemote,
  type PreferencesStorage,
} from "./controlPreferences";

function memory(initial: Record<string, string> = {}): PreferencesStorage & { data: Record<string, string> } {
  const data = { ...initial };
  return {
    data,
    getItem: (key) => data[key] ?? null,
    setItem: (key, value) => {
      data[key] = value;
    },
  };
}

describe("the defaults", () => {
  it("steer with the keyboard, keep the sound on at half, the details closed and the minimap shown, and have never been changed", () => {
    expect(defaultPreferences()).toEqual({
      version: 1,
      updatedAt: 0,
      steering: "keyboard",
      faceMode: "head",
      sound: { muted: false, volume: 0.5 },
      hud: { details: false, minimap: true },
      device: { cameraId: null },
    });
  });
});

describe("parsePreferences", () => {
  it("keeps what is valid", () => {
    const saved = {
      version: 1,
      updatedAt: 1700000000000,
      steering: "mouse",
      faceMode: "eyes",
      sound: { muted: true, volume: 0.2 },
      hud: { details: true, minimap: false },
      device: { cameraId: "cam-1" },
    };

    expect(parsePreferences(saved)).toEqual(saved);
  });

  it.each([undefined, null, 5, "text", [], true])("gives the defaults for %j", (raw) => {
    expect(parsePreferences(raw)).toEqual(defaultPreferences());
  });

  it("falls back field by field: one odd field never costs the others", () => {
    const parsed = parsePreferences({
      steering: "telepathy",
      faceMode: "eyes",
      updatedAt: "yesterday",
      sound: { muted: "yes", volume: 0.9 },
      hud: { details: true, minimap: 1 },
      device: { cameraId: 7 },
    });

    expect(parsed).toEqual({
      version: 1,
      updatedAt: 0,
      steering: "keyboard",
      faceMode: "eyes",
      sound: { muted: false, volume: 0.9 },
      hud: { details: true, minimap: true },
      device: { cameraId: null },
    });
  });

  it("brings a volume back into 0 to 1, and refuses what is not a number", () => {
    expect(clampVolume(3, 0.5)).toBe(1);
    expect(clampVolume(-2, 0.5)).toBe(0);
    expect(clampVolume(Number.NaN, 0.5)).toBe(0.5);
    expect(clampVolume("loud", 0.5)).toBe(0.5);
    expect(parsePreferences({ sound: { volume: 7 } }).sound.volume).toBe(1);
  });

  it("makes the face mode follow the steering when the player steers with the face", () => {
    expect(parsePreferences({ steering: "eyes", faceMode: "head" }).faceMode).toBe("eyes");
    expect(parsePreferences({ steering: "head", faceMode: "eyes" }).faceMode).toBe("head");
    expect(parsePreferences({ steering: "mouse", faceMode: "eyes" }).faceMode).toBe("eyes");
  });

  it("reads an older or newer version the same way, and says it is the one it knows", () => {
    expect(parsePreferences({ version: 0, steering: "mouse" }).steering).toBe("mouse");
    expect(parsePreferences({ version: 99, steering: "eyes", unknown: { a: 1 } })).toMatchObject({ version: 1, steering: "eyes" });
  });

  it("drops a camera id that is empty or far too long", () => {
    expect(parsePreferences({ device: { cameraId: "" } }).device.cameraId).toBeNull();
    expect(parsePreferences({ device: { cameraId: "x".repeat(600) } }).device.cameraId).toBeNull();
  });

  it("never throws, whatever it is given", () => {
    const hostile = [{ sound: 4, hud: "x", device: [] }, { steering: { toString: 1 } }, Object.create(null), { updatedAt: Infinity }, { updatedAt: -3 }];
    for (const raw of hostile) expect(() => parsePreferences(raw)).not.toThrow();
    expect(parsePreferences({ updatedAt: Infinity }).updatedAt).toBe(0);
  });
});

describe("what goes to the account", () => {
  it("is everything but the device part, which has the camera", () => {
    const synced = toSynced({ ...defaultPreferences(), steering: "eyes", faceMode: "eyes", device: { cameraId: "cam-1" } });

    expect(synced).not.toHaveProperty("device");
    expect(JSON.stringify(synced)).not.toContain("cam-1");
  });

  it("reads what the account sent like any other, and nothing from an empty or undated answer", () => {
    expect(parseRemote({ version: 1, updatedAt: 5, steering: "head", faceMode: "head", sound: { muted: false, volume: 1 }, hud: { details: false, minimap: true } })).toMatchObject({
      steering: "head",
      updatedAt: 5,
    });
    expect(parseRemote(null)).toBeNull();
    expect(parseRemote("")).toBeNull();
    expect(parseRemote({ steering: "head" })).toBeNull();
    expect(parseRemote({ steering: "head", updatedAt: 0 })).toBeNull();
  });

  it("keeps the device's own camera when the account's preferences are put in", () => {
    const local = { ...defaultPreferences(), device: { cameraId: "cam-1" } };

    const merged = withRemote(local, { ...toSynced(defaultPreferences()), steering: "mouse", updatedAt: 9 });

    expect(merged).toMatchObject({ steering: "mouse", updatedAt: 9, device: { cameraId: "cam-1" } });
  });
});

describe("a patch", () => {
  it("changes only what it names, and takes the date it is given", () => {
    const next = applyPatch(defaultPreferences(), { sound: { volume: 0.8 }, hud: { details: true } }, 42);

    expect(next).toMatchObject({ updatedAt: 42, steering: "keyboard", sound: { muted: false, volume: 0.8 }, hud: { details: true, minimap: true } });
  });

  it("cannot put anything odd in", () => {
    const next = applyPatch(defaultPreferences(), { steering: "telepathy" as never, sound: { volume: 9 } }, 1);

    expect(next.steering).toBe("keyboard");
    expect(next.sound.volume).toBe(1);
  });

  it("sets the face mode with the face steering, and leaves it with the others", () => {
    expect(steeringPatch("eyes")).toEqual({ steering: "eyes", faceMode: "eyes" });
    expect(steeringPatch("head")).toEqual({ steering: "head", faceMode: "head" });
    expect(steeringPatch("mouse")).toEqual({ steering: "mouse" });
    expect(steeringPatch("keyboard")).toEqual({ steering: "keyboard" });
  });

  it("is told apart from the defaults only by what the player chose", () => {
    expect(isDefault(defaultPreferences())).toBe(true);
    expect(isDefault({ ...defaultPreferences(), updatedAt: 5, device: { cameraId: "c" } })).toBe(true);
    expect(isDefault(applyPatch(defaultPreferences(), { steering: "mouse" }, 1))).toBe(false);
  });
});

describe("the newer of two copies", () => {
  const local = (steering: "keyboard" | "mouse", updatedAt: number) => applyPatch(defaultPreferences(), { steering }, updatedAt);
  const remote = (steering: "keyboard" | "mouse", updatedAt: number) => toSynced(local(steering, updatedAt));

  it("is the account's when it was changed later, the device's when it was", () => {
    expect(newerOf(local("keyboard", 10), remote("mouse", 20))).toBe("remote");
    expect(newerOf(local("mouse", 30), remote("keyboard", 20))).toBe("local");
  });

  it("is the account's on a fresh device that never changed anything", () => {
    expect(newerOf(defaultPreferences(), remote("mouse", 1))).toBe("remote");
  });

  it("is the device's when the account has nothing", () => {
    expect(newerOf(local("mouse", 5), null)).toBe("local");
  });

  it("is the same when the date and the choices are", () => {
    expect(newerOf(local("mouse", 5), remote("mouse", 5))).toBe("same");
  });
});

describe("the old keys", () => {
  it("carry the mouse aim, the details, the sound, the face mode and the camera over, without a date", () => {
    const storage = memory({
      [LEGACY_KEYS.mouseAim]: "true",
      [LEGACY_KEYS.hudDetails]: "true",
      [LEGACY_KEYS.sound]: JSON.stringify({ muted: true, volume: 0.3 }),
      [LEGACY_KEYS.faceMode]: "eyes",
      [LEGACY_KEYS.cameraId]: "cam-9",
    });

    const { found, preferences } = readLegacy(storage);

    expect(found).toBe(true);
    expect(preferences).toEqual({
      version: 1,
      updatedAt: 0,
      steering: "mouse",
      faceMode: "eyes",
      sound: { muted: true, volume: 0.3 },
      hud: { details: true, minimap: true },
      device: { cameraId: "cam-9" },
    });
  });

  it("find nothing when there are none, and a player with only the face mode keeps it", () => {
    expect(readLegacy(memory()).found).toBe(false);
    expect(readLegacy(memory({ [LEGACY_KEYS.faceMode]: "eyes" })).preferences).toMatchObject({ steering: "keyboard", faceMode: "eyes" });
  });

  it("ignore what is corrupt, key by key", () => {
    const { preferences } = readLegacy(memory({ [LEGACY_KEYS.mouseAim]: "{nope", [LEGACY_KEYS.sound]: "[1,2", [LEGACY_KEYS.faceMode]: "nose", [LEGACY_KEYS.hudDetails]: "true" }));

    expect(preferences).toMatchObject({ steering: "keyboard", faceMode: "head", sound: { muted: false, volume: 0.5 }, hud: { details: true } });
  });
});

describe("loading", () => {
  it("starts from the old keys once, and saves them as the one object", () => {
    const storage = memory({ [LEGACY_KEYS.mouseAim]: "true", [LEGACY_KEYS.sound]: JSON.stringify({ muted: true, volume: 0.1 }) });

    const first = loadPreferences(storage);

    expect(first.from).toBe("legacy");
    expect(first.preferences).toMatchObject({ steering: "mouse", sound: { muted: true, volume: 0.1 } });
    expect(JSON.parse(storage.data[PREFERENCES_KEY])).toMatchObject({ steering: "mouse" });

    // From now on the object is read, and the old keys are not looked at again.
    storage.data[LEGACY_KEYS.mouseAim] = "false";
    const second = loadPreferences(storage);
    expect(second.from).toBe("saved");
    expect(second.preferences.steering).toBe("mouse");
  });

  it("gives the defaults, and saves nothing, when there is nothing at all", () => {
    const storage = memory();

    expect(loadPreferences(storage)).toEqual({ preferences: defaultPreferences(), from: "defaults" });
    expect(storage.data).toEqual({});
  });

  it("reads a saved object field by field, and a corrupt one as if it were not there", () => {
    expect(loadPreferences(memory({ [PREFERENCES_KEY]: JSON.stringify({ steering: "eyes", sound: { volume: "loud" } }) })).preferences).toMatchObject({
      steering: "eyes",
      sound: { volume: 0.5 },
    });
    expect(loadPreferences(memory({ [PREFERENCES_KEY]: "{{{", [LEGACY_KEYS.mouseAim]: "true" })).preferences.steering).toBe("mouse");
    expect(loadPreferences(memory({ [PREFERENCES_KEY]: "[1]" })).from).toBe("defaults");
  });

  it("does not throw when the storage is blocked, missing or full", () => {
    const blocked: PreferencesStorage = {
      getItem: () => {
        throw new Error("blocked");
      },
      setItem: () => {
        throw new Error("full");
      },
    };

    expect(loadPreferences(blocked).preferences).toEqual(defaultPreferences());
    expect(loadPreferences(null).from).toBe("defaults");
    expect(() => savePreferences(defaultPreferences(), blocked)).not.toThrow();
    expect(() => savePreferences(defaultPreferences(), null)).not.toThrow();
  });

  it("saves and reads back the same", () => {
    const storage = memory();
    const chosen = applyPatch(defaultPreferences(), { steering: "head", sound: { volume: 0.7 } }, 123);

    savePreferences(chosen, storage);

    expect(loadPreferences(storage).preferences).toEqual(chosen);
  });
});
