<script setup lang="ts">
import type { Steering } from "@/input/controlPreferences";
import { STEERING_WAYS } from "@/input/steeringWays";
import { getText } from "@/helpers";

/**
 * How the snake is steered: one of the ways the game really has. Native radio buttons, so the arrow keys move between them, Space picks one and a screen
 * reader reads the group, each name and its hint. Keyboard, controller and touch always work next to any of them; that is told under the list, once.
 */
defineProps<{ modelValue: Steering }>();
const emit = defineEmits<{ (event: "update:modelValue", value: Steering): void }>();
</script>

<template>
  <fieldset class="steering" data-test="steering">
    <legend class="steering-legend">{{ getText({ key: "controls.steering.title" }) }}</legend>
    <p id="steering-help" class="steering-help">{{ getText({ key: "controls.steering.hint" }) }}</p>
    <label v-for="way in STEERING_WAYS" :key="way.id" class="steering-way" :class="{ 'is-chosen': modelValue === way.id }">
      <input
        type="radio"
        name="steering"
        class="steering-input"
        :value="way.id"
        :checked="modelValue === way.id"
        :data-test="`steering-${way.id}`"
        :aria-describedby="`steering-${way.id}-hint steering-help`"
        @change="emit('update:modelValue', way.id)"
      />
      <span class="steering-text">
        <span class="steering-name">{{ getText({ key: `${way.messageKey}.title` }) }}</span>
        <span :id="`steering-${way.id}-hint`" class="steering-hint">{{ getText({ key: `${way.messageKey}.hint` }) }}</span>
      </span>
    </label>
    <p class="steering-always" data-test="steering-always">{{ getText({ key: "controls.steering.always" }) }}</p>
  </fieldset>
</template>

<style scoped>
.steering {
  display: flex;
  flex-direction: column;
  gap: 8px;
  margin: 0;
  padding: 12px;
  border: 2px solid var(--snake-line);
}
.steering-legend {
  padding: 0 6px;
  font-family: var(--snake-pixel-font);
  font-size: 0.8rem;
}
.steering-help,
.steering-always {
  margin: 0;
  color: var(--snake-muted);
  font-size: 0.9rem;
}
.steering-way {
  display: flex;
  align-items: flex-start;
  gap: 12px;
  padding: 10px 12px;
  background: var(--snake-surface);
  border: 2px solid var(--snake-line);
  cursor: pointer;
}
.steering-way.is-chosen {
  border-color: var(--snake-green);
}
.steering-way:focus-within {
  outline: 3px solid var(--snake-green);
  outline-offset: 2px;
}
.steering-input {
  flex: none;
  width: 22px;
  height: 22px;
  margin: 2px 0 0;
  accent-color: var(--snake-green);
}
.steering-text {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.steering-name {
  font-weight: bold;
}
.steering-hint {
  color: var(--snake-muted);
  font-size: 0.9rem;
}
</style>
