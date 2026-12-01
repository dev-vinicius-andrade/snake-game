<script setup lang="ts">
import type { SkillSheet } from "@/game/skills";
import { getText } from "@/helpers";

/** The level of the signed-in player, its free points, and a way to take every point back. */
defineProps<{ sheet: SkillSheet; busy?: boolean }>();

const emit = defineEmits<{ (event: "reset"): void }>();
</script>

<template>
  <div class="points pixel-card" data-test="skill-points">
    <div class="numbers">
      <span class="level">{{ getText({ key: "progress.level", params: { level: sheet.level } }) }}</span>
      <span class="free" data-test="skill-free">{{ getText({ key: "skills.free", params: { free: sheet.free, points: sheet.points } }) }}</span>
    </div>
    <VBtn size="small" variant="outlined" :disabled="busy || sheet.spent === 0" data-test="skill-reset" @click="emit('reset')">
      {{ getText({ key: "skills.reset" }) }}
    </VBtn>
  </div>
</template>

<style scoped>
.points {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 12px;
}
.numbers {
  display: flex;
  flex-direction: column;
  gap: 2px;
}
.level {
  font-weight: 600;
}
.free {
  color: var(--snake-muted);
  font-size: 0.95rem;
}
</style>
