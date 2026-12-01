import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { shallowRef } from "vue";
import { POWER_UP_CUE_MS } from "@/game/powerUpCue";
import type { PowerUpSnapshot } from "@/types/game";
import { usePowerUpCue } from "./usePowerUpCue";

describe("usePowerUpCue", () => {
  beforeEach(() => {
    vi.useFakeTimers();
  });
  afterEach(() => {
    vi.useRealTimers();
  });

  it("shows a power-up that came, then hides it after its time", () => {
    const source = shallowRef<PowerUpSnapshot[] | undefined>(undefined);
    const cue = usePowerUpCue(source);

    source.value = [{ effect: "Invulnerable", msLeft: 5000 }];
    expect(cue.gained.value.map((powerUp) => powerUp.effect)).toEqual(["Invulnerable"]);

    vi.advanceTimersByTime(POWER_UP_CUE_MS + 5);
    expect(cue.gained.value).toEqual([]);
  });

  it("stays quiet while the power-up only runs down, and when it wears off", () => {
    const source = shallowRef<PowerUpSnapshot[] | undefined>([{ effect: "Magnet", msLeft: 9000 }]);
    const cue = usePowerUpCue(source);

    source.value = [{ effect: "Magnet", msLeft: 8950 }];
    source.value = undefined;

    expect(cue.gained.value).toEqual([]);
  });

  it("shows the new one when another comes while the cue is on, and keeps its own time", () => {
    const source = shallowRef<PowerUpSnapshot[] | undefined>(undefined);
    const cue = usePowerUpCue(source);
    source.value = [{ effect: "Magnet", msLeft: 10000 }];
    vi.advanceTimersByTime(2000);

    source.value = [{ effect: "Magnet", msLeft: 8000 }, { effect: "FasterReload", msLeft: 15000 }];
    vi.advanceTimersByTime(POWER_UP_CUE_MS - 100);

    expect(cue.gained.value.map((powerUp) => powerUp.effect)).toEqual(["FasterReload"]);
  });
});
