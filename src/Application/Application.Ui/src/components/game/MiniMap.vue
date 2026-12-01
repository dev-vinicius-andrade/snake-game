<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, shallowRef } from "vue";
import { MINIMAP_COLORS, minimapMarks, minimapSize, type MinimapInput, type MinimapMark } from "@/game/minimap";

/**
 * The minimap (docs/GAME_DESIGN.md). It reads what to show itself, four times a second, from `read`: the snapshots arrive thirty times a
 * second and the map needs no more than a glance, so nothing here follows them. Not drawn while the page is hidden; the parent does not
 * mount it at all while the player has it off.
 */
const props = defineProps<{
  /** What to draw from now; null while there is nothing to show. */
  read: () => MinimapInput | null;
  label: string;
}>();

/** How often it is drawn again, in milliseconds: a few times a second, never per frame. */
const REDRAW_MS = 250;
const BACKGROUND = "rgba(11, 13, 23, 0.78)";
const OUTLINE = "#0b0d17";

const canvas = ref<HTMLCanvasElement | null>(null);
/** The size of the map in its own pixels, in the shape of the room; the style makes each of them two on the screen (one on a phone). */
const size = shallowRef(minimapSize(null));
let timer = 0;

function paintArea(ctx: CanvasRenderingContext2D, mark: Extract<MinimapMark, { kind: "area" }>) {
  ctx.save();
  ctx.beginPath();
  ctx.arc(mark.x, mark.y, mark.r, 0, Math.PI * 2);
  if (mark.filled) {
    ctx.globalAlpha = 0.2;
    ctx.fillStyle = mark.color;
    ctx.fill();
  }
  ctx.globalAlpha = 0.9;
  ctx.strokeStyle = mark.color;
  ctx.lineWidth = 1;
  if (mark.dashed) ctx.setLineDash([2, 2]);
  ctx.stroke();
  ctx.restore();
}

/** A square of `side` pixels around a place, with a dark edge so it stands out on any colour. */
function paintSquare(ctx: CanvasRenderingContext2D, x: number, y: number, side: number, color: string) {
  const left = Math.round(x - side / 2);
  const top = Math.round(y - side / 2);
  ctx.fillStyle = OUTLINE;
  ctx.fillRect(left - 1, top - 1, side + 2, side + 2);
  ctx.fillStyle = color;
  ctx.fillRect(left, top, side, side);
}

function paintSpot(ctx: CanvasRenderingContext2D, mark: Extract<MinimapMark, { kind: "spot" }>) {
  const x = Math.round(mark.x);
  const y = Math.round(mark.y);
  if (mark.what === "prize") {
    // A small diamond: three rows of one, three and one pixels.
    ctx.fillStyle = OUTLINE;
    ctx.fillRect(x - 2, y - 1, 5, 3);
    ctx.fillRect(x - 1, y - 2, 3, 5);
    ctx.fillStyle = MINIMAP_COLORS.prize;
    ctx.fillRect(x - 1, y - 1, 3, 3);
    ctx.fillRect(x, y - 2, 1, 5);
    ctx.fillRect(x - 2, y, 5, 1);
  } else if (mark.what === "wanted") {
    paintSquare(ctx, x, y, 4, MINIMAP_COLORS.wanted);
    ctx.fillStyle = MINIMAP_COLORS.screen;
    ctx.fillRect(x, y, 1, 1);
  } else {
    paintSquare(ctx, x, y, 4, mark.what === "vault" ? MINIMAP_COLORS.vault : MINIMAP_COLORS.boss);
  }
}

function paint(ctx: CanvasRenderingContext2D, marks: MinimapMark[]) {
  for (const mark of marks) {
    if (mark.kind === "area") paintArea(ctx, mark);
    else if (mark.kind === "screen") {
      ctx.strokeStyle = MINIMAP_COLORS.screen;
      ctx.globalAlpha = 0.7;
      ctx.lineWidth = 1;
      ctx.strokeRect(Math.round(mark.x) + 0.5, Math.round(mark.y) + 0.5, Math.max(1, Math.round(mark.width) - 1), Math.max(1, Math.round(mark.height) - 1));
      ctx.globalAlpha = 1;
    } else if (mark.kind === "dot") {
      ctx.fillStyle = MINIMAP_COLORS.crowd;
      ctx.globalAlpha = 0.85;
      ctx.fillRect(Math.round(mark.x) - 1, Math.round(mark.y) - 1, 2, 2);
      ctx.globalAlpha = 1;
    } else if (mark.kind === "spot") paintSpot(ctx, mark);
    else paintSquare(ctx, mark.x, mark.y, 3, MINIMAP_COLORS.self);
  }
}

function draw() {
  const element = canvas.value;
  if (!element || document.hidden) return;
  const input = props.read();
  const next = minimapSize(input?.snapshot.room);
  if (next.width !== size.value.width || next.height !== size.value.height) size.value = next;
  // Resizing a canvas clears it and is needed only when the room is another shape.
  if (element.width !== next.width) element.width = next.width;
  if (element.height !== next.height) element.height = next.height;
  const ctx = element.getContext("2d");
  if (!ctx) return;
  ctx.clearRect(0, 0, element.width, element.height);
  ctx.fillStyle = BACKGROUND;
  ctx.fillRect(0, 0, element.width, element.height);
  if (input) paint(ctx, minimapMarks(input, next));
}

onMounted(() => {
  draw();
  timer = window.setInterval(draw, REDRAW_MS);
  document.addEventListener("visibilitychange", draw);
});
onBeforeUnmount(() => {
  window.clearInterval(timer);
  document.removeEventListener("visibilitychange", draw);
});
</script>

<template>
  <div class="minimap" role="img" :aria-label="label" data-test="minimap" :style="{ '--mm-w': size.width, '--mm-h': size.height }">
    <canvas ref="canvas" :width="size.width" :height="size.height" />
  </div>
</template>

<style scoped>
/* Where the HUD puts it (under the player panel, top left): it never lies over the ranking, the perks or the touch buttons, and takes no touch. */
.minimap {
  position: relative;
  border: 2px solid var(--snake-line);
  line-height: 0;
  pointer-events: none;
}
canvas {
  width: calc(var(--mm-w) * 2px);
  height: calc(var(--mm-h) * 2px);
  image-rendering: pixelated;
}
/* A phone: one screen pixel to each of the map's, so it is half as big. */
@media (max-width: 600px) {
  canvas {
    width: calc(var(--mm-w) * 1px);
    height: calc(var(--mm-h) * 1px);
  }
}
</style>
