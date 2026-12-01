<script setup lang="ts">
import { computed } from "vue";
import GameIcon from "@/components/game/GameIcon.vue";
import type { ShownPowerUp } from "@/game/powerUps";
import { getText } from "@/helpers";

/** The power-ups the own snake just got (usePowerUpCue); empty shows nothing. */
const props = defineProps<{ gained: readonly ShownPowerUp[] }>();

const items = computed(() =>
  props.gained.map((powerUp) => ({
    key: powerUp.effect,
    icon: powerUp.icon,
    name: powerUp.nameKey ? getText({ key: powerUp.nameKey }) : powerUp.effect,
    seconds: powerUp.seconds,
  }))
);
</script>

<template>
  <Transition name="power-up-toast">
    <div v-if="items.length > 0" class="power-up-toast" role="status" aria-live="polite" data-test="power-up-toast">
      <div v-for="item in items" :key="item.key" class="item">
        <GameIcon :name="item.icon" :size="28" />
        <div class="texts">
          <div class="heading">{{ getText({ key: "game.powerUpGained" }) }}</div>
          <div class="name">{{ getText({ key: "game.powerUpGainedLine", params: { name: item.name, seconds: item.seconds } }) }}</div>
        </div>
      </div>
    </div>
  </Transition>
</template>

<style scoped>
/* It sits in the HUD's right column, under the ranking and the achievement toast, so it never covers them. */
.power-up-toast {
  display: flex;
  flex-direction: column;
  gap: 6px;
  max-width: min(320px, calc(100vw - 32px));
  padding: 8px 14px;
  color: #7ee8ff;
  font-family: monospace;
  background: rgba(11, 13, 23, 0.88);
  border: 2px solid #2b7f93;
  pointer-events: none;
}
.item {
  display: flex;
  align-items: center;
  gap: 12px;
}
.heading {
  font-size: 11px;
  text-transform: uppercase;
  opacity: 0.8;
}
.name {
  color: #ffffff;
  font-size: 15px;
}
.power-up-toast-enter-active,
.power-up-toast-leave-active {
  transition: opacity 0.2s, transform 0.2s;
}
.power-up-toast-enter-from,
.power-up-toast-leave-to {
  opacity: 0;
  transform: translateY(-8px);
}
@media (prefers-reduced-motion: reduce) {
  .power-up-toast-enter-active,
  .power-up-toast-leave-active {
    transition: none;
  }
}
</style>
