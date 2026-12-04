<script setup lang="ts">
import { getText } from "@/helpers";

/**
 * One box of a rule's chain: a lower-case caption ("when", "then 1") over a short summary in words. It is a button: a click or Enter opens its
 * settings. A box with a problem of the check has the danger border and a "!"; the open box has the green border.
 */
withDefaults(
  defineProps<{
    caption: string;
    summary: string;
    testKey: string;
    selected?: boolean;
    problem?: boolean;
    /** "pace" is drawn dashed, as the secondary part of the rule. */
    variant?: "step" | "pace";
    /** The check is running: the summary may change in a moment, so it dims (F30). */
    checking?: boolean;
  }>(),
  { selected: false, problem: false, variant: "step" }
);
const emit = defineEmits<{ (event: "open"): void }>();
</script>

<template>
  <button
    type="button"
    class="chain-box"
    :class="[`chain-box--${variant}`, { 'chain-box--selected': selected, 'chain-box--problem': problem }]"
    :title="summary"
    :data-test="`chain-box-${testKey}`"
    :data-problem="problem ? 'true' : undefined"
    @click="emit('open')"
    @keydown.enter.prevent="emit('open')"
  >
    <span class="chain-box__caption">{{ caption }}</span>
    <span class="chain-box__summary" :class="{ 'chain-box__summary--checking': checking }" data-test="box-summary">{{ summary }}</span>
    <template v-if="problem">
      <span class="chain-box__alert" aria-hidden="true">!</span>
      <span class="d-sr-only">{{ getText({ key: "admin.mechanics.chain.hasProblems" }) }}</span>
    </template>
  </button>
</template>

<style scoped>
.chain-box {
  position: relative;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 6px;
  width: 128px;
  min-height: 84px;
  padding: 8px;
  border: 2px solid var(--snake-line);
  border-radius: 0;
  background: var(--snake-surface-2);
  color: var(--snake-text);
  font-family: var(--snake-pixel-font);
  text-align: left;
  cursor: pointer;
}
.chain-box:hover,
.chain-box:focus-visible,
.chain-box--selected {
  border-color: var(--snake-green);
}
.chain-box:focus-visible {
  outline: 2px solid var(--snake-green);
  outline-offset: 2px;
}
.chain-box--pace {
  border-style: dashed;
  background: transparent;
}
.chain-box--problem,
.chain-box--problem:hover {
  border-color: var(--snake-red);
}
.chain-box__caption {
  padding-right: 12px;
  color: var(--snake-muted);
  font-size: 0.65rem;
  line-height: 1.6;
  text-transform: lowercase;
}
.chain-box__summary {
  font-family: Roboto, sans-serif;
  font-size: 0.75rem;
  line-height: 1.35;
  overflow-wrap: anywhere;
  white-space: normal;
}
.chain-box__summary--checking {
  opacity: 0.55;
}
.chain-box__alert {
  position: absolute;
  top: 6px;
  right: 6px;
  color: var(--snake-red);
  font-size: 0.65rem;
}
</style>
