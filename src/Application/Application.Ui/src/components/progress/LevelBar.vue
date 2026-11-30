<script setup lang="ts">
import { computed } from "vue";
import { levelPercent, type Standing } from "@/game/progress";
import { getText } from "@/helpers";

/** The level of an account and how far it is into it: a bar with the experience it has of what the level takes. */
const props = defineProps<{ standing: Standing }>();

const percent = computed(() => levelPercent(props.standing));
const atTop = computed(() => props.standing.forNext <= 0);
const label = computed(() => getText({ key: "progress.level", params: { level: props.standing.level } }));
</script>

<template>
  <div class="level-bar" data-test="level-bar">
    <div class="level-row">
      <span class="level-name" data-test="level-name">{{ label }}</span>
      <span class="level-xp" data-test="level-xp">
        {{
          atTop
            ? getText({ key: "progress.top" })
            : getText({ key: "progress.xpOf", params: { xp: standing.intoLevel, of: standing.forNext } })
        }}
      </span>
    </div>
    <VProgressLinear :model-value="percent" color="primary" height="8" :aria-label="label" />
  </div>
</template>

<style scoped>
.level-bar {
  width: 100%;
}
.level-row {
  display: flex;
  justify-content: space-between;
  gap: 12px;
  margin-bottom: 4px;
}
.level-name {
  font-weight: 600;
}
.level-xp {
  font-size: 0.85rem;
  opacity: 0.8;
}
</style>
