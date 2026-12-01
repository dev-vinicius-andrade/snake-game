import { afterEach, describe, expect, it } from "vitest";
import { MUSIC_PREVIEW_MS, resetSoundPreview, useSoundPreview } from "./useSoundPreview";
import { FakeSoundEngine } from "@/test/fakeAudio";

function setup() {
  const engine = new FakeSoundEngine();
  const pending: Array<{ callback: () => void; ms: number; live: boolean }> = [];
  const timers = {
    set: (callback: () => void, ms: number) => {
      const entry = { callback, ms, live: true };
      pending.push(entry);
      return entry;
    },
    clear: (handle: unknown) => {
      (handle as { live: boolean }).live = false;
    },
  };
  const preview = useSoundPreview({ engine, timers });
  return { engine, pending, preview };
}

afterEach(() => resetSoundPreview());

describe("hearing a sound cosmetic in the shop", () => {
  it("plays a track for a few seconds, then stops it by itself", () => {
    const { engine, pending, preview } = setup();
    preview.toggle({ id: "music-calm", kind: "music", style: "calm" });
    expect(engine.unlocked).toBe(1);
    expect(engine.musicTrack).toBe("calm");
    expect(engine.musicWanted).toBe(true);
    expect(preview.heard.value).toBe("music-calm");
    expect(pending.at(-1)!.ms).toBe(MUSIC_PREVIEW_MS);
    pending.at(-1)!.callback();
    expect(engine.musicWanted).toBe(false);
    expect(preview.heard.value).toBeNull();
  });

  it("plays a short sound once, even when the effects are muted, and works with no account", () => {
    const { engine, preview } = setup();
    engine.muted = true;
    preview.toggle({ id: "eat-bubble", kind: "eat", style: "bubble" });
    expect(engine.previews).toEqual([{ kind: "eat", style: "bubble" }]);
    expect(engine.muted).toBe(false);
  });

  it("stops the one before when another starts, and a second press stops it", () => {
    const { engine, pending, preview } = setup();
    preview.toggle({ id: "music-calm", kind: "music", style: "calm" });
    const first = pending.at(-1)!;
    preview.toggle({ id: "kill-boom", kind: "kill", style: "boom" });
    expect(first.live).toBe(false);
    expect(preview.heard.value).toBe("kill-boom");
    expect(engine.musicWanted).toBe(false);
    preview.toggle({ id: "kill-boom", kind: "kill", style: "boom" });
    expect(preview.heard.value).toBeNull();
  });

  it("ignores a cosmetic that is not a sound", () => {
    const { engine, preview } = setup();
    preview.toggle({ id: "eyes-1", kind: "eyes", style: undefined });
    expect(engine.unlocked).toBe(0);
    expect(preview.heard.value).toBeNull();
  });
});
