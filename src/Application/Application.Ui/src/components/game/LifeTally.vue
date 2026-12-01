<script setup lang="ts">
import { computed } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import { getText } from "@/helpers";
import { tallyCounters, type LifeTally } from "@/game/lifeTally";

/**
 * What the snake has done in this life: snakes killed, turrets brought down, vaults opened, prizes taken, bounties claimed, a small
 * icon and number each. A counter shows only once it is above zero, so a new life has a clean HUD, and its number pops when it goes up.
 */
const props = defineProps<{ tally?: LifeTally | null }>();

const counters = computed(() =>
  tallyCounters(props.tally).map((counter) => ({ ...counter, text: getText({ key: counter.labelKey, params: { count: counter.count } }) }))
);
</script>

<template>
  <ul v-if="counters.length > 0" class="tally" :aria-label="getText({ key: 'game.tally.title' })" data-test="hud-tally">
    <li v-for="counter in counters" :key="counter.kind" class="tally-item" :data-kind="counter.kind" :aria-label="counter.text" :title="counter.text" role="img">
      <GameIcon :name="counter.icon" :size="13" />
      <!-- Keyed by the number: a new number is a new element, and a new element plays the pop. -->
      <span :key="counter.count" class="tally-count" aria-hidden="true" data-test="hud-tally-count">{{ counter.count }}</span>
    </li>
  </ul>
</template>

<style scoped>
.tally {
  display: flex;
  flex-wrap: wrap;
  gap: 2px 8px;
  margin: 4px 0 0;
  padding: 0;
  list-style: none;
  font-size: 12px;
  font-variant-numeric: tabular-nums;
}
.tally-item {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  opacity: 0.9;
}
.tally-count {
  display: inline-block;
  animation: tally-pop 0.45s steps(5, end);
}
@keyframes tally-pop {
  0% {
    color: var(--snake-amber);
    transform: scale(1.7);
  }
  100% {
    color: inherit;
    transform: scale(1);
  }
}
@media (prefers-reduced-motion: reduce) {
  .tally-count {
    animation: none;
  }
}
@media (max-width: 600px) {
  .tally {
    gap: 2px 6px;
    font-size: 11px;
  }
}
</style>
