import { getCurrentScope, onScopeDispose, shallowRef } from "vue";
import { WebAudioEngine, type SoundEngine } from "@/audio/soundEngine";
import { browserStorage, loadSoundSettings } from "@/audio/soundSettings";
import { isSoundKind, type Cosmetic, type SoundKind } from "@/render/cosmetics";

/** How long a track is heard in the shop, in milliseconds. */
export const MUSIC_PREVIEW_MS = 8000;
/** How long the button of a short sound stays "playing", in milliseconds: a little over the longest sound. */
const EFFECT_PREVIEW_MS = 700;
/** A preview is heard at the saved volume but never below this: someone who turned the game down still asked to hear it. */
const MIN_PREVIEW_VOLUME = 0.3;

export interface SoundPreviewTimers {
  set(callback: () => void, ms: number): unknown;
  clear(handle: unknown): void;
}

export interface SoundPreviewOptions {
  engine?: SoundEngine;
  timers?: SoundPreviewTimers;
}

/** The thing the shop previews: a sound cosmetic, as far as the preview needs it. */
export type PreviewSubject = Pick<Cosmetic, "id" | "kind" | "style">;

const browserTimers: SoundPreviewTimers = { set: (callback, ms) => setTimeout(callback, ms), clear: (handle) => clearTimeout(handle as ReturnType<typeof setTimeout>) };

/** The one preview of the page: starting another stops the one before, wherever it was started. */
const heard = shallowRef<string | null>(null);
let sharedEngine: SoundEngine | null = null;
let stopTimer: unknown = null;
let timersInUse: SoundPreviewTimers = browserTimers;

function engineOf(options: SoundPreviewOptions): SoundEngine {
  if (options.engine) return options.engine;
  if (!sharedEngine) {
    const saved = loadSoundSettings(browserStorage());
    sharedEngine = new WebAudioEngine({
      volume: Math.max(saved.volume, MIN_PREVIEW_VOLUME),
      musicVolume: Math.max(saved.musicVolume, MIN_PREVIEW_VOLUME),
    });
  }
  return sharedEngine;
}

/** Forgets the shared engine and what is playing: for a spec. */
export function resetSoundPreview() {
  if (stopTimer !== null) timersInUse.clear(stopTimer);
  stopTimer = null;
  heard.value = null;
  sharedEngine = null;
  timersInUse = browserTimers;
}

/**
 * Hearing a sound cosmetic before buying it (docs/SOUND.md): a short sound plays once; a track plays for a few seconds and fades. Only one is heard at a time. It works
 * for a guest: nothing here needs an account. The browser lets the sound start because the button that asks for it is a click.
 */
export function useSoundPreview(options: SoundPreviewOptions = {}) {
  const engine = engineOf(options);
  timersInUse = options.timers ?? browserTimers;

  function stop() {
    if (stopTimer !== null) timersInUse.clear(stopTimer);
    stopTimer = null;
    engine.stopMusic();
    heard.value = null;
  }

  /** Plays the cosmetic, or stops it when it is the one being heard. */
  function toggle(subject: PreviewSubject) {
    if (!isSoundKind(subject.kind)) return;
    if (heard.value === subject.id) return stop();
    stop();
    engine.unlock();
    heard.value = subject.id;
    const kind: SoundKind = subject.kind;
    if (kind === "music") {
      engine.setMusicMuted(false);
      engine.setMusicTrack(subject.style ?? null);
      engine.startMusic();
    } else {
      engine.setMuted(false);
      engine.preview(kind, subject.style ?? "");
    }
    stopTimer = timersInUse.set(stop, kind === "music" ? MUSIC_PREVIEW_MS : EFFECT_PREVIEW_MS);
  }

  if (getCurrentScope()) onScopeDispose(stop);

  return { heard, toggle, stop };
}
