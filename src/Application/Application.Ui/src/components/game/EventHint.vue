<script setup lang="ts">
import GameIcon from "@/components/game/GameIcon.vue";
import { getText } from "@/helpers";
import type { EventBanner } from "@/game/customEvents";

/**
 * The banners of the custom events going on (docs/CUSTOM_EVENTS.md), one under the other, at most two: the icon, the text the admin
 * wrote (always shown as text), the countdown and, when the event asks for it, an arrow to its area. All in the event's colour.
 */
defineProps<{ banners: EventBanner[] }>();

/** The arrow glyph points right at angle 0; rotating by the angle points it at the area. */
const arrowStyle = (banner: EventBanner) => ({ transform: `rotate(${banner.angle ?? 0}rad)` });
const countdown = (banner: EventBanner) => {
  if (banner.phase === "warning") return getText({ key: "customEvent.startsIn", params: { seconds: banner.seconds } });
  return banner.saysSeconds ? "" : getText({ key: "customEvent.secondsLeft", params: { seconds: banner.seconds } });
};
</script>

<template>
  <div v-if="banners.length > 0" class="event-hints" role="status" aria-live="polite">
    <div v-for="banner in banners" :key="banner.id" class="event-hint" :style="{ color: banner.color, borderColor: banner.color }">
      <span v-if="banner.angle !== undefined" class="event-arrow" :style="arrowStyle(banner)" aria-hidden="true">&#10148;</span>
      <GameIcon v-if="banner.icon" :name="banner.icon" />
      <span class="event-text">{{ banner.text }}</span>
      <span v-if="countdown(banner)" class="event-countdown">{{ countdown(banner) }}</span>
    </div>
  </div>
</template>

<style scoped>
.event-hints {
  position: fixed;
  z-index: 10;
  top: 312px;
  left: 50%;
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  max-width: calc(100vw - 32px);
  transform: translateX(-50%);
  pointer-events: none;
}
.event-hint {
  display: flex;
  align-items: center;
  gap: 8px;
  max-width: 100%;
  padding: 4px 10px;
  font-family: monospace;
  font-size: 14px;
  background: rgba(11, 13, 23, 0.78);
  border: 2px solid;
}
.event-text {
  overflow: hidden;
  white-space: nowrap;
  text-overflow: ellipsis;
}
.event-countdown {
  flex: none;
}
.event-arrow {
  display: inline-block;
  flex: none;
  font-size: 18px;
}
</style>
