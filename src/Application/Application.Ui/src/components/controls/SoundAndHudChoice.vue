<script setup lang="ts">
import { MINIMAP_AVAILABLE, type ControlPreferences } from "@/input/controlPreferences";
import { getText } from "@/helpers";

/** Sound and what the game shows, as the player wants them when a game starts. Native controls: every one is reachable and read by keyboard and screen reader. */
defineProps<{ sound: ControlPreferences["sound"]; hud: ControlPreferences["hud"] }>();
const emit = defineEmits<{
  (event: "sound", value: Partial<ControlPreferences["sound"]>): void;
  (event: "hud", value: Partial<ControlPreferences["hud"]>): void;
}>();
</script>

<template>
  <fieldset class="options" data-test="sound-and-hud">
    <legend class="options-legend">{{ getText({ key: "controls.sound.title" }) }}</legend>
    <label class="option">
      <input type="checkbox" :checked="!sound.muted" data-test="sound-on" @change="emit('sound', { muted: !($event.target as HTMLInputElement).checked })" />
      <span>{{ getText({ key: "controls.sound.on" }) }}</span>
    </label>
    <label class="option option-volume">
      <span>{{ getText({ key: "controls.sound.volume" }) }}</span>
      <input
        type="range"
        min="0"
        max="1"
        step="0.05"
        :value="sound.volume"
        :disabled="sound.muted"
        data-test="sound-volume"
        @input="emit('sound', { volume: Number(($event.target as HTMLInputElement).value) })"
      />
    </label>
  </fieldset>

  <fieldset class="options" data-test="hud-options">
    <legend class="options-legend">{{ getText({ key: "controls.hud.title" }) }}</legend>
    <label class="option">
      <input type="checkbox" :checked="hud.details" data-test="hud-details" @change="emit('hud', { details: ($event.target as HTMLInputElement).checked })" />
      <span>{{ getText({ key: "controls.hud.details" }) }}</span>
    </label>
    <!-- The minimap is added by another change. Its switch appears here when MINIMAP_AVAILABLE is true; the choice already travels with the preferences. -->
    <label v-if="MINIMAP_AVAILABLE" class="option">
      <input type="checkbox" :checked="hud.minimap" data-test="hud-minimap" @change="emit('hud', { minimap: ($event.target as HTMLInputElement).checked })" />
      <span>{{ getText({ key: "controls.hud.minimap" }) }}</span>
    </label>
  </fieldset>
</template>

<style scoped>
.options {
  display: flex;
  flex-direction: column;
  gap: 10px;
  margin: 0;
  padding: 12px;
  border: 2px solid var(--snake-line);
}
.options-legend {
  padding: 0 6px;
  font-family: var(--snake-pixel-font);
  font-size: 0.8rem;
}
.option {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 32px;
}
.option input[type="checkbox"] {
  width: 22px;
  height: 22px;
  accent-color: var(--snake-green);
}
.option-volume input[type="range"] {
  flex: 1;
  min-width: 0;
  accent-color: var(--snake-green);
}
.option:focus-within {
  outline: 3px solid var(--snake-green);
  outline-offset: 2px;
}
</style>
