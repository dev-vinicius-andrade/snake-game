<script setup lang="ts">
import { computed } from "vue";
import { getText } from "@/helpers";

/**
 * Said once in the game when the face control the player prefers did not start: the game plays with the keyboard (and controller, touch) instead.
 * The preference itself is not changed, so the next game tries again.
 */
const props = defineProps<{ reason: "noCameraApi" | "notCalibrated" | "refused" }>();
const emit = defineEmits<{ (event: "dismiss"): void }>();

const text = computed(() => getText({ key: `controls.fallback.${props.reason}` }));
</script>

<template>
  <section class="face-notice" role="status" data-test="face-notice">
    <span>{{ text }}</span>
    <RouterLink class="face-notice-action" :to="{ name: 'controls' }" target="_blank">{{ getText({ key: "controls.fallback.open" }) }}</RouterLink>
    <button type="button" class="face-notice-action" @click="emit('dismiss')">{{ getText({ key: "controls.fallback.dismiss" }) }}</button>
  </section>
</template>

<style scoped>
.face-notice {
  position: fixed;
  z-index: 12;
  left: 50%;
  bottom: 56px;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px 12px;
  box-sizing: border-box;
  width: max-content;
  max-width: min(92vw, 520px);
  padding: 8px 12px;
  color: #ffffff;
  font-family: monospace;
  font-size: 13px;
  background: rgba(11, 13, 23, 0.9);
  border: 2px solid var(--snake-line);
  transform: translateX(-50%);
}
.face-notice-action {
  padding: 2px 8px;
  color: inherit;
  font: inherit;
  text-decoration: none;
  background: var(--snake-surface-2);
  border: 2px solid var(--snake-line);
  cursor: pointer;
}
.face-notice-action:hover,
.face-notice-action:focus-visible {
  color: var(--snake-green);
  border-color: var(--snake-green);
}
</style>
