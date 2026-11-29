<script setup lang="ts">
import { computed, ref } from "vue";
import { useCanvasRenderer } from "@/composables/useCanvasRenderer";
import { cosmeticLookup, floorOf, previewSnapshot, type Cosmetic } from "@/render/cosmetics";
import { DEFAULT_PIXEL_SIZE } from "@/render/pixelRenderer";

/** A cosmetic as it looks in a room: a snake that wears it (or that is on it, for a background), drawn by the renderer of the game. */
const props = defineProps<{ cosmetic: Cosmetic }>();

const canvas = ref<HTMLCanvasElement | null>(null);
const lookup = computed(() => cosmeticLookup([props.cosmetic]));
const snapshot = computed(() =>
  previewSnapshot({
    skin: props.cosmetic.kind === "skin" ? props.cosmetic.id : undefined,
    glow: props.cosmetic.kind === "glow" ? props.cosmetic.id : undefined,
  })
);
const view = computed(() => ({
  width: Math.ceil(snapshot.value.room.width / DEFAULT_PIXEL_SIZE),
  height: Math.ceil(snapshot.value.room.height / DEFAULT_PIXEL_SIZE),
}));

useCanvasRenderer(canvas, () => ({
  snapshot: snapshot.value,
  options: {
    cosmetics: lookup.value,
    timeMs: performance.now(),
    view: view.value,
    origin: { x: 0, y: 0 },
    ...floorOf(props.cosmetic),
  },
}));
</script>

<template>
  <canvas ref="canvas" class="preview" aria-hidden="true" />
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
