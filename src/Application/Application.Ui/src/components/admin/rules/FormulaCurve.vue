<script setup lang="ts">
import { computed } from "vue";
import { curveGeometry, formatAxis, type CurvePoint } from "@/game/formulaCurve";
import { getText } from "@/helpers";

/** A formula's output against one of its inputs, as one line with the ends of both axes written on them. */
const props = defineProps<{ points: CurvePoint[]; input: string }>();

const WIDTH = 280;
const HEIGHT = 80;
/** Room on the left for the y labels and at the bottom for the x labels. */
const LEFT = 38;
const BOTTOM = 14;
const plot = { width: WIDTH - LEFT - 4, height: HEIGHT - BOTTOM, pad: 4 };

const geometry = computed(() => curveGeometry(props.points, plot));
const labels = computed(() => {
  const shape = geometry.value;
  return shape ? { xMin: formatAxis(shape.xMin), xMax: formatAxis(shape.xMax), yMin: formatAxis(shape.yMin), yMax: formatAxis(shape.yMax) } : null;
});
const description = computed(() =>
  labels.value ? getText({ key: "admin.rules.formula.curveLabel", params: { input: props.input, ...labels.value } }) : ""
);
</script>

<template>
  <svg
    v-if="geometry && labels"
    class="formula-curve"
    :viewBox="`0 0 ${WIDTH} ${HEIGHT}`"
    :width="WIDTH"
    :height="HEIGHT"
    role="img"
    :aria-label="description"
    data-test="formula-curve"
  >
    <g :transform="`translate(${LEFT}, 0)`">
      <line class="axis" :x1="0" :y1="plot.height" :x2="plot.width" :y2="plot.height" />
      <line class="axis" :x1="0" :y1="0" :x2="0" :y2="plot.height" />
      <path class="line" :d="geometry.path" />
    </g>
    <text class="label" :x="LEFT - 4" y="9" text-anchor="end">{{ labels.yMax }}</text>
    <text class="label" :x="LEFT - 4" :y="plot.height" text-anchor="end">{{ labels.yMin }}</text>
    <text class="label" :x="LEFT" :y="HEIGHT - 2" text-anchor="start">{{ labels.xMin }}</text>
    <text class="label name" :x="LEFT + plot.width / 2" :y="HEIGHT - 2" text-anchor="middle">{{ input }}</text>
    <text class="label" :x="WIDTH - 4" :y="HEIGHT - 2" text-anchor="end">{{ labels.xMax }}</text>
  </svg>
</template>

<style scoped>
.formula-curve {
  display: block;
  max-width: 100%;
  height: auto;
}

.axis {
  stroke: rgba(var(--v-border-color), var(--v-border-opacity));
  stroke-width: 1;
}

.line {
  fill: none;
  stroke: rgb(var(--v-theme-primary));
  stroke-width: 1.5;
  stroke-linejoin: round;
}

.label {
  fill: rgba(var(--v-theme-on-surface), var(--v-medium-emphasis-opacity, 0.6));
  font-size: 9px;
  font-family: monospace;
}
</style>
