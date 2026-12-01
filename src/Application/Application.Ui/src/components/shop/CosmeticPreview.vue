<script setup lang="ts">
import { computed, ref } from "vue";
import SoundPreview from "@/components/shop/SoundPreview.vue";
import { useCanvasRenderer } from "@/composables/useCanvasRenderer";
import { BURST_MS } from "@/render/bursts";
import { cosmeticLookup, floorOf, isSoundKind, previewSnapshot, type Cosmetic } from "@/render/cosmetics";
import { DEFAULT_PIXEL_SIZE } from "@/render/pixelRenderer";

/** A cosmetic as it looks in a room: a snake that wears it (or that is on it, for a background), drawn by the renderer of the game. */
const props = defineProps<{ cosmetic: Cosmetic }>();

const canvas = ref<HTMLCanvasElement | null>(null);
/** A sound has nothing to draw: it is heard (docs/SOUND.md). */
const isSound = computed(() => isSoundKind(props.cosmetic.kind));
const lookup = computed(() => cosmeticLookup([props.cosmetic]));
const snapshot = computed(() =>
  previewSnapshot({
    skin: props.cosmetic.kind === "skin" ? props.cosmetic.id : undefined,
    glow: props.cosmetic.kind === "glow" ? props.cosmetic.id : undefined,
    wears: ["eyes", "trail", "burst"].includes(props.cosmetic.kind) ? [props.cosmetic.id] : undefined,
    boosting: props.cosmetic.kind === "trail",
  })
);
/** A burst is shown going off over and over, with a pause between two. */
const BURST_EVERY_MS = BURST_MS * 3;
function bursts(now: number) {
  const age = (now % BURST_EVERY_MS) / BURST_MS;
  if (props.cosmetic.kind !== "burst" || age >= 1) return undefined;
  return [{ center: { x: snapshot.value.room.width / 4, y: snapshot.value.room.height / 2 }, colors: props.cosmetic.colors, age, turn: 0 }];
}
const view = computed(() => ({
  width: Math.ceil(snapshot.value.room.width / DEFAULT_PIXEL_SIZE),
  height: Math.ceil(snapshot.value.room.height / DEFAULT_PIXEL_SIZE),
}));

useCanvasRenderer(canvas, () => ({
  snapshot: snapshot.value,
  options: {
    cosmetics: lookup.value,
    timeMs: performance.now(),
    bursts: bursts(performance.now()),
    view: view.value,
    origin: { x: 0, y: 0 },
    ...floorOf(props.cosmetic),
  },
}));
</script>

<template>
  <SoundPreview v-if="isSound" :cosmetic="cosmetic" />
  <canvas v-else ref="canvas" class="preview" aria-hidden="true" />
</template>

<style scoped>
.preview {
  display: block;
  width: 100%;
  aspect-ratio: 5 / 2;
  image-rendering: pixelated;
  border: 2px solid var(--snake-line);
}
</style>
