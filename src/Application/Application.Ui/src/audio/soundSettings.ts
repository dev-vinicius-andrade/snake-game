/**
 * The sound settings of this device, saved in `localStorage` under `snake.sound` (docs/SOUND.md). The saved play preferences page reads and writes this one shape:
 * effects and music each have a mute and a volume. A value saved before music existed (`{ muted, volume }`) still loads, with the music at its defaults.
 */
export interface SoundSettings {
  /** The sound effects are off. */
  muted: boolean;
  /** The volume of the sound effects, 0 (silent) to 1 (full). */
  volume: number;
  /** The music is off. It is its own switch: effects can be on without music. */
  musicMuted: boolean;
  /** The volume of the music, 0 (silent) to 1 (full). */
  musicVolume: number;
}

export const SOUND_SETTINGS_KEY = "snake.sound";
export const DEFAULT_SOUND_SETTINGS: SoundSettings = { muted: false, volume: 0.5, musicMuted: false, musicVolume: 0.5 };

export const clampVolume = (volume: number) => Math.min(1, Math.max(0, volume));

/** The browser storage, or null where it is blocked (private window, site data blocked). */
export function browserStorage(): Storage | null {
  try {
    return window.localStorage;
  } catch {
    return null;
  }
}

const volumeOf = (value: unknown, fallback: number) => (typeof value === "number" && Number.isFinite(value) ? clampVolume(value) : fallback);
const flagOf = (value: unknown, fallback: boolean) => (typeof value === "boolean" ? value : fallback);

/** What was saved, or the defaults when nothing usable is there; a field that is missing or wrong takes its default alone. Never throws. */
export function loadSoundSettings(storage: Storage | null = browserStorage()): SoundSettings {
  try {
    const raw = storage?.getItem(SOUND_SETTINGS_KEY);
    if (!raw) return { ...DEFAULT_SOUND_SETTINGS };
    const parsed = JSON.parse(raw) as Partial<Record<keyof SoundSettings, unknown>> | null;
    return {
      muted: flagOf(parsed?.muted, DEFAULT_SOUND_SETTINGS.muted),
      volume: volumeOf(parsed?.volume, DEFAULT_SOUND_SETTINGS.volume),
      musicMuted: flagOf(parsed?.musicMuted, DEFAULT_SOUND_SETTINGS.musicMuted),
      musicVolume: volumeOf(parsed?.musicVolume, DEFAULT_SOUND_SETTINGS.musicVolume),
    };
  } catch {
    return { ...DEFAULT_SOUND_SETTINGS };
  }
}

/**
 * Saves the settings given over what is saved: the effects' side and the music's side are written by different parts of the game, and neither may wipe the other.
 * Silently does nothing where storage is blocked.
 */
export function saveSoundSettings(settings: Partial<SoundSettings>, storage: Storage | null = browserStorage()): void {
  try {
    storage?.setItem(SOUND_SETTINGS_KEY, JSON.stringify({ ...loadSoundSettings(storage), ...settings }));
  } catch {
    // Blocked or full: the settings just last for this visit.
  }
}
