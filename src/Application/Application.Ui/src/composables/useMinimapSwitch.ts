import { useStorage } from "@vueuse/core";
import { onBeforeUnmount, onMounted } from "vue";
import { isMinimapKey } from "@/game/minimap";

/**
 * The one storage key of the minimap choice: "true" (the default) or "false", on this device. Named here so the saved play preferences
 * can take it over: read it once, and write to it when the choice changes.
 */
export const MINIMAP_STORAGE_KEY = "snake.minimap";

/** Whether the minimap is shown, remembered on the device, and the key (M) that turns it on and off. For a component that is on screen while playing. */
export function useMinimapSwitch() {
  const shown = useStorage(MINIMAP_STORAGE_KEY, true);
  const toggle = () => (shown.value = !shown.value);
  const onKeyDown = (event: KeyboardEvent) => {
    if (isMinimapKey(event)) toggle();
  };
  onMounted(() => window.addEventListener("keydown", onKeyDown));
  onBeforeUnmount(() => window.removeEventListener("keydown", onKeyDown));
  return { shown, toggle };
}
