<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from "vue";
import { getText } from "@/helpers";

/**
 * A pixel-art loading screen shown while the game connects to the server. Nine green blocks pulse in a wave pattern
 * above the "LOADING" label, all on the dark cabinet background. Respects reduced-motion: the animation collapses
 * to a static grid when the user prefers it.
 */
const props = defineProps<{
  /** The connection status from useGameConnection; the overlay shows only while connecting or reconnecting. */
  status: string;
}>();

const visible = computed(() => props.status === "connecting" || props.status === "reconnecting");
const label = computed(() =>
  props.status === "reconnecting" ? getText({ key: "game.reconnecting" }) : getText({ key: "game.loading" }),
);

/** Nine blocks in a 3×3 grid; each gets a staggered animation delay for the wave effect. */
const BLOCKS = Array.from({ length: 9 }, (_, i) => ({
  index: i,
  delay: `${(i % 3) * 0.15 + Math.floor(i / 3) * 0.1}s`,
}));

/** Reduced-motion: stop the animation when the user asks. */
const prefersReducedMotion = ref(false);
let motionQuery: MediaQueryList | null = null;

onMounted(() => {
  motionQuery = window.matchMedia("(prefers-reduced-motion: reduce)");
  prefersReducedMotion.value = motionQuery.matches;
  motionQuery.addEventListener("change", onMotionChange);
});

onBeforeUnmount(() => {
  motionQuery?.removeEventListener("change", onMotionChange);
});

function onMotionChange(event: MediaQueryListEvent) {
  prefersReducedMotion.value = event.matches;
}
</script>

<template>
  <Transition name="loading-fade">
    <div v-if="visible" class="loading-overlay" role="status" aria-live="polite" data-test="loading-overlay">
      <div class="loading-grid" :class="{ 'reduced-motion': prefersReducedMotion }">
        <span
          v-for="block in BLOCKS"
          :key="block.index"
          class="loading-block"
          :style="{ animationDelay: block.delay }"
        />
      </div>
      <p class="loading-label">{{ label }}</p>
    </div>
  </Transition>
</template>

<style scoped>
.loading-overlay {
  position: absolute;
  inset: 0;
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 24px;
  background: var(--color-night-cabinet, #0b0d17);
  z-index: 10;
}

.loading-grid {
  display: grid;
  grid-template-columns: repeat(3, 1fr);
  gap: 8px;
}

.loading-block {
  width: 24px;
  height: 24px;
  background: var(--color-snake-green, #4ade80);
  box-shadow: 4px 4px 0 rgba(0, 0, 0, 0.55);
  animation: loading-pulse 1.2s ease-in-out infinite;
}

.loading-grid.reduced-motion .loading-block {
  animation: none;
  opacity: 0.7;
}

.loading-label {
  margin: 0;
  font-family: "Press Start 2P", monospace;
  font-size: 0.8rem;
  line-height: 1.4;
  color: var(--color-screen-white, #e8ecf4);
  text-align: center;
  white-space: normal;
  letter-spacing: 0.08em;
}

@keyframes loading-pulse {
  0%,
  100% {
    opacity: 0.3;
    transform: scale(0.85);
  }
  50% {
    opacity: 1;
    transform: scale(1);
  }
}

.loading-fade-enter-active,
.loading-fade-leave-active {
  transition: opacity 0.2s ease;
}

.loading-fade-enter-from,
.loading-fade-leave-to {
  opacity: 0;
}

@media (prefers-reduced-motion: reduce) {
  .loading-block {
    animation: none;
    opacity: 0.7;
  }

  .loading-fade-enter-active,
  .loading-fade-leave-active {
    transition: none;
  }
}
</style>