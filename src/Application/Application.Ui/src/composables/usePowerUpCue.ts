import { getCurrentScope, onScopeDispose, shallowRef, watch, type Ref } from "vue";
import { gainedPowerUps, POWER_UP_CUE_MS } from "@/game/powerUpCue";
import type { ShownPowerUp } from "@/game/powerUps";
import type { PowerUpSnapshot } from "@/types/game";

/**
 * The power-ups the own snake just got, for a short while: `gained` is empty until one comes (or is given again) and goes back to empty
 * after <see cref="POWER_UP_CUE_MS"/>. A new one while a cue is on replaces it; the HUD list keeps showing every power-up that is on.
 */
export function usePowerUpCue(powerUps: Ref<readonly PowerUpSnapshot[] | undefined>, hideAfterMs = POWER_UP_CUE_MS) {
  const gained = shallowRef<ShownPowerUp[]>([]);
  let timer: ReturnType<typeof setTimeout> | null = null;

  watch(
    powerUps,
    (now, before) => {
      const fresh = gainedPowerUps(before, now);
      if (fresh.length === 0) return;
      gained.value = fresh;
      if (timer !== null) clearTimeout(timer);
      timer = setTimeout(() => {
        timer = null;
        gained.value = [];
      }, hideAfterMs);
    },
    { flush: "sync" }
  );

  function dispose() {
    if (timer !== null) clearTimeout(timer);
    timer = null;
  }
  if (getCurrentScope()) onScopeDispose(dispose);

  return { gained, dispose };
}
