import { useStorage } from "@vueuse/core";
import { onBeforeUnmount, onMounted, type Ref } from "vue";
import { isMinimapKey } from "@/game/minimap";

/**
 * The one storage key of the minimap choice: "true" (the default) or "false", on this device. Named here so the saved play preferences
 * can take it over: read it once, and write to it when the choice changes.
 */
export const MINIMAP_STORAGE_KEY = "snake.minimap";

/**
 * Whether the minimap is shown and the key (M) that turns it on and off. For a component that is on screen while playing. Given the
 * choice kept by the player's preferences (`hud.minimap`, src/input/controlPreferences.ts) it reads and changes that one; without,
 * it remembers it on the device by itself.
 */
export function useMinimapSwitch(kept?: Ref<boolean>) {
  const shown = kept ?? useStorage(MINIMAP_STORAGE_KEY, true);
  const toggle = () => (shown.value = !shown.value);
  const onKeyDown = (event: KeyboardEvent) => {
    if (isMinimapKey(event)) toggle();
  };
  onMounted(() => window.addEventListener("keydown", onKeyDown));
  onBeforeUnmount(() => window.removeEventListener("keydown", onKeyDown));
  return { shown, toggle };
}
