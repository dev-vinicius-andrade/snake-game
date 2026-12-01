/**
 * How a player prefers to play: one typed object with a version, defaults and a validation of everything read from storage or from the account
 * (docs/ACCOUNTS.md, "Control preferences"). Anything that does not validate falls back to its default, field by field, and nothing here throws.
 *
 * The device-only part (`device`: which camera) is never sent to the account; calibration data has its own keys on the device and is not in here at all.
 */

export type Steering = "keyboard" | "mouse" | "head" | "eyes";
export type FaceMode = "head" | "eyes";

export const STEERINGS: readonly Steering[] = ["keyboard", "mouse", "head", "eyes"];
export const FACE_MODES: readonly FaceMode[] = ["head", "eyes"];

export const PREFERENCES_KEY = "snake.controls";
export const PREFERENCES_VERSION = 1;

/** The keys the choices lived in before there was one object (docs/EYE_TRACKING_PLAN.md, docs/SOUND.md). They are read once, to start from. */
export const LEGACY_KEYS = {
  mouseAim: "snake.mouseAim",
  hudDetails: "snake.hudDetails",
  sound: "snake.sound",
  faceMode: "snake.faceMode",
  cameraId: "snake.cameraId",
} as const;

/**
 * Whether the game has a minimap switch to put the preference on. The minimap is being added by another change: until it is there, the page does not offer
 * the switch (the field is kept, so a choice made later already travels with the account).
 */
export const MINIMAP_AVAILABLE = false;

export interface ControlPreferences {
  version: number;
  /** When the player last changed something, in milliseconds since 1970. 0: never, the defaults. The newer of two copies wins. */
  updatedAt: number;
  steering: Steering;
  /** The mode face control uses, kept while another way is chosen. When steering is `head` or `eyes` it is the same. */
  faceMode: FaceMode;
  sound: { muted: boolean; volume: number };
  hud: { details: boolean; minimap: boolean };
  /** What is the device's alone: never sent to the account. */
  device: { cameraId: string | null };
}

/** What goes to the account: everything but the device part. */
export type SyncedPreferences = Omit<ControlPreferences, "device">;

/** What the code of the manager keeps: at most this many bytes of text. A real document is about 150. */
export const MAX_CAMERA_ID_LENGTH = 512;

export function defaultPreferences(): ControlPreferences {
  return {
    version: PREFERENCES_VERSION,
    updatedAt: 0,
    steering: "keyboard",
    faceMode: "head",
    sound: { muted: false, volume: 0.5 },
    hud: { details: false, minimap: true },
    device: { cameraId: null },
  };
}

const isRecord = (value: unknown): value is Record<string, unknown> => typeof value === "object" && value !== null && !Array.isArray(value);

const oneOf = <T extends string>(options: readonly T[], value: unknown, fallback: T): T => (options as readonly unknown[]).includes(value) ? (value as T) : fallback;
const flag = (value: unknown, fallback: boolean) => (typeof value === "boolean" ? value : fallback);

/** A volume from 0 to 1. A number out of range is brought back into it; anything else is the fallback. */
export const clampVolume = (value: unknown, fallback: number) =>
  typeof value === "number" && Number.isFinite(value) ? Math.min(1, Math.max(0, value)) : fallback;

/**
 * Reads whatever was stored, field by field. A field that is missing, of the wrong kind or not one of the known values takes its default; the rest is kept.
 * An older or newer version is read the same way, so a player is never thrown back to the defaults for one odd field.
 */
export function parsePreferences(raw: unknown): ControlPreferences {
  const defaults = defaultPreferences();
  if (!isRecord(raw)) return defaults;
  const sound = isRecord(raw.sound) ? raw.sound : {};
  const hud = isRecord(raw.hud) ? raw.hud : {};
  const device = isRecord(raw.device) ? raw.device : {};
  const steering = oneOf(STEERINGS, raw.steering, defaults.steering);
  const faceMode = oneOf(FACE_MODES, raw.faceMode, defaults.faceMode);
  const cameraId = typeof device.cameraId === "string" && device.cameraId !== "" && device.cameraId.length <= MAX_CAMERA_ID_LENGTH ? device.cameraId : null;
  return {
    version: PREFERENCES_VERSION,
    updatedAt: typeof raw.updatedAt === "number" && Number.isFinite(raw.updatedAt) && raw.updatedAt > 0 ? Math.floor(raw.updatedAt) : 0,
    steering,
    // Steering with the face says which mode: the two cannot disagree.
    faceMode: steering === "head" || steering === "eyes" ? steering : faceMode,
    sound: { muted: flag(sound.muted, defaults.sound.muted), volume: clampVolume(sound.volume, defaults.sound.volume) },
    hud: { details: flag(hud.details, defaults.hud.details), minimap: flag(hud.minimap, defaults.hud.minimap) },
    device: { cameraId },
  };
}

/** What may leave the device. */
export function toSynced(preferences: ControlPreferences): SyncedPreferences {
  const { device: _device, ...synced } = preferences;
  return synced;
}

/** The document the account sent, read like any other (a missing or odd one is null: nothing to apply). */
export function parseRemote(raw: unknown): SyncedPreferences | null {
  if (!isRecord(raw) || typeof raw.steering !== "string") return null;
  const parsed = parsePreferences(raw);
  return parsed.updatedAt > 0 ? toSynced(parsed) : null;
}

/** The same choices, whatever the dates: what "has the player changed anything" and "is it the same" ask. */
export function sameChoices(a: SyncedPreferences, b: SyncedPreferences): boolean {
  return (
    a.steering === b.steering &&
    a.faceMode === b.faceMode &&
    a.sound.muted === b.sound.muted &&
    a.sound.volume === b.sound.volume &&
    a.hud.details === b.hud.details &&
    a.hud.minimap === b.hud.minimap
  );
}

export const isDefault = (preferences: ControlPreferences) => sameChoices(toSynced(preferences), toSynced(defaultPreferences()));

export interface Patch {
  steering?: Steering;
  faceMode?: FaceMode;
  sound?: Partial<ControlPreferences["sound"]>;
  hud?: Partial<ControlPreferences["hud"]>;
}

/** The preferences with the patch put in, read again so nothing odd gets in. The date is the caller's. */
export function applyPatch(preferences: ControlPreferences, patch: Patch, updatedAt: number): ControlPreferences {
  return parsePreferences({
    ...preferences,
    ...patch,
    updatedAt,
    sound: { ...preferences.sound, ...patch.sound },
    hud: { ...preferences.hud, ...patch.hud },
  });
}

/** A change of what the player chose is also a change of the face mode when the player steers with the face. */
export function steeringPatch(steering: Steering): Patch {
  return steering === "head" || steering === "eyes" ? { steering, faceMode: steering } : { steering };
}

/**
 * The newer of the device's and the account's. The account's wins a tie only when the device has nothing of its own (never changed), so a fresh device
 * takes what the account has; a device that changed something after the account did keeps it, and it is then uploaded.
 */
export function newerOf(local: ControlPreferences, remote: SyncedPreferences | null): "local" | "remote" | "same" {
  if (remote === null) return "local";
  if (remote.updatedAt > local.updatedAt) return "remote";
  if (remote.updatedAt < local.updatedAt) return "local";
  return sameChoices(toSynced(local), remote) ? "same" : "local";
}

/** The device's preferences with the account's put in. The device part stays the device's. */
export function withRemote(local: ControlPreferences, remote: SyncedPreferences): ControlPreferences {
  return parsePreferences({ ...remote, device: local.device });
}

// Storage

/** What the preferences need from `localStorage`. */
export interface PreferencesStorage {
  getItem(key: string): string | null;
  setItem(key: string, value: string): void;
}

/** The browser storage, or null where it is blocked (private window, site data blocked). */
export function browserPreferencesStorage(): PreferencesStorage | null {
  try {
    return typeof localStorage === "undefined" ? null : localStorage;
  } catch {
    return null;
  }
}

function readRaw(storage: PreferencesStorage | null, key: string): string | null {
  try {
    return storage?.getItem(key) ?? null;
  } catch {
    return null;
  }
}

function readJson(storage: PreferencesStorage | null, key: string): unknown {
  const text = readRaw(storage, key);
  if (text === null) return undefined;
  try {
    return JSON.parse(text);
  } catch {
    return undefined;
  }
}

/**
 * What the old scattered keys said, as a patch, and whether any of them was there. The date stays 0: moving the old choices over is not the player changing
 * something, so an account's preferences still win on a device that has only the old keys.
 */
export function readLegacy(storage: PreferencesStorage | null): { found: boolean; preferences: ControlPreferences } {
  const mouseAim = readJson(storage, LEGACY_KEYS.mouseAim);
  const hudDetails = readJson(storage, LEGACY_KEYS.hudDetails);
  const sound = readJson(storage, LEGACY_KEYS.sound);
  const faceMode = readRaw(storage, LEGACY_KEYS.faceMode);
  const cameraId = readRaw(storage, LEGACY_KEYS.cameraId);
  const found = [mouseAim, hudDetails, sound].some((value) => value !== undefined) || faceMode !== null || cameraId !== null;
  const preferences = parsePreferences({
    steering: mouseAim === true ? "mouse" : "keyboard",
    faceMode: faceMode ?? undefined,
    sound: isRecord(sound) ? sound : undefined,
    hud: { details: hudDetails },
    device: { cameraId },
  });
  return { found, preferences };
}

export interface Loaded {
  preferences: ControlPreferences;
  /** Where they came from: the one object, the old keys (moved over once and saved as the object), or nothing (the defaults). */
  from: "saved" | "legacy" | "defaults";
}

/** The saved preferences; when there are none (or what is saved is not an object), the old keys' choices, saved as the object; else the defaults. Never throws. */
export function loadPreferences(storage: PreferencesStorage | null = browserPreferencesStorage()): Loaded {
  const saved = readJson(storage, PREFERENCES_KEY);
  if (isRecord(saved)) return { preferences: parsePreferences(saved), from: "saved" };
  const legacy = readLegacy(storage);
  if (!legacy.found) return { preferences: defaultPreferences(), from: "defaults" };
  savePreferences(legacy.preferences, storage);
  return { preferences: legacy.preferences, from: "legacy" };
}

/** Saves them; silently does nothing where storage is blocked or full: the choices then last for this visit. */
export function savePreferences(preferences: ControlPreferences, storage: PreferencesStorage | null = browserPreferencesStorage()): void {
  try {
    storage?.setItem(PREFERENCES_KEY, JSON.stringify(preferences));
  } catch {
    // Blocked or full.
  }
}
