import { computed, getCurrentScope, onScopeDispose, ref, shallowRef, watch, type Ref } from "vue";
import type { SoundEngine } from "@/audio/soundEngine";
import { browserStorage, clampVolume, loadSoundSettings, saveSoundSettings } from "@/audio/soundSettings";
import { wornSounds, type WornSounds } from "@/game/soundLook";
import type { CosmeticLookup } from "@/render/cosmetics";
import type { Wallet } from "./useWallet";

/** What reports whether the page is shown: the browser's `document`, or a stand-in in a spec. */
export interface VisibilitySource extends EventTarget {
  readonly hidden: boolean;
}

export interface UseGameMusicOptions {
  engine: SoundEngine;
  /** The shop's list of cosmetics (`useCosmetics`): the sounds the wallet names are looked up in it. */
  shop: { lookup: CosmeticLookup; cosmetics: Readonly<Ref<readonly unknown[]>>; others: Readonly<Ref<readonly unknown[]>> };
  /** The wallet of the signed-in player (`useWallet`); none for a guest, who wears nothing. */
  wallet: { wallet: Readonly<Ref<Wallet | null>> };
  /** Whether the player has a living snake in a room: music plays then and only then (never on the lobby, never on the death screen). */
  playing: () => boolean;
  storage?: Storage | null;
  /** Defaults to `document`. */
  visibility?: VisibilitySource | null;
}

/**
 * The sound cosmetics the player wears, and the music (docs/SOUND.md): tells the engine which eating and kill sounds and which track to use, plays the music while the
 * player has a snake alive and the page is shown (it fades out when the snake dies, when the page is hidden, and when the game is left), and holds the music's own
 * volume and mute, saved beside the effects' in `snake.sound`. Everything is for this player's ears alone: nothing is told to the room or to a game server.
 */
export function useGameMusic(options: UseGameMusicOptions) {
  const { engine } = options;
  const storage = options.storage === undefined ? browserStorage() : options.storage;
  const saved = loadSoundSettings(storage);
  const musicMuted = ref(saved.musicMuted);
  const musicVolume = ref(saved.musicVolume);
  engine.setMusicMuted(musicMuted.value);
  engine.setMusicVolume(musicVolume.value);

  const worn = computed<WornSounds>(() => {
    // The lists are read so that this follows them: the lookup itself reads a map that is not reactive.
    void options.shop.cosmetics.value;
    void options.shop.others.value;
    return wornSounds(options.wallet.wallet.value?.equipped, options.shop.lookup);
  });
  watch(
    worn,
    (sounds) => {
      engine.setLook({ eat: sounds.eat ?? null, kill: sounds.kill ?? null });
      engine.setMusicTrack(sounds.music ?? null);
    },
    { immediate: true, flush: "sync" }
  );

  const source = options.visibility === undefined ? (typeof document === "undefined" ? null : document) : options.visibility;
  const hidden = shallowRef(source?.hidden ?? false);
  const onVisibility = () => (hidden.value = source?.hidden ?? false);
  source?.addEventListener("visibilitychange", onVisibility);

  const wanted = computed(() => options.playing() && !hidden.value);
  watch(wanted, (on) => (on ? engine.startMusic() : engine.stopMusic()), { immediate: true, flush: "sync" });

  if (getCurrentScope())
    onScopeDispose(() => {
      source?.removeEventListener("visibilitychange", onVisibility);
      engine.stopMusic();
    });

  const persist = () => saveSoundSettings({ musicMuted: musicMuted.value, musicVolume: musicVolume.value }, storage);

  function toggleMusicMute() {
    musicMuted.value = !musicMuted.value;
    engine.setMusicMuted(musicMuted.value);
    engine.unlock();
    persist();
  }

  function setMusicVolume(next: number) {
    musicVolume.value = clampVolume(Number.isFinite(next) ? next : musicVolume.value);
    engine.setMusicVolume(musicVolume.value);
    engine.unlock();
    persist();
  }

  return { musicMuted, musicVolume, toggleMusicMute, setMusicVolume, worn, hasMusic: computed(() => worn.value.music !== undefined) };
}
