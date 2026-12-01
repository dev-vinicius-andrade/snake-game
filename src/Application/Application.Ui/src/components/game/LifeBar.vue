<script setup lang="ts">
import { computed } from "vue";
import { getText } from "@/helpers";
import { lifeMassLabel, type LifeBar } from "@/game/lifeBar";

/**
 * The life of the own snake: its mass against the most this life has had (game/lifeBar.ts), a small pixel bar with the mass next to it.
 * It sits right above the perks (BottomDock) and shows from the first second of a life, with or without a perk.
 */
const props = defineProps<{
  life: LifeBar;
  /** The mass of now, written as a small number next to the bar. */
  mass: number;
}>();

const label = computed(() => getText({ key: "game.life" }));
const massText = computed(() => lifeMassLabel(props.mass));
</script>

<template>
  <div class="life" :class="`is-${life.level}`" data-test="hud-life-bar">
    <div
      class="life-meter"
      role="meter"
      aria-valuemin="0"
      aria-valuemax="100"
      :aria-valuenow="Math.round(life.fill * 100)"
      :aria-valuetext="`${label}: ${massText}`"
      :aria-label="label"
      :title="label"
      data-test="hud-life"
    >
      <div class="life-fill" :style="{ transform: `scaleX(${life.fill})` }" />
    </div>
    <span class="life-mass" aria-hidden="true" data-test="hud-life-mass">{{ massText }}</span>
  </div>
</template>

<style scoped>
.life {
  display: flex;
  align-items: center;
  gap: 6px;
  width: 168px;
  max-width: 100%;
  font-family: monospace;
  font-size: 11px;
  font-variant-numeric: tabular-nums;
  color: #ffffff;
  opacity: 0.85;
}
/* A pixel bar: a square frame, and a fill cut into steps. */
.life-meter {
  position: relative;
  flex: 1;
  min-width: 0;
  height: 10px;
  overflow: hidden;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid var(--snake-line);
}
.life-fill {
  width: 100%;
  height: 100%;
  background: var(--snake-green);
  transform-origin: left center;
  transition: transform 0.25s ease-out, background-color 0.25s;
}
.life-meter::after {
  content: "";
  position: absolute;
  inset: 0;
  background: repeating-linear-gradient(90deg, transparent 0, transparent 7px, rgba(11, 13, 23, 0.55) 7px, rgba(11, 13, 23, 0.55) 8px);
  pointer-events: none;
}
.life-mass {
  flex: none;
  min-width: 3ch;
  text-align: left;
  opacity: 0.8;
}
.life.is-low .life-fill {
  background: var(--snake-amber);
}
.life.is-low .life-mass {
  color: var(--snake-amber);
}
.life.is-critical {
  opacity: 1;
}
.life.is-critical .life-fill {
  background: var(--snake-red);
}
.life.is-critical .life-mass {
  color: var(--snake-red);
  opacity: 1;
}
@media (prefers-reduced-motion: reduce) {
  .life-fill {
    transition: none;
  }
}
@media (max-width: 600px) {
  .life {
    width: 132px;
    font-size: 10px;
  }
}
</style>
